export interface UserProfile {
  userId: string;
  email: string;
  role: 'Customer' | 'Admin';
  customerId: string | null;
  fullName: string | null;
}

export interface OrderItem {
  sku: string;
  name: string;
  quantity: number;
  unitPrice: number;
}

export interface OrderSummary {
  orderNumber: string;
  status: string;
  total: number;
  shippingAddress: string;
  placedAt: string;
  items: OrderItem[];
}

export interface Citation {
  documentId: string;
  title: string;
  chunkIndex: number;
  page: number | null;
  excerpt: string;
}

export interface ChatMessage {
  id: string;
  role: 'Customer' | 'Assistant' | 'System' | 'Tool';
  content: string;
  createdAt: string;
  provider?: string | null;
  modelName?: string | null;
  citations: Citation[];
}

export interface Conversation {
  id: string;
  channel: string;
  status: string;
  intent: string | null;
  summary: string | null;
  resolutionStatus: string;
  startedAt: string;
  endedAt: string | null;
  messages: ChatMessage[];
}

export interface AssistantTurn {
  message: ChatMessage;
  interrupted: boolean;
  needsConfirmation: boolean;
}

export interface Ticket {
  id: string;
  conversationId: string;
  reason: string;
  summary: string;
  status: string;
  createdAt: string;
  updatedAt: string;
}

export interface Metrics {
  totalConversations: number;
  resolvedConversations: number;
  escalatedConversations: number;
  averageResponseMs: number | null;
  commonQueries: { intent: string; count: number }[];
}

export type VoiceState = 'idle' | 'listening' | 'review' | 'thinking' | 'speaking' | 'needs-confirmation' | 'disconnected';
