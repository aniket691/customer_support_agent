using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SupportAgent.Application.Abstractions;
using SupportAgent.Domain.Entities;
using SupportAgent.Infrastructure.Ai;
using SupportAgent.Infrastructure.Documents;
using SupportAgent.Infrastructure.Persistence;
using Testcontainers.MySql;

namespace SupportAgent.API.Tests;

public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly MySqlContainer _database = new MySqlBuilder("mysql:8.4")
        .WithDatabase("support_agent")
        .WithUsername("root")
        .WithPassword("support")
        .Build();

    public async Task InitializeAsync() => await _database.StartAsync();

    public async Task ResetAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync();
        await DemoSeed.ResetAsync(db, scope.ServiceProvider.GetRequiredService<IPasswordHashService>());
    }

    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Default", _database.GetConnectionString());
        builder.UseSetting("Auth:SigningKey", "testing-signing-key-at-least-32-characters");
        builder.UseSetting("environment", "Testing");
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await _database.DisposeAsync();
        await base.DisposeAsync();
    }
}

[CollectionDefinition("api")]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>;

[Collection("api")]
public abstract class ApiTestBase
{
    protected ApiFactory Factory { get; }

    protected ApiTestBase(ApiFactory factory) => Factory = factory;

    protected HttpClient CreateClient() =>
        Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });

    protected async Task<HttpClient> LoginAsync(string email = DemoIds.CustomerEmail, string password = DemoIds.Password)
    {
        var client = CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        if (!login.IsSuccessStatusCode)
        {
            throw new HttpRequestException(await login.Content.ReadAsStringAsync());
        }
        var xsrf = await client.GetFromJsonAsync<TokenResponse>("/api/auth/xsrf");
        client.DefaultRequestHeaders.Add("X-XSRF-TOKEN", xsrf!.Token);
        return client;
    }

    protected sealed record TokenResponse(string Token);
}

public class ModelTests
{
    [Fact]
    public void OrderNumber_IsUnique_AndEmbedding_Is768()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL("Server=localhost;Database=model;User=root;Password=admin")
            .Options;
        using var db = new AppDbContext(options);
        var order = db.Model.FindEntityType(typeof(Order));
        Assert.NotNull(order);
        Assert.Contains(order.GetIndexes(), index => index.IsUnique && index.Properties.Any(property => property.Name == "OrderNumber"));
        Assert.NotNull(db.Model.FindEntityType(typeof(KnowledgeChunk))!.FindProperty(nameof(KnowledgeChunk.Embedding)));
    }

    [Fact]
    public void MockEmbedding_IsStable768()
    {
        var embeddings = new MockEmbeddingService();
        var first = embeddings.Embed("return window policy");
        var second = embeddings.Embed("return window policy");
        Assert.Equal(768, first.Length);
        Assert.Equal(first, second);
        Assert.NotEqual(first, embeddings.Embed("quantum payroll satellite"));
    }

    [Fact]
    public void PdfExtract_KeepsPageNumber()
    {
        var path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "samples", "knowledge", "warranty.pdf"));
        using var stream = File.OpenRead(path);
        var pages = new DocumentTextExtractor().ExtractPages(path, stream);
        Assert.Equal(1, pages[0].Page);
        Assert.Contains("one year", pages[0].Text);
    }
}
