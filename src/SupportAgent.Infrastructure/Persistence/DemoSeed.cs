using Microsoft.EntityFrameworkCore;
using SupportAgent.Application.Abstractions;
using SupportAgent.Domain.Entities;
using SupportAgent.Domain.Enums;

namespace SupportAgent.Infrastructure.Persistence;

public static class DemoIds
{
    public static readonly Guid CustomerUserId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    public static readonly Guid CustomerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2");
    public static readonly Guid AdminUserId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa3");
    public static readonly Guid OtherUserId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa4");
    public static readonly Guid OtherCustomerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa5");
    public const string Password = "Password123!";
    public const string CustomerEmail = "customer@example.com";
    public const string AdminEmail = "admin@example.com";
    public const string OtherEmail = "other@example.com";
}

public static class DemoSeed
{
    public static async Task ResetAsync(AppDbContext db, IPasswordHashService passwords, CancellationToken cancellationToken = default)
    {
        await db.Messages.ExecuteDeleteAsync(cancellationToken);
        await db.SupportTickets.ExecuteDeleteAsync(cancellationToken);
        await db.Conversations.ExecuteDeleteAsync(cancellationToken);
        await db.KnowledgeChunks.ExecuteDeleteAsync(cancellationToken);
        await db.KnowledgeDocuments.ExecuteDeleteAsync(cancellationToken);
        await db.OrderItems.ExecuteDeleteAsync(cancellationToken);
        await db.Orders.ExecuteDeleteAsync(cancellationToken);
        await db.Customers.ExecuteDeleteAsync(cancellationToken);
        await db.Users.ExecuteDeleteAsync(cancellationToken);
        await db.Products.ExecuteDeleteAsync(cancellationToken);
        await SeedAsync(db, passwords, cancellationToken);
    }

    public static async Task SeedAsync(AppDbContext db, IPasswordHashService passwords, CancellationToken cancellationToken = default)
    {
        if (await db.Users.AnyAsync(cancellationToken))
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        var customerUser = User(DemoIds.CustomerUserId, DemoIds.CustomerEmail, UserRole.Customer, now);
        var admin = User(DemoIds.AdminUserId, DemoIds.AdminEmail, UserRole.Admin, now);
        var otherUser = User(DemoIds.OtherUserId, DemoIds.OtherEmail, UserRole.Customer, now);
        customerUser.PasswordHash = passwords.Hash(customerUser, DemoIds.Password);
        admin.PasswordHash = passwords.Hash(admin, DemoIds.Password);
        otherUser.PasswordHash = passwords.Hash(otherUser, DemoIds.Password);
        customerUser.Customer = Customer(DemoIds.CustomerId, customerUser.Id, "Avery Chen", now);
        otherUser.Customer = Customer(DemoIds.OtherCustomerId, otherUser.Id, "Jordan Lee", now);

        var headphones = Product(Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1"), "HD-100", "Harbor Headphones", "Over-ear headphones with a detachable cable.", 79m, now);
        var keyboard = Product(Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb2"), "KB-200", "Compact Keyboard", "Tenkeyless keyboard.", 49m, now);
        var mug = Product(Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb3"), "MG-300", "Workshop Mug", "Ceramic mug.", 12m, now);

        var placed = Order("ORD-1001", DemoIds.CustomerId, OrderStatus.Placed, 79m, now.AddDays(-2), null, null, null, null, now);
        var paid = Order("ORD-1002", DemoIds.CustomerId, OrderStatus.Paid, 49m, now.AddDays(-5), null, null, null, null, now);
        var shipped = Order("ORD-1003", DemoIds.CustomerId, OrderStatus.Shipped, 12m, now.AddDays(-4), "DemoPost", "TRK1003", now.AddDays(-1), null, now);
        var delivered = Order("ORD-1004", DemoIds.CustomerId, OrderStatus.Delivered, 79m, now.AddDays(-10), "DemoPost", "TRK1004", now.AddDays(-6), now.AddDays(-1), now);
        var other = Order("ORD-2001", DemoIds.OtherCustomerId, OrderStatus.Paid, 49m, now.AddDays(-3), null, null, null, null, now);

        db.Users.AddRange(customerUser, admin, otherUser);
        db.Products.AddRange(headphones, keyboard, mug);
        db.Orders.AddRange(placed, paid, shipped, delivered, other);
        db.OrderItems.AddRange(
            Item(placed.Id, headphones, 1, now),
            Item(paid.Id, keyboard, 1, now),
            Item(shipped.Id, mug, 1, now),
            Item(delivered.Id, headphones, 1, now),
            Item(other.Id, keyboard, 1, now));
        await db.SaveChangesAsync(cancellationToken);
    }

    private static User User(Guid id, string email, UserRole role, DateTimeOffset now) => new()
    {
        Id = id,
        Email = email,
        Role = role,
        CreatedAt = now,
        UpdatedAt = now
    };

    private static Customer Customer(Guid id, Guid userId, string name, DateTimeOffset now) => new()
    {
        Id = id,
        UserId = userId,
        FullName = name,
        CreatedAt = now,
        UpdatedAt = now
    };

    private static Product Product(Guid id, string sku, string name, string description, decimal price, DateTimeOffset now) => new()
    {
        Id = id,
        Sku = sku,
        Name = name,
        Description = description,
        Price = price,
        IsActive = true,
        CreatedAt = now,
        UpdatedAt = now
    };

    private static Order Order(string number, Guid customerId, OrderStatus status, decimal total, DateTimeOffset placedAt, string? carrier, string? tracking, DateTimeOffset? shippedAt, DateTimeOffset? deliveredAt, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        OrderNumber = number,
        CustomerId = customerId,
        Status = status,
        Total = total,
        ShippingAddress = "12 Harbor Street",
        Carrier = carrier,
        TrackingNumber = tracking,
        PlacedAt = placedAt,
        ShippedAt = shippedAt,
        DeliveredAt = deliveredAt,
        CreatedAt = placedAt,
        UpdatedAt = now
    };

    private static OrderItem Item(Guid orderId, Product product, int quantity, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        OrderId = orderId,
        ProductId = product.Id,
        Quantity = quantity,
        UnitPrice = product.Price,
        CreatedAt = now
    };
}
