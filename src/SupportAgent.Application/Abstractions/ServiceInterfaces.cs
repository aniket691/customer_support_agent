using SupportAgent.Application.Contracts;
using SupportAgent.Domain.Entities;

namespace SupportAgent.Application.Abstractions;

public interface IPasswordHashService
{
    string Hash(User user, string password);
    bool Verify(User user, string password);
    bool VerifyHash(User user, string hash, string value);
}

public interface ITokenService
{
    AuthSession Issue(User user, Customer? customer);
    bool TryReadRefreshUser(string refreshToken, out Guid userId);
}

public interface IUserRepository
{
    Task<User?> FindByEmailAsync(string email, CancellationToken cancellationToken);
    Task<User?> FindByIdAsync(Guid id, CancellationToken cancellationToken);
    Task AddAsync(User user, CancellationToken cancellationToken);
}

public interface IOrderRepository
{
    Task<Order?> FindByNumberAsync(string orderNumber, CancellationToken cancellationToken);
    Task<IReadOnlyList<Order>> ListForCustomerAsync(Guid customerId, CancellationToken cancellationToken);
}

public interface IConversationRepository
{
    Task AddAsync(Conversation conversation, CancellationToken cancellationToken);
    Task<Conversation?> FindAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<Conversation>> ListForCustomerAsync(Guid customerId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Conversation>> ListRecentAsync(int take, CancellationToken cancellationToken);
    Task AddMessageAsync(Message message, CancellationToken cancellationToken);
    Task<IReadOnlyList<Message>> ListMessagesAsync(Guid conversationId, bool includeTools, CancellationToken cancellationToken);
    Task<IReadOnlyList<Message>> ListRecentMessagesAsync(Guid conversationId, int take, CancellationToken cancellationToken);
}

public interface ITicketRepository
{
    Task AddAsync(SupportTicket ticket, CancellationToken cancellationToken);
    Task<SupportTicket?> FindByConversationAsync(Guid conversationId, CancellationToken cancellationToken);
    Task<SupportTicket?> FindAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<SupportTicket>> ListRecentAsync(int take, CancellationToken cancellationToken);
}

public interface IKnowledgeRepository
{
    Task AddDocumentAsync(KnowledgeDocument document, CancellationToken cancellationToken);
    Task<KnowledgeDocument?> FindDocumentAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<KnowledgeDocument>> ListDocumentsAsync(CancellationToken cancellationToken);
    Task DeleteDocumentAsync(KnowledgeDocument document, CancellationToken cancellationToken);
    Task ReplaceChunksAsync(Guid documentId, IReadOnlyList<KnowledgeChunk> chunks, CancellationToken cancellationToken);
    Task<IReadOnlyList<CitationDto>> SearchAsync(float[] embedding, double similarityFloor, string? category, int topK, CancellationToken cancellationToken);
}

public interface IMetricsRepository
{
    Task<AdminMetricsDto> GetOverviewAsync(CancellationToken cancellationToken);
}

public interface ILLMService
{
    Task<LlmCompletion> CompleteAsync(LlmRequest request, CancellationToken cancellationToken);
}

public interface ISpeechToTextService
{
    Task<TranscriptionResult> TranscribeAsync(Stream audio, string fileName, string? draftTranscript, CancellationToken cancellationToken);
}

public interface ITextToSpeechService
{
    Task<SpeechResult> SynthesizeAsync(string text, CancellationToken cancellationToken);
}

public interface IEmbeddingService
{
    int Dimensions { get; }
    float[] Embed(string text);
}

public interface IKnowledgeBaseService
{
    Task<IReadOnlyList<KnowledgeDocumentDto>> ListAsync(CancellationToken cancellationToken);
    Task<KnowledgeDocumentDto> UploadAsync(Guid userId, string title, string category, string fileName, string contentType, Stream content, CancellationToken cancellationToken);
    Task ReindexAsync(Guid documentId, CancellationToken cancellationToken);
    Task DeleteAsync(Guid documentId, CancellationToken cancellationToken);
    Task<IReadOnlyList<CitationDto>> SearchAsync(string query, string? category, CancellationToken cancellationToken);
}

public interface IOrderService
{
    Task<IReadOnlyList<OrderDto>> GetMineAsync(CancellationToken cancellationToken);
    Task<OrderDto> GetAsync(string orderNumber, CancellationToken cancellationToken);
    Task<TrackingDto> GetTrackingAsync(string orderNumber, CancellationToken cancellationToken);
    Task<CancellationPreviewDto> PreviewCancellationAsync(string orderNumber, CancellationToken cancellationToken);
    Task<OrderDto> CancelAsync(string orderNumber, string confirmationToken, CancellationToken cancellationToken);
    Task<RefundPreviewDto> PreviewRefundAsync(string orderNumber, CancellationToken cancellationToken);
}

public interface IConversationService
{
    Task<IReadOnlyList<ConversationDto>> ListMineAsync(CancellationToken cancellationToken);
    Task<ConversationDto> CreateAsync(CreateConversationRequest request, CancellationToken cancellationToken);
    Task<ConversationDto> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<MessageDto>> ListMessagesAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<ConversationDto>> ListAllAsync(CancellationToken cancellationToken);
}

public interface IActionConfirmation
{
    string Issue(Guid customerId, string orderNumber, string action);
    bool TryConsume(string token, Guid customerId, string orderNumber, string action);
}

public interface IToolExecutor
{
    Task<string> ExecuteAsync(string name, string argumentsJson, ToolContext context, CancellationToken cancellationToken);
}

public interface IConversationNotifier
{
    Task StateChangedAsync(Guid conversationId, string state, CancellationToken cancellationToken);
    Task DeltaAsync(Guid conversationId, string delta, CancellationToken cancellationToken);
    Task CompletedAsync(Guid conversationId, AssistantTurnDto turn, CancellationToken cancellationToken);
}

public interface ITurnCancellation
{
    CancellationToken Link(Guid conversationId, CancellationToken requestToken);
    void Cancel(Guid conversationId);
    void Complete(Guid conversationId);
}

public interface ISupportTurnService
{
    Task<AssistantTurnDto> SendAsync(Guid conversationId, string text, CancellationToken cancellationToken);
}

public interface IEscalationService
{
    Task<TicketDto> EscalateAsync(Guid conversationId, string reason, CancellationToken cancellationToken);
    Task<IReadOnlyList<TicketDto>> ListAsync(CancellationToken cancellationToken);
    Task<TicketDto> UpdateStatusAsync(Guid ticketId, string status, CancellationToken cancellationToken);
}

public interface IAdminMetricsService
{
    Task<AdminMetricsDto> GetOverviewAsync(CancellationToken cancellationToken);
}

public interface IAuthService
{
    Task<CurrentUserDto> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken);
    Task<(CurrentUserDto User, AuthSession Session)> LoginAsync(LoginRequest request, CancellationToken cancellationToken);
    Task<(CurrentUserDto User, AuthSession Session)> RefreshAsync(string refreshToken, CancellationToken cancellationToken);
    Task LogoutAsync(Guid userId, CancellationToken cancellationToken);
    Task<CurrentUserDto> MeAsync(CancellationToken cancellationToken);
}

public interface IDocumentTextExtractor
{
    IReadOnlyList<ExtractedPage> ExtractPages(string fileName, Stream content);
}

public interface IDocumentStorage
{
    Task<string> SaveAsync(Guid documentId, string fileName, Stream content, CancellationToken cancellationToken);
    Task<Stream> OpenAsync(string storagePath, CancellationToken cancellationToken);
    Task DeleteAsync(string storagePath, CancellationToken cancellationToken);
}
