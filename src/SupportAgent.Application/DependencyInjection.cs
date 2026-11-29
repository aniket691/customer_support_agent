using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using SupportAgent.Application.Abstractions;
using SupportAgent.Application.Common;
using SupportAgent.Application.Services;
using SupportAgent.Application.Validation;

namespace SupportAgent.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IOrderService, OrderService>();
        services.AddScoped<ConversationService>();
        services.AddScoped<IConversationService>(sp => sp.GetRequiredService<ConversationService>());
        services.AddScoped<ISupportTurnService, SupportTurnService>();
        services.AddScoped<IKnowledgeBaseService, KnowledgeBaseService>();
        services.AddScoped<IEscalationService, EscalationService>();
        services.AddScoped<IAdminMetricsService, AdminMetricsService>();
        services.AddScoped<IToolExecutor, ToolExecutor>();
        services.AddSingleton<IClock, SystemClock>();
        services.AddValidatorsFromAssemblyContaining<RegisterRequestValidator>();
        return services;
    }
}
