namespace SupportAgent.Domain.Enums;

public enum UserRole
{
    Customer,
    Admin
}

public enum OrderStatus
{
    Placed,
    Paid,
    Shipped,
    Delivered,
    Cancelled,
    Refunded
}

public enum ConversationChannel
{
    Text,
    Voice
}

public enum ConversationStatus
{
    Open,
    Resolved,
    Escalated
}

public enum MessageRole
{
    Customer,
    Assistant,
    System,
    Tool
}

public enum TicketStatus
{
    Open,
    InProgress,
    Closed
}

public enum DocumentStatus
{
    Uploaded,
    Processing,
    Ready,
    Failed
}
