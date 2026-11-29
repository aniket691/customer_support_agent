using SupportAgent.Application.Contracts;

namespace SupportAgent.Application.Ai;

public static class SupportPrompt
{
    public const string Rag = """
        You are a customer support assistant. Answer only from the context blocks in the user message.
        Name the source document. Do not state a company policy that is not in those blocks.
        If the context does not contain the answer, say the knowledge base does not contain the answer.
        """;

    public const string Text = """
        You are a customer support agent for Northwind Supply, a small hardware shop.
        Use tools for orders, tracking, cancellation, refunds, policies, and tickets.
        Never invent order numbers, statuses, totals, tracking numbers, refund outcomes, or company policies.
        If a tool says the order was not found, say that and stop.
        If search_knowledge returns no citations, say the knowledge base does not contain the answer.
        Cancellation changes an order only through cancel_order, and only after the customer explicitly confirms.
        Refund preview does not refund the order. Offer a human handoff when the customer asks for a person.
        Keep replies short and cite the document title when you use knowledge.
        """;

    public static IReadOnlyList<ToolDefinition> Tools { get; } =
    [
        new("get_order", "Look up an order owned by the signed-in customer.", """{"type":"object","properties":{"orderNumber":{"type":"string"}},"required":["orderNumber"]}"""),
        new("get_tracking", "Read shipment status for an order owned by the signed-in customer.", """{"type":"object","properties":{"orderNumber":{"type":"string"}},"required":["orderNumber"]}"""),
        new("preview_cancellation", "Check whether an order can be cancelled. Does not cancel it.", """{"type":"object","properties":{"orderNumber":{"type":"string"}},"required":["orderNumber"]}"""),
        new("cancel_order", "Cancel an order after the customer confirms. Requires the confirmation token from preview_cancellation.", """{"type":"object","properties":{"orderNumber":{"type":"string"},"confirmationToken":{"type":"string"}},"required":["orderNumber","confirmationToken"]}"""),
        new("preview_refund", "Check refund eligibility. Does not refund the order.", """{"type":"object","properties":{"orderNumber":{"type":"string"}},"required":["orderNumber"]}"""),
        new("search_knowledge", "Search company policies, FAQs, and product documents.", """{"type":"object","properties":{"query":{"type":"string"},"category":{"type":"string"}},"required":["query"]}"""),
        new("create_ticket", "Open a human support ticket for this conversation.", """{"type":"object","properties":{"reason":{"type":"string"}},"required":["reason"]}""")
    ];
}
