using Microsoft.Extensions.Options;
using SupportAgent.Application.Abstractions;
using SupportAgent.Application.Common;
using SupportAgent.Application.Contracts;
using SupportAgent.Domain.Entities;
using SupportAgent.Domain.Enums;
using SupportAgent.Domain.Policies;

namespace SupportAgent.Application.Services;

public sealed class OrderOptions
{
    public int RefundWindowDays { get; set; } = 30;
}

public sealed class OrderService(
    IOrderRepository orders,
    ICurrentUser currentUser,
    IActionConfirmation confirmations,
    IClock clock,
    IUnitOfWork unitOfWork,
    IOptions<OrderOptions> options) : IOrderService
{
    public async Task<IReadOnlyList<OrderDto>> GetMineAsync(CancellationToken cancellationToken)
    {
        var customerId = RequireCustomer();
        var list = await orders.ListForCustomerAsync(customerId, cancellationToken);
        return list.Select(ToDto).ToList();
    }

    public async Task<OrderDto> GetAsync(string orderNumber, CancellationToken cancellationToken)
    {
        var order = await RequireOwnedAsync(orderNumber, cancellationToken);
        return ToDto(order);
    }

    public async Task<TrackingDto> GetTrackingAsync(string orderNumber, CancellationToken cancellationToken)
    {
        var order = await RequireOwnedAsync(orderNumber, cancellationToken);
        var detail = order.Status is OrderStatus.Shipped or OrderStatus.Delivered
            ? $"Carrier {order.Carrier ?? "unknown"}, tracking {order.TrackingNumber ?? "unavailable"}."
            : "This order has not shipped yet.";
        return new TrackingDto(order.OrderNumber, order.Status.ToString(), order.Carrier, order.TrackingNumber, detail);
    }

    public async Task<CancellationPreviewDto> PreviewCancellationAsync(string orderNumber, CancellationToken cancellationToken)
    {
        var order = await RequireOwnedAsync(orderNumber, cancellationToken);
        var decision = CancellationPolicy.Evaluate(order.Status);
        var token = decision.Eligible
            ? confirmations.Issue(order.CustomerId, order.OrderNumber, "cancel")
            : null;
        return new CancellationPreviewDto(order.OrderNumber, decision.Eligible, decision.Reason, token);
    }

    public async Task<OrderDto> CancelAsync(string orderNumber, string confirmationToken, CancellationToken cancellationToken)
    {
        var order = await RequireOwnedAsync(orderNumber, cancellationToken);
        if (!confirmations.TryConsume(confirmationToken, order.CustomerId, order.OrderNumber, "cancel"))
        {
            throw new AppValidationException([new FluentValidation.Results.ValidationFailure("ConfirmationToken", "Confirmation is missing or expired.")]);
        }

        var decision = CancellationPolicy.Evaluate(order.Status);
        if (!decision.Eligible)
        {
            throw new AppValidationException([new FluentValidation.Results.ValidationFailure("OrderNumber", decision.Reason)]);
        }

        order.Status = OrderStatus.Cancelled;
        order.UpdatedAt = clock.UtcNow;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ToDto(order);
    }

    public async Task<RefundPreviewDto> PreviewRefundAsync(string orderNumber, CancellationToken cancellationToken)
    {
        var order = await RequireOwnedAsync(orderNumber, cancellationToken);
        var decision = RefundPolicy.Evaluate(order.Status, order.DeliveredAt, clock.UtcNow, options.Value.RefundWindowDays);
        return new RefundPreviewDto(order.OrderNumber, decision.Eligible, decision.Reason);
    }

    private Guid RequireCustomer()
    {
        if (currentUser.CustomerId is null)
        {
            throw new ForbiddenException("A customer profile is required.");
        }

        return currentUser.CustomerId.Value;
    }

    private async Task<Order> RequireOwnedAsync(string orderNumber, CancellationToken cancellationToken)
    {
        var customerId = RequireCustomer();
        var order = await orders.FindByNumberAsync(orderNumber, cancellationToken);
        if (order is null || order.CustomerId != customerId)
        {
            throw new NotFoundException($"Order {orderNumber} was not found.");
        }

        return order;
    }

    public static OrderDto ToDto(Order order) => new(
        order.OrderNumber,
        order.Status.ToString(),
        order.Total,
        order.ShippingAddress,
        order.PlacedAt,
        order.Items
            .Select(item => new OrderItemDto(item.Product.Sku, item.Product.Name, item.Quantity, item.UnitPrice))
            .ToList());
}
