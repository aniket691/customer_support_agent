using System.Text;
using System.Text.Json;
using FluentValidation;
using Microsoft.Extensions.Logging;
using SupportAgent.Application.Abstractions;
using SupportAgent.Application.Ai;
using SupportAgent.Application.Common;
using SupportAgent.Application.Contracts;
using SupportAgent.Domain.Entities;
using SupportAgent.Domain.Enums;

namespace SupportAgent.Application.Services;

public sealed class ConversationService(
    IConversationRepository conversations,
    ICurrentUser currentUser,
    IClock clock,
    IUnitOfWork unitOfWork) : IConversationService
{
    public async Task<IReadOnlyList<ConversationDto>> ListMineAsync(CancellationToken cancellationToken)
    {
        var customerId = RequireCustomer();
        var list = await conversations.ListForCustomerAsync(customerId, cancellationToken);
        return list.Select(ToDto).ToList();
    }

    public async Task<ConversationDto> CreateAsync(CreateConversationRequest request, CancellationToken cancellationToken)
    {
        var customerId = RequireCustomer();
        if (!Enum.TryParse<ConversationChannel>(request.Channel, true, out var channel))
        {
            throw new AppValidationException([new FluentValidation.Results.ValidationFailure("Channel", "Channel must be Text or Voice.")]);
        }

        var now = clock.UtcNow;
        var conversation = new Conversation
        {
            Id = Guid.NewGuid(),
            CustomerId = customerId,
            Channel = channel,
            Status = ConversationStatus.Open,
            ResolutionStatus = "Open",
            StartedAt = now,
            CreatedAt = now,
            UpdatedAt = now
        };
        await conversations.AddAsync(conversation, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ToDto(conversation);
    }

    public async Task<ConversationDto> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var conversation = await RequireReadableAsync(id, cancellationToken);
        return ToDto(conversation);
    }

    public async Task<IReadOnlyList<MessageDto>> ListMessagesAsync(Guid id, CancellationToken cancellationToken)
    {
        await RequireReadableAsync(id, cancellationToken);
        var messages = await conversations.ListMessagesAsync(id, includeTools: false, cancellationToken);
        return messages.Select(ToMessage).ToList();
    }

    public async Task<IReadOnlyList<ConversationDto>> ListAllAsync(CancellationToken cancellationToken)
    {
        var list = await conversations.ListRecentAsync(50, cancellationToken);
        return list.Select(ToDto).ToList();
    }

    internal async Task<Conversation> RequireReadableAsync(Guid id, CancellationToken cancellationToken)
    {
        var conversation = await conversations.FindAsync(id, cancellationToken);
        if (conversation is null)
        {
            throw new NotFoundException("Conversation was not found.");
        }

        if (!currentUser.IsAdmin && conversation.CustomerId != currentUser.CustomerId)
        {
            throw new NotFoundException("Conversation was not found.");
        }

        return conversation;
    }

    private Guid RequireCustomer()
    {
        if (currentUser.CustomerId is null)
        {
            throw new ForbiddenException("A customer profile is required.");
        }

        return currentUser.CustomerId.Value;
    }

    public static ConversationDto ToDto(Conversation conversation) => new(
        conversation.Id,
        conversation.Channel.ToString(),
        conversation.Status.ToString(),
        conversation.Intent,
        conversation.Summary,
        conversation.ResolutionStatus,
        conversation.StartedAt,
        conversation.EndedAt);

    public static MessageDto ToMessage(Message message) => new(
        message.Id,
        message.Role.ToString(),
        message.Content,
        message.CreatedAt,
        message.PromptTokens,
        message.CompletionTokens,
        message.LatencyMs,
        message.Provider,
        message.ModelName,
        CitationJson.Read(message.CitationIds));
}

internal static class CitationJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static string? Write(IReadOnlyList<CitationDto> citations) =>
        citations.Count == 0 ? null : JsonSerializer.Serialize(citations.Select(citation => new StoredCitation(citation.DocumentId, citation.Title, citation.ChunkIndex, citation.Page)), Options);

    public static IReadOnlyList<CitationDto> Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            var stored = JsonSerializer.Deserialize<List<StoredCitation>>(json, Options);
            return stored?.Select(item => new CitationDto(item.DocumentId, item.Title, item.ChunkIndex, string.Empty, 0, item.Page)).ToList()
                ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private sealed record StoredCitation(Guid DocumentId, string Title, int ChunkIndex, int? Page);
}

public sealed class SupportTurnService(
    ConversationService conversations,
    IConversationRepository repository,
    IKnowledgeBaseService knowledge,
    ILLMService llm,
    IConversationNotifier notifier,
    ITurnCancellation turns,
    ICurrentUser currentUser,
    IClock clock,
    IUnitOfWork unitOfWork,
    IValidator<SendMessageRequest> validator,
    ILogger<SupportTurnService> logger) : ISupportTurnService
{
    public const string MissingKnowledge = "The knowledge base does not contain the answer.";

    public async Task<AssistantTurnDto> SendAsync(Guid conversationId, string text, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(new SendMessageRequest(text), cancellationToken);
        if (!validation.IsValid)
        {
            throw new AppValidationException(validation.Errors);
        }

        var conversation = await conversations.RequireReadableAsync(conversationId, cancellationToken);
        if (conversation.Status == ConversationStatus.Escalated)
        {
            throw new AppValidationException([new FluentValidation.Results.ValidationFailure("Conversation", "This conversation was handed to a person.")]);
        }

        if (currentUser.CustomerId is null)
        {
            throw new ForbiddenException("A customer profile is required.");
        }

        var linked = turns.Link(conversationId, cancellationToken);
        var started = clock.UtcNow;
        try
        {
            await notifier.StateChangedAsync(conversationId, "Thinking", linked);
            var now = clock.UtcNow;
            await repository.AddMessageAsync(new Message
            {
                Id = Guid.NewGuid(),
                ConversationId = conversationId,
                Role = MessageRole.Customer,
                Content = text.Trim(),
                CreatedAt = now
            }, linked);
            await unitOfWork.SaveChangesAsync(linked);

            var citations = await knowledge.SearchAsync(text.Trim(), null, linked);
            if (citations.Count == 0)
            {
                return await FinishAsync(conversation, MissingKnowledge, "unknown", 0, 0, "None", "none", citations, started, interrupted: false, linked);
            }

            var completion = await llm.CompleteAsync(new LlmRequest(
                SupportPrompt.Rag,
                [new LlmMessage("user", BuildPrompt(text.Trim(), citations))],
                []), linked);
            var answer = string.IsNullOrWhiteSpace(completion.Content) ? MissingKnowledge : completion.Content.Trim();
            return await FinishAsync(conversation, answer, "policy", completion.PromptTokens, completion.CompletionTokens, completion.Provider, completion.Model, citations, started, interrupted: false, linked);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogInformation("Turn interrupted for conversation {ConversationId}", conversationId);
            var latency = (int)(clock.UtcNow - started).TotalMilliseconds;
            var message = new Message
            {
                Id = Guid.NewGuid(),
                ConversationId = conversationId,
                Role = MessageRole.Assistant,
                Content = "Stopped.",
                Provider = "Mock",
                ModelName = "mock",
                LatencyMs = latency,
                CreatedAt = clock.UtcNow
            };
            await repository.AddMessageAsync(message, CancellationToken.None);
            conversation.UpdatedAt = clock.UtcNow;
            await unitOfWork.SaveChangesAsync(CancellationToken.None);
            var dto = new AssistantTurnDto(ConversationService.ToMessage(message), true, false);
            await notifier.CompletedAsync(conversationId, dto, CancellationToken.None);
            return dto;
        }
        finally
        {
            turns.Complete(conversationId);
        }
    }

    private async Task<AssistantTurnDto> FinishAsync(
        Conversation conversation,
        string content,
        string? intent,
        int promptTokens,
        int completionTokens,
        string provider,
        string model,
        IReadOnlyList<CitationDto> citations,
        DateTimeOffset started,
        bool interrupted,
        CancellationToken cancellationToken)
    {
        foreach (var chunk in Split(content, 48))
        {
            await notifier.DeltaAsync(conversation.Id, chunk, cancellationToken);
        }

        await notifier.StateChangedAsync(conversation.Id, "Speaking", cancellationToken);
        var latency = (int)Math.Max(0, (clock.UtcNow - started).TotalMilliseconds);
        var message = new Message
        {
            Id = Guid.NewGuid(),
            ConversationId = conversation.Id,
            Role = MessageRole.Assistant,
            Content = content,
            PromptTokens = promptTokens,
            CompletionTokens = completionTokens,
            LatencyMs = latency,
            Provider = provider,
            ModelName = model,
            CitationIds = CitationJson.Write(citations),
            CreatedAt = clock.UtcNow
        };
        await repository.AddMessageAsync(message, cancellationToken);
        conversation.Intent = intent ?? conversation.Intent;
        conversation.UpdatedAt = clock.UtcNow;
        if (conversation.Status != ConversationStatus.Escalated)
        {
            conversation.ResolutionStatus = "Answered";
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "Turn completed for {ConversationId} provider {Provider} latency {LatencyMs} tokens {PromptTokens}/{CompletionTokens}",
            conversation.Id, provider, latency, promptTokens, completionTokens);
        var needsConfirmation = content.Contains("Reply yes to confirm", StringComparison.OrdinalIgnoreCase);
        var dto = new AssistantTurnDto(ConversationService.ToMessage(message), interrupted, needsConfirmation);
        await notifier.CompletedAsync(conversation.Id, dto, cancellationToken);
        return dto;
    }

    private static string BuildPrompt(string question, IReadOnlyList<CitationDto> citations)
    {
        var builder = new StringBuilder();
        builder.Append("Question:").AppendLine().AppendLine(question).AppendLine("Context:");
        foreach (var citation in citations)
        {
            builder.Append('[').Append(citation.Title).Append(" | chunk ").Append(citation.ChunkIndex).Append(" | page ").Append(citation.Page?.ToString() ?? "n/a").AppendLine("]");
            builder.AppendLine(citation.Excerpt);
        }

        return builder.ToString();
    }

    private static IEnumerable<string> Split(string content, int size)
    {
        for (var i = 0; i < content.Length; i += size)
        {
            yield return content.Substring(i, Math.Min(size, content.Length - i));
        }
    }
}
