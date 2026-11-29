using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SupportAgent.Application.Abstractions;
using SupportAgent.Application.Common;
using SupportAgent.Application.Services;
using SupportAgent.Infrastructure.Ai;
using SupportAgent.Infrastructure.Documents;
using SupportAgent.Infrastructure.Persistence;
using SupportAgent.Infrastructure.Security;

namespace SupportAgent.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("ConnectionStrings:Default is required.");
        services.AddDbContext<AppDbContext>(options => options.UseMySQL(connectionString));

        services.Configure<AuthOptions>(configuration.GetSection("Auth"));
        services.Configure<AiOptions>(configuration.GetSection("Ai"));
        services.Configure<OrderOptions>(configuration.GetSection("Orders"));
        services.Configure<KnowledgeOptions>(configuration.GetSection("Knowledge"));
        services.Configure<DocumentOptions>(configuration.GetSection("Knowledge"));
        services.PostConfigure<AiOptions>(options =>
        {
            options.GroqApiKey ??= configuration["Llm:ApiKey"];
        });

        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<IConversationRepository, ConversationRepository>();
        services.AddScoped<ITicketRepository, TicketRepository>();
        services.AddScoped<IKnowledgeRepository, KnowledgeRepository>();
        services.AddScoped<IMetricsRepository, MetricsRepository>();
        services.AddSingleton<IPasswordHashService, PasswordHashService>();
        services.AddSingleton<ITokenService, TokenService>();
        services.AddSingleton<IActionConfirmation, ActionConfirmation>();
        services.AddSingleton<IDocumentTextExtractor, DocumentTextExtractor>();
        services.AddSingleton<IDocumentStorage, LocalDocumentStorage>();
        services.AddSingleton<MockLlmService>();
        services.AddSingleton<MockSpeechToTextService>();
        services.AddSingleton<MockTextToSpeechService>();
        services.AddSingleton<MockEmbeddingService>();
        services.AddHttpClient<GroqLlmService>();
        services.AddHttpClient<GroqSpeechToTextService>();
        services.AddHttpClient<OllamaEmbeddingService>();
        services.AddScoped<ILLMService>(sp => Select<ILLMService>(sp, sp.GetRequiredService<AiOptionsAccessor>().Llm, "Groq", sp.GetRequiredService<GroqLlmService>(), sp.GetRequiredService<MockLlmService>()));
        services.AddScoped<ISpeechToTextService>(sp => Select<ISpeechToTextService>(sp, sp.GetRequiredService<AiOptionsAccessor>().Speech, "Groq", sp.GetRequiredService<GroqSpeechToTextService>(), sp.GetRequiredService<MockSpeechToTextService>()));
        services.AddScoped<ITextToSpeechService, MockTextToSpeechService>();
        services.AddScoped<IEmbeddingService>(sp => Select<IEmbeddingService>(sp, sp.GetRequiredService<AiOptionsAccessor>().Embeddings, "Ollama", sp.GetRequiredService<OllamaEmbeddingService>(), sp.GetRequiredService<MockEmbeddingService>()));
        services.AddSingleton<AiOptionsAccessor>();
        return services;
    }

    private static TService Select<TService>(IServiceProvider services, string configured, string liveName, TService live, TService mock)
        where TService : class =>
        configured.Equals(liveName, StringComparison.OrdinalIgnoreCase) ? live : mock;
}

public sealed class AiOptionsAccessor(Microsoft.Extensions.Options.IOptions<AiOptions> options)
{
    public string Llm => options.Value.LlmProvider;
    public string Speech => options.Value.SpeechToTextProvider;
    public string Embeddings => options.Value.EmbeddingsProvider;
}
