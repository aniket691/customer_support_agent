import { Injectable, signal } from '@angular/core';
import { HubConnection, HubConnectionBuilder } from '@microsoft/signalr';
import { VoiceState } from './models';

@Injectable({ providedIn: 'root' })
export class SupportHubService {
  readonly state = signal<VoiceState>('idle');
  readonly liveText = signal('');
  private connection: HubConnection | null = null;

  async connect(conversationId: string) {
    if (!this.connection) {
      this.connection = new HubConnectionBuilder()
        .withUrl('/hubs/support')
        .withAutomaticReconnect()
        .build();
      this.connection.on('StateChanged', (next: VoiceState) => this.state.set(next));
      this.connection.on('AssistantDelta', (delta: string) => this.liveText.update((current) => current + delta));
      this.connection.onclose(() => this.state.set('disconnected'));
      try {
        await this.connection.start();
      } catch {
        this.state.set('disconnected');
        return;
      }
    }
    await this.connection.invoke('JoinConversation', conversationId);
  }

  interrupt(conversationId?: string) {
    return this.connection?.invoke('Interrupt', conversationId);
  }
}
