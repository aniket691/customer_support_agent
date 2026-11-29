namespace SupportAgent.Application.Contracts;

public record RegisterRequest(string Email, string Password, string FullName, string? Phone);
public record LoginRequest(string Email, string Password);
public record AuthSession(string AccessToken, DateTimeOffset AccessExpiresAt, string RefreshToken, DateTimeOffset RefreshExpiresAt);
public record CurrentUserDto(Guid UserId, string Email, string Role, Guid? CustomerId, string? FullName);

public record OrderItemDto(string Sku, string Name, int Quantity, decimal UnitPrice);
public record OrderDto(string OrderNumber, string Status, decimal Total, string ShippingAddress, DateTimeOffset PlacedAt, IReadOnlyList<OrderItemDto> Items);
public record TrackingDto(string OrderNumber, string Status, string? Carrier, string? TrackingNumber, string Detail);
public record CancellationPreviewDto(string OrderNumber, bool Eligible, string Reason, string? ConfirmationToken);
public record RefundPreviewDto(string OrderNumber, bool Eligible, string Reason);
public record CancelOrderRequest(string ConfirmationToken);

public record CreateConversationRequest(string Channel);
public record ConversationDto(Guid Id, string Channel, string Status, string? Intent, string? Summary, string ResolutionStatus, DateTimeOffset StartedAt, DateTimeOffset? EndedAt);
public record SendMessageRequest(string Text);
public record MessageDto(Guid Id, string Role, string Content, DateTimeOffset CreatedAt, int? PromptTokens, int? CompletionTokens, int? LatencyMs, string? Provider, string? ModelName, IReadOnlyList<CitationDto> Citations);
public record AssistantTurnDto(MessageDto Message, bool Interrupted, bool NeedsConfirmation);

public record EscalateRequest(string Reason);
public record TicketDto(Guid Id, Guid ConversationId, string Reason, string Summary, string Status, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);
public record UpdateTicketRequest(string Status);

public record TranscriptionResult(string? Transcript, bool RequiresEdit, string Provider);
public record SpeechRequest(string Text);
public record SpeechResult(string Mode, string Text, string Provider);

public record KnowledgeDocumentDto(Guid Id, string Title, string FileName, string Category, string Status, string? Error, DateTimeOffset CreatedAt);
public record CitationDto(Guid DocumentId, string Title, int ChunkIndex, string Excerpt, double Similarity, int? Page = null);

public readonly record struct ExtractedPage(int? Page, string Text);

public record IntentCountDto(string Intent, int Count);
public record AdminMetricsDto(int TotalConversations, int ResolvedConversations, int EscalatedConversations, double? AverageResponseMs, IReadOnlyList<IntentCountDto> CommonQueries);

public record ToolDefinition(string Name, string Description, string ParametersJson);
public record LlmMessage(string Role, string Content, string? ToolName = null, string? ToolCallId = null);
public record LlmToolCall(string Id, string Name, string ArgumentsJson);
public record LlmRequest(string SystemPrompt, IReadOnlyList<LlmMessage> Messages, IReadOnlyList<ToolDefinition> Tools);
public record LlmCompletion(string? Content, LlmToolCall? ToolCall, int PromptTokens, int CompletionTokens, string Provider, string Model);

public record ToolContext(Guid CustomerId, Guid ConversationId, Guid UserId);
