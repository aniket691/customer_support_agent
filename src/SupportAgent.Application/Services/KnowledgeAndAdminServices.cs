using System.Text;
using System.Text.Json;
using FluentValidation;
using Microsoft.Extensions.Options;
using SupportAgent.Application.Abstractions;
using SupportAgent.Application.Common;
using SupportAgent.Application.Contracts;
using SupportAgent.Domain.Entities;
using SupportAgent.Domain.Enums;
using SupportAgent.Domain.Knowledge;

namespace SupportAgent.Application.Services;

public sealed class KnowledgeOptions
{
    public double SimilarityFloor { get; set; } = 0.2;
    public int TopK { get; set; } = 3;
    public int ChunkSize { get; set; } = 500;
    public int ChunkOverlap { get; set; } = 80;
}

public sealed class KnowledgeBaseService(
    IKnowledgeRepository knowledge,
    IDocumentTextExtractor extractor,
    IDocumentStorage storage,
    IEmbeddingService embeddings,
    IClock clock,
    IUnitOfWork unitOfWork,
    IOptions<KnowledgeOptions> options) : IKnowledgeBaseService
{
    public async Task<IReadOnlyList<KnowledgeDocumentDto>> ListAsync(CancellationToken cancellationToken)
    {
        var documents = await knowledge.ListDocumentsAsync(cancellationToken);
        return documents.Select(ToDto).ToList();
    }

    public async Task<KnowledgeDocumentDto> UploadAsync(Guid userId, string title, string category, string fileName, string contentType, Stream content, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(fileName))
        {
            throw new AppValidationException([new FluentValidation.Results.ValidationFailure("Title", "Title and file are required.")]);
        }

        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        if (extension is not ".txt" and not ".pdf")
        {
            throw new AppValidationException([new FluentValidation.Results.ValidationFailure("File", "Upload a PDF or TXT document.")]);
        }

        var now = clock.UtcNow;
        var document = new KnowledgeDocument
        {
            Id = Guid.NewGuid(),
            Title = title.Trim(),
            FileName = Path.GetFileName(fileName),
            ContentType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType,
            Category = string.IsNullOrWhiteSpace(category) ? "general" : category.Trim().ToLowerInvariant(),
            Status = DocumentStatus.Processing,
            UploadedByUserId = userId,
            StoragePath = "pending",
            CreatedAt = now,
            UpdatedAt = now
        };
        await knowledge.AddDocumentAsync(document, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        await using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        buffer.Position = 0;
        document.StoragePath = await storage.SaveAsync(document.Id, document.FileName, buffer, cancellationToken);
        buffer.Position = 0;
        try
        {
            var pages = extractor.ExtractPages(document.FileName, buffer);
            await IndexAsync(document, pages, cancellationToken);
            document.Status = DocumentStatus.Ready;
            document.Error = null;
        }
        catch (Exception ex)
        {
            document.Status = DocumentStatus.Failed;
            document.Error = ex.Message;
        }

        document.UpdatedAt = clock.UtcNow;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ToDto(document);
    }

    public async Task ReindexAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var document = await knowledge.FindDocumentAsync(documentId, cancellationToken)
            ?? throw new NotFoundException("Document was not found.");
        document.Status = DocumentStatus.Processing;
        await using var stream = await storage.OpenAsync(document.StoragePath, cancellationToken);
        var pages = extractor.ExtractPages(document.FileName, stream);
        await IndexAsync(document, pages, cancellationToken);
        document.Status = DocumentStatus.Ready;
        document.Error = null;
        document.UpdatedAt = clock.UtcNow;
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var document = await knowledge.FindDocumentAsync(documentId, cancellationToken)
            ?? throw new NotFoundException("Document was not found.");
        await storage.DeleteAsync(document.StoragePath, cancellationToken);
        await knowledge.DeleteDocumentAsync(document, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public Task<IReadOnlyList<CitationDto>> SearchAsync(string query, string? category, CancellationToken cancellationToken)
    {
        var embedding = embeddings.Embed(query);
        return knowledge.SearchAsync(embedding, options.Value.SimilarityFloor, category, options.Value.TopK, cancellationToken);
    }

    private async Task IndexAsync(KnowledgeDocument document, IReadOnlyList<ExtractedPage> pages, CancellationToken cancellationToken)
    {
        var size = Math.Max(100, options.Value.ChunkSize);
        var overlap = Math.Clamp(options.Value.ChunkOverlap, 0, size - 1);
        var pieces = new List<(string Text, int? Page)>();
        foreach (var page in pages)
        {
            foreach (var chunk in TextChunker.Chunk(page.Text, size, overlap))
            {
                pieces.Add((chunk, page.Page));
            }
        }

        if (pieces.Count == 0)
        {
            throw new InvalidOperationException("The document did not contain readable text.");
        }

        var now = clock.UtcNow;
        var entities = pieces.Select((piece, index) => new KnowledgeChunk
        {
            Id = Guid.NewGuid(),
            DocumentId = document.Id,
            ChunkIndex = index,
            Content = piece.Text,
            Embedding = embeddings.Embed(piece.Text),
            TokenCount = Math.Max(1, piece.Text.Length / 4),
            MetadataJson = JsonSerializer.Serialize(new { document.Category, document.Title, page = piece.Page }),
            CreatedAt = now
        }).ToList();
        await knowledge.ReplaceChunksAsync(document.Id, entities, cancellationToken);
    }

    private static KnowledgeDocumentDto ToDto(KnowledgeDocument document) => new(
        document.Id, document.Title, document.FileName, document.Category, document.Status.ToString(), document.Error, document.CreatedAt);
}

public sealed class EscalationService(
    ConversationService conversations,
    IConversationRepository conversationRepository,
    ITicketRepository tickets,
    IClock clock,
    IUnitOfWork unitOfWork,
    IValidator<EscalateRequest> validator) : IEscalationService
{
    public async Task<TicketDto> EscalateAsync(Guid conversationId, string reason, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(new EscalateRequest(reason), cancellationToken);
        if (!validation.IsValid)
        {
            throw new AppValidationException(validation.Errors);
        }

        var conversation = await conversations.RequireReadableAsync(conversationId, cancellationToken);
        var existing = await tickets.FindByConversationAsync(conversationId, cancellationToken);
        if (existing is not null)
        {
            return ToDto(existing);
        }

        var messages = await conversationRepository.ListMessagesAsync(conversationId, includeTools: false, cancellationToken);
        var summary = BuildSummary(messages, reason);
        var now = clock.UtcNow;
        var ticket = new SupportTicket
        {
            Id = Guid.NewGuid(),
            ConversationId = conversationId,
            CustomerId = conversation.CustomerId,
            Reason = reason.Trim(),
            Summary = summary,
            Status = TicketStatus.Open,
            CreatedAt = now,
            UpdatedAt = now
        };
        await tickets.AddAsync(ticket, cancellationToken);
        conversation.Status = ConversationStatus.Escalated;
        conversation.ResolutionStatus = "Escalated";
        conversation.Summary = summary;
        conversation.Intent ??= "handoff";
        conversation.EndedAt = now;
        conversation.UpdatedAt = now;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ToDto(ticket);
    }

    public async Task<IReadOnlyList<TicketDto>> ListAsync(CancellationToken cancellationToken)
    {
        var list = await tickets.ListRecentAsync(50, cancellationToken);
        return list.Select(ToDto).ToList();
    }

    public async Task<TicketDto> UpdateStatusAsync(Guid ticketId, string status, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<TicketStatus>(status, true, out var parsed))
        {
            throw new AppValidationException([new FluentValidation.Results.ValidationFailure("Status", "Status must be Open, InProgress, or Closed.")]);
        }

        var ticket = await tickets.FindAsync(ticketId, cancellationToken)
            ?? throw new NotFoundException("Ticket was not found.");
        ticket.Status = parsed;
        ticket.UpdatedAt = clock.UtcNow;
        if (parsed == TicketStatus.Closed)
        {
            var conversation = await conversationRepository.FindAsync(ticket.ConversationId, cancellationToken);
            if (conversation is not null)
            {
                conversation.Status = ConversationStatus.Resolved;
                conversation.ResolutionStatus = "Resolved";
                conversation.UpdatedAt = clock.UtcNow;
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ToDto(ticket);
    }

    public static string BuildSummary(IReadOnlyList<Message> messages, string reason)
    {
        var builder = new StringBuilder();
        builder.Append("Reason: ").Append(reason.Trim()).Append(' ');
        foreach (var message in messages.TakeLast(6))
        {
            builder.Append(message.Role).Append(": ").Append(message.Content.Replace('\n', ' ')).Append(' ');
        }

        var summary = builder.ToString().Trim();
        return summary.Length <= 1000 ? summary : summary[..1000];
    }

    public static TicketDto ToDto(SupportTicket ticket) => new(
        ticket.Id, ticket.ConversationId, ticket.Reason, ticket.Summary, ticket.Status.ToString(), ticket.CreatedAt, ticket.UpdatedAt);
}

public sealed class AdminMetricsService(IMetricsRepository metrics) : IAdminMetricsService
{
    public Task<AdminMetricsDto> GetOverviewAsync(CancellationToken cancellationToken) =>
        metrics.GetOverviewAsync(cancellationToken);
}
