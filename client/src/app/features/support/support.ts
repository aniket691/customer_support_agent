import { DatePipe, CurrencyPipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { ApiService } from '../../core/api.service';
import { ChatMessage, Conversation, OrderSummary, VoiceState } from '../../core/models';
import { SessionService } from '../../core/session.service';
import { SupportHubService } from '../../core/support-hub.service';

@Component({
  selector: 'app-support',
  imports: [FormsModule, DatePipe, CurrencyPipe, RouterLink],
  templateUrl: './support.html',
  styleUrl: './support.scss',
})
export class SupportPage {
  private readonly api = inject(ApiService);
  private readonly hub = inject(SupportHubService);
  readonly session = inject(SessionService);
  private readonly router = inject(Router);

  readonly orders = signal<OrderSummary[]>([]);
  readonly history = signal<Conversation[]>([]);
  readonly active = signal<Conversation | null>(null);
  readonly draft = signal('');
  readonly transcript = signal('');
  readonly error = signal('');
  readonly permissionError = signal('');
  readonly awaitingConfirmation = signal(false);
  readonly state = this.hub.state;
  private recorder: MediaRecorder | null = null;
  private chunks: Blob[] = [];

  constructor() {
    this.api.orders().subscribe({
      next: (orders) => this.orders.set(orders),
      error: () => this.error.set('Orders could not be loaded.'),
    });
    this.api.conversations().subscribe({
      next: (items) => this.history.set(items.map((item) => ({ ...item, messages: item.messages ?? [] }))),
    });
  }

  open(conversation: Conversation) {
    this.active.set({ ...conversation, messages: conversation.messages ?? [] });
    this.api.messages(conversation.id).subscribe((messages) => {
      this.active.update((current) => current?.id === conversation.id ? { ...current, messages } : current);
    });
    this.hub.connect(conversation.id);
  }

  start() {
    this.api.startConversation().subscribe({
      next: (conversation) => {
      const created = { ...conversation, messages: [] as ChatMessage[] };
      this.history.update((items) => [created, ...items]);
      this.open(created);
    },
      error: () => this.error.set('A new conversation could not be started.'),
    });
  }

  send(text = this.draft().trim()) {
    const conversation = this.active();
    if (!conversation || !text) {
      return;
    }
    this.state.set('thinking');
    this.error.set('');
    this.api.sendMessage(conversation.id, text).subscribe({
      next: (turn) => {
        const customer: ChatMessage = {
          id: crypto.randomUUID(),
          role: 'Customer',
          content: text,
          createdAt: new Date().toISOString(),
          citations: [],
        };
        this.active.update((current) => current ? { ...current, messages: [...current.messages, customer, turn.message] } : current);
        this.history.update((items) => items.map((item) => item.id === conversation.id ? (this.active() ?? item) : item));
        this.draft.set('');
        this.awaitingConfirmation.set(turn.needsConfirmation);
        this.state.set(turn.needsConfirmation ? 'needs-confirmation' : 'speaking');
        if (!turn.interrupted) {
          this.speak(turn.message.content);
        }
      },
      error: () => {
        this.error.set('The message could not be sent.');
        this.state.set('idle');
      },
    });
  }

  confirm(accepted: boolean) {
    this.awaitingConfirmation.set(false);
    this.send(accepted ? 'yes' : 'no');
  }

  async listen() {
    this.permissionError.set('');
    if (!navigator.mediaDevices?.getUserMedia) {
      this.permissionError.set('Microphone permission was denied. You can keep typing.');
      return;
    }
    try {
      const stream = await navigator.mediaDevices.getUserMedia({ audio: true });
      this.chunks = [];
      this.recorder = new MediaRecorder(stream);
      this.recorder.ondataavailable = (event) => {
        if (event.data.size > 0) {
          this.chunks.push(event.data);
        }
      };
      this.recorder.onstop = () => this.upload();
      this.recorder.start();
      this.state.set('listening');
    } catch {
      this.permissionError.set('Microphone permission was denied. You can keep typing.');
      this.state.set('idle');
    }
  }

  stopListening() {
    if (this.recorder && this.recorder.state !== 'inactive') {
      this.recorder.stop();
    }
    this.recorder?.stream.getTracks().forEach((track) => track.stop());
  }

  private upload() {
    if (this.chunks.length === 0) {
      this.error.set('The recording could not be transcribed.');
      this.state.set('idle');
      return;
    }
    const audio = new Blob(this.chunks, { type: 'audio/webm' });
    this.api.transcribe(audio).subscribe({
      next: (result) => {
        this.transcript.set(result.transcript ?? '');
        this.state.set('review');
      },
      error: () => {
        this.error.set('The recording could not be transcribed.');
        this.state.set('idle');
      },
    });
  }

  sendTranscript() {
    const text = this.transcript().trim();
    if (!text) {
      this.error.set('Edit the transcript before sending it.');
      return;
    }
    this.transcript.set('');
    this.send(text);
  }

  speak(text: string) {
    if (!('speechSynthesis' in window)) {
      this.state.set(this.awaitingConfirmation() ? 'needs-confirmation' : 'idle');
      return;
    }
    const utterance = new SpeechSynthesisUtterance(text);
    utterance.onend = () => {
      if (this.state() === 'speaking') {
        this.state.set('idle');
      }
    };
    window.speechSynthesis.cancel();
    window.speechSynthesis.speak(utterance);
  }

  interrupt() {
    window.speechSynthesis?.cancel();
    const conversation = this.active();
    if (conversation) {
      this.hub.interrupt(conversation.id);
    }
    this.state.set('idle');
  }

  logout() {
    this.api.logout().subscribe(() => {
      this.session.set(null);
      this.router.navigateByUrl('/login');
    });
  }

  label(state: VoiceState) {
    return state.replace('-', ' ');
  }
}
