using SupportAgent.Domain.Enums;
using SupportAgent.Domain.Knowledge;
using SupportAgent.Domain.Policies;

namespace SupportAgent.Domain.Tests;

public class CancellationPolicyTests
{
    [Theory]
    [InlineData(OrderStatus.Placed, true)]
    [InlineData(OrderStatus.Paid, true)]
    [InlineData(OrderStatus.Shipped, false)]
    [InlineData(OrderStatus.Delivered, false)]
    [InlineData(OrderStatus.Cancelled, false)]
    [InlineData(OrderStatus.Refunded, false)]
    public void Evaluate_MatchesOrderState(OrderStatus status, bool eligible)
    {
        var decision = CancellationPolicy.Evaluate(status);
        Assert.Equal(eligible, decision.Eligible);
        Assert.False(string.IsNullOrWhiteSpace(decision.Reason));
    }
}

public class RefundPolicyTests
{
    [Fact]
    public void DeliveredInsideWindow_IsEligible()
    {
        var now = DateTimeOffset.Parse("2026-11-27T00:00:00Z");
        var decision = RefundPolicy.Evaluate(OrderStatus.Delivered, now.AddDays(-5), now, 30);
        Assert.True(decision.Eligible);
    }

    [Fact]
    public void DeliveredOutsideWindow_IsNotEligible()
    {
        var now = DateTimeOffset.Parse("2026-11-27T00:00:00Z");
        var decision = RefundPolicy.Evaluate(OrderStatus.Delivered, now.AddDays(-40), now, 30);
        Assert.False(decision.Eligible);
    }

    [Fact]
    public void ShippedOrder_IsNotRefundable()
    {
        var decision = RefundPolicy.Evaluate(OrderStatus.Shipped, null, DateTimeOffset.UtcNow, 30);
        Assert.False(decision.Eligible);
    }
}

public class TextChunkerTests
{
    [Fact]
    public void ShortText_StaysOneChunk()
    {
        var chunks = TextChunker.Chunk("Return window is 30 days.");
        Assert.Single(chunks);
    }

    [Fact]
    public void LongText_Overlaps()
    {
        var chunks = TextChunker.Chunk(new string('a', 900), size: 500, overlap: 80);
        Assert.True(chunks.Count >= 2);
        Assert.Equal(chunks[0][^80..], chunks[1][..80]);
    }
}
