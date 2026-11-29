import { DecimalPipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ApiService } from '../../core/api.service';
import { ChatMessage, Metrics, Ticket } from '../../core/models';

@Component({
  selector: 'app-admin',
  imports: [DecimalPipe, RouterLink],
  templateUrl: './admin.html',
  styleUrl: './admin.scss',
})
export class AdminPage {
  private readonly api = inject(ApiService);
  readonly metrics = signal<Metrics | null>(null);
  readonly tickets = signal<Ticket[]>([]);
  readonly selected = signal<Ticket | null>(null);
  readonly transcript = signal<ChatMessage[]>([]);
  readonly notice = signal('');

  constructor() {
    this.refresh();
  }

  refresh() {
    this.api.metrics().subscribe((metrics) => this.metrics.set(metrics));
    this.api.tickets().subscribe((items) => this.tickets.set(items));
  }

  open(ticket: Ticket) {
    this.selected.set(ticket);
    this.api.messages(ticket.conversationId).subscribe((messages) => this.transcript.set(messages));
  }

  setStatus(ticket: Ticket, event: Event) {
    const status = (event.target as HTMLSelectElement).value;
    this.api.updateTicket(ticket.id, status).subscribe((updated) => {
      this.tickets.update((items) => items.map((item) => (item.id === updated.id ? updated : item)));
      if (this.selected()?.id === updated.id) {
        this.selected.set(updated);
      }
      this.api.metrics().subscribe((metrics) => this.metrics.set(metrics));
    });
  }

  upload(event: Event) {
    const file = (event.target as HTMLInputElement).files?.[0];
    if (!file) {
      return;
    }
    this.api.uploadKnowledge(file).subscribe({
      next: () => {
        this.notice.set(`${file.name} is indexed with the offline embedding model.`);
        this.refresh();
      },
      error: () => this.notice.set('That file could not be indexed. Use a text or PDF file.'),
    });
  }
}
