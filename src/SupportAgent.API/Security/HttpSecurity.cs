using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using SupportAgent.Application.Abstractions;
using SupportAgent.Application.Common;
using SupportAgent.Application.Contracts;

namespace SupportAgent.API.Security;

public sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public bool IsAuthenticated => accessor.HttpContext?.User.Identity?.IsAuthenticated == true;
    public Guid UserId => Guid.Parse(Claim(ClaimTypes.NameIdentifier) ?? Claim("sub") ?? throw new ForbiddenException("Sign in required."));
    public Guid? CustomerId => Guid.TryParse(Claim("customer_id"), out var id) ? id : null;
    public bool IsAdmin => accessor.HttpContext?.User.IsInRole("Admin") == true;
    public string Email => Claim(ClaimTypes.Email) ?? Claim("email") ?? string.Empty;

    private string? Claim(string type) => accessor.HttpContext?.User.FindFirstValue(type);
}

public static class AuthCookies
{
    public const string Access = "support_auth";
    public const string Refresh = "support_refresh";

    public static void Set(HttpResponse response, AuthSession session)
    {
        response.Cookies.Append(Access, session.AccessToken, Create(session.AccessExpiresAt));
        response.Cookies.Append(Refresh, session.RefreshToken, Create(session.RefreshExpiresAt));
    }

    public static void Clear(HttpResponse response)
    {
        response.Cookies.Delete(Access);
        response.Cookies.Delete(Refresh);
    }

    public static void ReadFromCookie(JwtBearerOptions options)
    {
        options.Events ??= new JwtBearerEvents();
        var previous = options.Events.OnMessageReceived;
        options.Events.OnMessageReceived = async context =>
        {
            if (previous is not null)
            {
                await previous(context);
            }

            if (string.IsNullOrEmpty(context.Token) && context.Request.Cookies.TryGetValue(Access, out var token))
            {
                context.Token = token;
            }
        };
    }

    private static CookieOptions Create(DateTimeOffset expires) => new()
    {
        HttpOnly = true,
        Secure = false,
        SameSite = SameSiteMode.Lax,
        Expires = expires,
        Path = "/"
    };
}

public sealed class TurnCancellationRegistry : ITurnCancellation
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, CancellationTokenSource> _turns = new();

    public CancellationToken Link(Guid conversationId, CancellationToken requestToken)
    {
        var linked = CancellationTokenSource.CreateLinkedTokenSource(requestToken);
        _turns.AddOrUpdate(conversationId, linked, (_, existing) =>
        {
            existing.Dispose();
            return linked;
        });
        return linked.Token;
    }

    public void Cancel(Guid conversationId)
    {
        if (_turns.TryGetValue(conversationId, out var source))
        {
            source.Cancel();
        }
    }

    public void Complete(Guid conversationId)
    {
        if (_turns.TryRemove(conversationId, out var source))
        {
            source.Dispose();
        }
    }
}
