import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { AssistantTurn, Conversation, ChatMessage, Metrics, OrderSummary, Ticket, UserProfile } from './models';

@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly http = inject(HttpClient);

  xsrf() {
    return this.http.get<{ token: string }>('/api/auth/xsrf');
  }

  login(email: string, password: string) {
    return this.http.post<UserProfile>('/api/auth/login', { email, password });
  }

  logout() {
    return this.http.post('/api/auth/logout', {});
  }

  me() {
    return this.http.get<UserProfile>('/api/auth/me');
  }

  orders() {
    return this.http.get<OrderSummary[]>('/api/orders');
  }

  conversations() {
    return this.http.get<Conversation[]>('/api/conversations');
  }

  messages(conversationId: string) {
    return this.http.get<ChatMessage[]>(`/api/conversations/${conversationId}/messages`);
  }

  startConversation() {
    return this.http.post<Conversation>('/api/conversations', { channel: 'Text' });
  }

  sendMessage(conversationId: string, text: string) {
    return this.http.post<AssistantTurn>(`/api/conversations/${conversationId}/messages`, { text });
  }

  transcribe(audio: Blob) {
    const body = new FormData();
    body.append('audio', audio, 'turn.webm');
    return this.http.post<{ transcript: string | null; requiresEdit: boolean; provider: string }>('/api/voice/transcriptions', body);
  }

  metrics() {
    return this.http.get<Metrics>('/api/admin/metrics');
  }

  tickets() {
    return this.http.get<Ticket[]>('/api/admin/tickets');
  }

  updateTicket(id: string, status: string) {
    return this.http.patch<Ticket>(`/api/admin/tickets/${id}`, { status });
  }

  uploadKnowledge(file: File) {
    const body = new FormData();
    body.append('title', file.name.replace(/\.[^.]+$/, ''));
    body.append('category', 'general');
    body.append('file', file, file.name);
    return this.http.post('/api/admin/knowledge/documents', body);
  }
}
