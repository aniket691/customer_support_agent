using System.Text.Json;
using System.Text.Json.Serialization;
using SupportAgent.Application.Abstractions;
using SupportAgent.Application.Common;
using SupportAgent.Application.Contracts;

namespace SupportAgent.Application.Services;

public sealed class ToolExecutor(IOrderService orders, IKnowledgeBaseService knowledge, IEscalationService escalations) : IToolExecutor
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public async Task<string> ExecuteAsync(string name, string argumentsJson, ToolContext context, CancellationToken cancellationToken)
    {
        using var doc = string.IsNullOrWhiteSpace(argumentsJson)
            ? JsonDocument.Parse("{}")
            : JsonDocument.Parse(argumentsJson);
        var root = doc.RootElement;
        try
        {
            object payload = name switch
            {
                "get_order" => await GetOrderAsync(ReadString(root, "orderNumber"), cancellationToken),
                "get_tracking" => await GetTrackingAsync(ReadString(root, "orderNumber"), cancellationToken),
                "preview_cancellation" => await PreviewCancellationAsync(ReadString(root, "orderNumber"), cancellationToken),
                "cancel_order" => await CancelAsync(ReadString(root, "orderNumber"), ReadString(root, "confirmationToken"), cancellationToken),
                "preview_refund" => await PreviewRefundAsync(ReadString(root, "orderNumber"), cancellationToken),
                "search_knowledge" => await SearchAsync(ReadString(root, "query"), ReadOptional(root, "category"), cancellationToken),
                "create_ticket" => await CreateTicketAsync(context.ConversationId, ReadString(root, "reason"), cancellationToken),
                _ => new { action = name, error = "Unknown tool." }
            };
            return JsonSerializer.Serialize(payload, JsonOptions);
        }
        catch (NotFoundException ex)
        {
            return JsonSerializer.Serialize(new { action = name, found = false, error = ex.Message }, JsonOptions);
        }
        catch (AppValidationException ex)
        {
            return JsonSerializer.Serialize(new { action = name, success = false, error = string.Join(" ", ex.Errors.SelectMany(pair => pair.Value)) }, JsonOptions);
        }
    }

    private async Task<object> GetOrderAsync(string orderNumber, CancellationToken cancellationToken)
    {
        try
        {
            var order = await orders.GetAsync(orderNumber, cancellationToken);
            return new { action = "get_order", found = true, order.OrderNumber, order.Status, order.Total, items = order.Items };
        }
        catch (NotFoundException)
        {
            return new { action = "get_order", found = false, orderNumber };
        }
    }

    private async Task<object> GetTrackingAsync(string orderNumber, CancellationToken cancellationToken)
    {
        try
        {
            var tracking = await orders.GetTrackingAsync(orderNumber, cancellationToken);
            return new { action = "get_tracking", found = true, tracking.OrderNumber, tracking.Status, tracking.Carrier, tracking.TrackingNumber, tracking.Detail };
        }
        catch (NotFoundException)
        {
            return new { action = "get_tracking", found = false, orderNumber };
        }
    }

    private async Task<object> PreviewCancellationAsync(string orderNumber, CancellationToken cancellationToken)
    {
        try
        {
            var preview = await orders.PreviewCancellationAsync(orderNumber, cancellationToken);
            return new { action = "preview_cancellation", found = true, preview.OrderNumber, preview.Eligible, preview.Reason, preview.ConfirmationToken };
        }
        catch (NotFoundException)
        {
            return new { action = "preview_cancellation", found = false, orderNumber };
        }
    }

    private async Task<object> PreviewRefundAsync(string orderNumber, CancellationToken cancellationToken)
    {
        try
        {
            var preview = await orders.PreviewRefundAsync(orderNumber, cancellationToken);
            return new { action = "preview_refund", found = true, preview.OrderNumber, preview.Eligible, preview.Reason };
        }
        catch (NotFoundException)
        {
            return new { action = "preview_refund", found = false, orderNumber };
        }
    }

    private async Task<object> CreateTicketAsync(Guid conversationId, string reason, CancellationToken cancellationToken)
    {
        var ticket = await escalations.EscalateAsync(conversationId, string.IsNullOrWhiteSpace(reason) ? "Customer asked for a person." : reason, cancellationToken);
        return new { action = "create_ticket", ticketId = ticket.Id, ticket.Status, ticket.Summary };
    }

    private async Task<object> CancelAsync(string orderNumber, string token, CancellationToken cancellationToken)
    {
        var order = await orders.CancelAsync(orderNumber, token, cancellationToken);
        return new { action = "cancel_order", success = true, order.OrderNumber, order.Status };
    }

    private async Task<object> SearchAsync(string query, string? category, CancellationToken cancellationToken)
    {
        var citations = await knowledge.SearchAsync(query, category, cancellationToken);
        return new
        {
            action = "search_knowledge",
            citations = citations.Select(citation => new
            {
                citation.DocumentId,
                citation.Title,
                citation.ChunkIndex,
                citation.Excerpt,
                citation.Similarity
            })
        };
    }

    private static string ReadString(JsonElement root, string name)
    {
        if (root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String)
        {
            return value.GetString() ?? string.Empty;
        }

        return string.Empty;
    }

    private static string? ReadOptional(JsonElement root, string name)
    {
        var value = ReadString(root, name);
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }
}
