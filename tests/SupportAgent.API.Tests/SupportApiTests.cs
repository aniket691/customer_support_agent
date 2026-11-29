using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace SupportAgent.API.Tests;

public class HealthTests : IClassFixture<HealthFactory>
{
    private readonly HealthFactory _factory;

    public HealthTests(HealthFactory factory) => _factory = factory;

    [Fact]
    public async Task Health_ReturnsOk()
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}

public sealed class HealthFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        builder.UseSetting("environment", "Testing");
        builder.UseSetting("ConnectionStrings:Default", "Server=localhost;Database=unused;User=root;Password=admin");
        builder.UseSetting("Auth:SigningKey", "testing-signing-key-at-least-32-characters");
    }
}

public class AuthAndOrderTests(ApiFactory factory) : ApiTestBase(factory)
{
    [Fact]
    public async Task AnonymousOrderList_IsUnauthorized()
    {
        await Factory.ResetAsync();
        var response = await CreateClient().GetAsync("/api/orders");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task CustomerSeesOwnOrders_AndNotAnotherCustomers()
    {
        await Factory.ResetAsync();
        var client = await LoginAsync();
        var orders = await client.GetFromJsonAsync<JsonElement>("/api/orders");
        var numbers = orders.EnumerateArray().Select(item => item.GetProperty("orderNumber").GetString()).ToArray();
        Assert.Contains("ORD-1001", numbers);
        Assert.DoesNotContain("ORD-2001", numbers);

        var missing = await client.GetAsync("/api/orders/ORD-2001");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        var unknown = await client.GetAsync("/api/orders/ORD-9999");
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
    }

    [Fact]
    public async Task ShippedOrder_CannotBeCancelled_PlacedOrder_RequiresToken()
    {
        await Factory.ResetAsync();
        var client = await LoginAsync();
        var shipped = await client.PostAsync("/api/orders/ORD-1003/cancellation-preview", null);
        var shippedBody = await shipped.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(shippedBody.GetProperty("eligible").GetBoolean());

        var preview = await client.PostAsync("/api/orders/ORD-1001/cancellation-preview", null);
        var previewBody = await preview.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(previewBody.GetProperty("eligible").GetBoolean());
        var token = previewBody.GetProperty("confirmationToken").GetString();

        var rejected = await client.PostAsJsonAsync("/api/orders/ORD-1001/cancel", new { confirmationToken = "nope" });
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);

        var cancelled = await client.PostAsJsonAsync("/api/orders/ORD-1001/cancel", new { confirmationToken = token });
        cancelled.EnsureSuccessStatusCode();
        var order = await client.GetFromJsonAsync<JsonElement>("/api/orders/ORD-1001");
        Assert.Equal("Cancelled", order.GetProperty("status").GetString());
    }

    [Fact]
    public async Task AdminClosesTicket_AndCustomerCannot()
    {
        await Factory.ResetAsync();
        var customer = await LoginAsync();
        var created = await customer.PostAsJsonAsync("/api/conversations", new { channel = "Text" });
        var conversationId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var sent = await customer.PostAsJsonAsync($"/api/conversations/{conversationId}/messages", new { text = "I need a person to look at my return." });
        sent.EnsureSuccessStatusCode();
        var escalated = await customer.PostAsJsonAsync($"/api/conversations/{conversationId}/escalate", new { reason = "Please review this return." });
        escalated.EnsureSuccessStatusCode();
        var ticketId = (await escalated.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var denied = await customer.PatchAsJsonAsync($"/api/admin/tickets/{ticketId}", new { status = "Closed" });
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        var admin = await LoginAsync("admin@example.com");
        var transcript = await admin.GetFromJsonAsync<JsonElement>($"/api/conversations/{conversationId}/messages");
        Assert.Contains(transcript.EnumerateArray(), item => item.GetProperty("content").GetString()!.Contains("person to look"));

        var before = await admin.GetFromJsonAsync<JsonElement>("/api/admin/metrics");
        var resolvedBefore = before.GetProperty("resolvedConversations").GetInt32();
        var closed = await admin.PatchAsJsonAsync($"/api/admin/tickets/{ticketId}", new { status = "Closed" });
        closed.EnsureSuccessStatusCode();
        Assert.Equal("Closed", (await closed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());

        var after = await admin.GetFromJsonAsync<JsonElement>("/api/admin/metrics");
        Assert.Equal(resolvedBefore + 1, after.GetProperty("resolvedConversations").GetInt32());
    }

    [Fact]
    public async Task CustomerCannotReadAdminMetrics()
    {
        await Factory.ResetAsync();
        var client = await LoginAsync();
        var response = await client.GetAsync("/api/admin/metrics");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task WrongPassword_IsRejected()
    {
        await Factory.ResetAsync();
        var response = await CreateClient().PostAsJsonAsync("/api/auth/login", new { email = "customer@example.com", password = "wrong-password" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}

public class ConversationAndAiTests(ApiFactory factory) : ApiTestBase(factory)
{
    [Fact]
    public async Task EmptyMessage_IsRejected()
    {
        await Factory.ResetAsync();
        var client = await LoginAsync();
        var conversation = await client.PostAsJsonAsync("/api/conversations", new { channel = "Text" });
        var id = (await conversation.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var response = await client.PostAsJsonAsync($"/api/conversations/{id}/messages", new { text = "  " });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task OtherCustomer_CannotReadConversation()
    {
        await Factory.ResetAsync();
        var owner = await LoginAsync();
        var created = await owner.PostAsJsonAsync("/api/conversations", new { channel = "Text" });
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var other = await LoginAsync("other@example.com");
        var response = await other.GetAsync($"/api/conversations/{id}");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task KnowledgeAnswer_CitesSource_AndAdmitsAGap()
    {
        await Factory.ResetAsync();
        var admin = await LoginAsync("admin@example.com");
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("Returns"), "title");
        form.Add(new StringContent("policy"), "category");
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes("Our return window is 30 days from delivery. Bring the receipt."));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        form.Add(file, "file", "returns.txt");
        var upload = await admin.PostAsync("/api/admin/knowledge/documents", form);
        upload.EnsureSuccessStatusCode();

        var customer = await LoginAsync();
        var conversation = await customer.PostAsJsonAsync("/api/conversations", new { channel = "Text" });
        var id = (await conversation.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var answer = await customer.PostAsJsonAsync($"/api/conversations/{id}/messages", new { text = "What is the return window policy?" });
        var answerBody = await answer.Content.ReadFromJsonAsync<JsonElement>();
        answer.EnsureSuccessStatusCode();
        var text = answerBody.GetProperty("message").GetProperty("content").GetString();
        Assert.Contains("30 days", text);
        Assert.Contains("Returns", text);
        var source = answerBody.GetProperty("message").GetProperty("citations")[0];
        Assert.Equal("Returns", source.GetProperty("title").GetString());
        Assert.Equal(0, source.GetProperty("chunkIndex").GetInt32());

        var history = await customer.GetFromJsonAsync<JsonElement>($"/api/conversations/{id}/messages");
        Assert.Contains(history.EnumerateArray(), item => item.GetProperty("role").GetString() == "Customer");
        Assert.Contains(history.EnumerateArray(), item => item.GetProperty("content").GetString()!.Contains("30 days"));

        var gap = await customer.PostAsJsonAsync($"/api/conversations/{id}/messages", new { text = "What is the quantum payroll satellite account password?" });
        var gapBody = await gap.Content.ReadFromJsonAsync<JsonElement>();
        var gapText = gapBody.GetProperty("message").GetProperty("content").GetString();
        Assert.Contains("knowledge base", gapText);
        Assert.Empty(gapBody.GetProperty("message").GetProperty("citations").EnumerateArray());
        Assert.Equal("None", gapBody.GetProperty("message").GetProperty("provider").GetString());
    }
}
