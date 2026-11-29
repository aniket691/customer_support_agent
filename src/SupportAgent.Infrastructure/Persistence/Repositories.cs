using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SupportAgent.Application.Abstractions;
using SupportAgent.Application.Common;
using SupportAgent.Application.Contracts;
using SupportAgent.Domain.Entities;
using SupportAgent.Domain.Enums;

namespace SupportAgent.Infrastructure.Persistence;

public sealed class UnitOfWork(AppDbContext db) : IUnitOfWork
{
    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

public sealed class UserRepository(AppDbContext db) : IUserRepository
{
    public Task<User?> FindByEmailAsync(string email, CancellationToken cancellationToken) =>
        db.Users.Include(user => user.Customer).FirstOrDefaultAsync(user => user.Email == email, cancellationToken);

    public Task<User?> FindByIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.Users.Include(user => user.Customer).FirstOrDefaultAsync(user => user.Id == id, cancellationToken);

    public Task AddAsync(User user, CancellationToken cancellationToken) => db.Users.AddAsync(user, cancellationToken).AsTask();
}

public sealed class OrderRepository(AppDbContext db) : IOrderRepository
{
    public Task<Order?> FindByNumberAsync(string orderNumber, CancellationToken cancellationToken) =>
        db.Orders.Include(order => order.Items).ThenInclude(item => item.Product)
            .FirstOrDefaultAsync(order => order.OrderNumber == orderNumber, cancellationToken);

    public async Task<IReadOnlyList<Order>> ListForCustomerAsync(Guid customerId, CancellationToken cancellationToken) =>
        await db.Orders.Include(order => order.Items).ThenInclude(item => item.Product)
            .Where(order => order.CustomerId == customerId)
            .OrderByDescending(order => order.PlacedAt)
            .ToListAsync(cancellationToken);
}

public sealed class ConversationRepository(AppDbContext db) : IConversationRepository
{
    public Task AddAsync(Conversation conversation, CancellationToken cancellationToken) =>
        db.Conversations.AddAsync(conversation, cancellationToken).AsTask();

    public Task<Conversation?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.Conversations.FirstOrDefaultAsync(conversation => conversation.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Conversation>> ListForCustomerAsync(Guid customerId, CancellationToken cancellationToken) =>
        await db.Conversations.Where(conversation => conversation.CustomerId == customerId)
            .OrderByDescending(conversation => conversation.StartedAt)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Conversation>> ListRecentAsync(int take, CancellationToken cancellationToken) =>
        await db.Conversations.OrderByDescending(conversation => conversation.StartedAt).Take(take).ToListAsync(cancellationToken);

    public Task AddMessageAsync(Message message, CancellationToken cancellationToken) =>
        db.Messages.AddAsync(message, cancellationToken).AsTask();

    public async Task<IReadOnlyList<Message>> ListMessagesAsync(Guid conversationId, bool includeTools, CancellationToken cancellationToken)
    {
        var query = db.Messages.Where(message => message.ConversationId == conversationId);
        if (!includeTools)
        {
            query = query.Where(message => message.Role != MessageRole.Tool && message.Role != MessageRole.System);
        }

        return await query.OrderBy(message => message.CreatedAt).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Message>> ListRecentMessagesAsync(Guid conversationId, int take, CancellationToken cancellationToken)
    {
        var messages = await db.Messages.Where(message => message.ConversationId == conversationId)
            .OrderByDescending(message => message.CreatedAt)
            .Take(take)
            .ToListAsync(cancellationToken);
        messages.Reverse();
        return messages;
    }
}

public sealed class TicketRepository(AppDbContext db) : ITicketRepository
{
    public Task AddAsync(SupportTicket ticket, CancellationToken cancellationToken) =>
        db.SupportTickets.AddAsync(ticket, cancellationToken).AsTask();

    public Task<SupportTicket?> FindByConversationAsync(Guid conversationId, CancellationToken cancellationToken) =>
        db.SupportTickets.FirstOrDefaultAsync(ticket => ticket.ConversationId == conversationId, cancellationToken);

    public Task<SupportTicket?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.SupportTickets.FirstOrDefaultAsync(ticket => ticket.Id == id, cancellationToken);

    public async Task<IReadOnlyList<SupportTicket>> ListRecentAsync(int take, CancellationToken cancellationToken) =>
        await db.SupportTickets.OrderByDescending(ticket => ticket.CreatedAt).Take(take).ToListAsync(cancellationToken);
}

public sealed class KnowledgeRepository(AppDbContext db) : IKnowledgeRepository
{
    public Task AddDocumentAsync(KnowledgeDocument document, CancellationToken cancellationToken) =>
        db.KnowledgeDocuments.AddAsync(document, cancellationToken).AsTask();

    public Task<KnowledgeDocument?> FindDocumentAsync(Guid id, CancellationToken cancellationToken) =>
        db.KnowledgeDocuments.FirstOrDefaultAsync(document => document.Id == id, cancellationToken);

    public async Task<IReadOnlyList<KnowledgeDocument>> ListDocumentsAsync(CancellationToken cancellationToken) =>
        await db.KnowledgeDocuments.OrderByDescending(document => document.CreatedAt).ToListAsync(cancellationToken);

    public Task DeleteDocumentAsync(KnowledgeDocument document, CancellationToken cancellationToken)
    {
        db.KnowledgeDocuments.Remove(document);
        return Task.CompletedTask;
    }

    public async Task ReplaceChunksAsync(Guid documentId, IReadOnlyList<KnowledgeChunk> chunks, CancellationToken cancellationToken)
    {
        await db.KnowledgeChunks.Where(chunk => chunk.DocumentId == documentId).ExecuteDeleteAsync(cancellationToken);
        if (chunks.Count > 0)
        {
            await db.KnowledgeChunks.AddRangeAsync(chunks, cancellationToken);
        }
    }

    public async Task<IReadOnlyList<CitationDto>> SearchAsync(float[] embedding, double similarityFloor, string? category, int topK, CancellationToken cancellationToken)
    {
        var query = db.KnowledgeChunks.AsNoTracking()
            .Where(chunk => chunk.Document.Status == DocumentStatus.Ready);
        if (!string.IsNullOrWhiteSpace(category))
        {
            query = query.Where(chunk => chunk.Document.Category == category);
        }

        var rows = await query
            .Select(chunk => new
            {
                chunk.DocumentId,
                chunk.Document.Title,
                chunk.ChunkIndex,
                chunk.Content,
                chunk.Embedding,
                chunk.MetadataJson
            })
            .ToListAsync(cancellationToken);

        return rows
            .Select(row => (row, Similarity: CosineSimilarity(embedding, row.Embedding)))
            .Where(item => item.Similarity >= similarityFloor)
            .OrderByDescending(item => item.Similarity)
            .Take(topK)
            .Select(item =>
            {
                var excerpt = item.row.Content;
                return new CitationDto(
                    item.row.DocumentId,
                    item.row.Title,
                    item.row.ChunkIndex,
                    excerpt.Length <= 240 ? excerpt : excerpt[..240],
                    item.Similarity,
                    ReadPage(item.row.MetadataJson));
            })
            .ToList();
    }

    private static double CosineSimilarity(float[] left, float[] right)
    {
        if (left.Length == 0 || left.Length != right.Length)
        {
            return 0;
        }

        double dot = 0;
        double leftNorm = 0;
        double rightNorm = 0;
        for (var index = 0; index < left.Length; index++)
        {
            dot += left[index] * right[index];
            leftNorm += left[index] * left[index];
            rightNorm += right[index] * right[index];
        }

        if (leftNorm == 0 || rightNorm == 0)
        {
            return 0;
        }

        return dot / (Math.Sqrt(leftNorm) * Math.Sqrt(rightNorm));
    }

    private static int? ReadPage(string? metadataJson)
    {
        if (string.IsNullOrWhiteSpace(metadataJson))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(metadataJson);
            if (doc.RootElement.TryGetProperty("page", out var page) && page.ValueKind == JsonValueKind.Number)
            {
                return page.GetInt32();
            }
        }
        catch (JsonException)
        {
            return null;
        }

        return null;
    }
}

public sealed class MetricsRepository(AppDbContext db) : IMetricsRepository
{
    public async Task<AdminMetricsDto> GetOverviewAsync(CancellationToken cancellationToken)
    {
        var total = await db.Conversations.CountAsync(cancellationToken);
        var resolved = await db.Conversations.CountAsync(conversation => conversation.Status == ConversationStatus.Resolved, cancellationToken);
        var escalated = await db.Conversations.CountAsync(conversation => conversation.Status == ConversationStatus.Escalated, cancellationToken);
        var latencies = await db.Messages
            .Where(message => message.Role == MessageRole.Assistant && message.LatencyMs != null)
            .Select(message => message.LatencyMs!.Value)
            .ToListAsync(cancellationToken);
        double? average = latencies.Count == 0 ? null : latencies.Average();
        var intents = await db.Conversations
            .Where(conversation => conversation.Intent != null)
            .Select(conversation => conversation.Intent!)
            .ToListAsync(cancellationToken);
        var common = intents
            .GroupBy(intent => intent)
            .Select(group => new IntentCountDto(group.Key, group.Count()))
            .OrderByDescending(item => item.Count)
            .Take(5)
            .ToList();
        return new AdminMetricsDto(total, resolved, escalated, average, common);
    }
}
