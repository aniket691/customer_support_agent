using SupportAgent.Domain.Enums;

namespace SupportAgent.Domain.Policies;

public readonly record struct PolicyDecision(bool Eligible, string Reason);

public static class CancellationPolicy
{
    public static PolicyDecision Evaluate(OrderStatus status) => status switch
    {
        OrderStatus.Placed or OrderStatus.Paid => new(true, "This order can be cancelled."),
        OrderStatus.Shipped => new(false, "Shipped orders cannot be cancelled."),
        OrderStatus.Delivered => new(false, "Delivered orders cannot be cancelled."),
        OrderStatus.Cancelled => new(false, "This order is already cancelled."),
        OrderStatus.Refunded => new(false, "Refunded orders cannot be cancelled."),
        _ => new(false, "This order cannot be cancelled.")
    };
}

public static class RefundPolicy
{
    public static PolicyDecision Evaluate(
        OrderStatus status,
        DateTimeOffset? deliveredAt,
        DateTimeOffset now,
        int windowDays)
    {
        if (status != OrderStatus.Delivered || deliveredAt is null)
        {
            return new(false, "Only delivered orders can be refunded.");
        }

        if (now > deliveredAt.Value.AddDays(windowDays))
        {
            return new(false, "The refund window has passed.");
        }

        return new(true, "This delivered order is inside the refund window. A person still needs to process the refund.");
    }
}
