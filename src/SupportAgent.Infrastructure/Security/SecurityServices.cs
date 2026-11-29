using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using SupportAgent.Application.Abstractions;
using SupportAgent.Application.Contracts;
using SupportAgent.Domain.Entities;

namespace SupportAgent.Infrastructure.Security;

public sealed class AuthOptions
{
    public string Issuer { get; set; } = "support-agent";
    public string Audience { get; set; } = "support-agent";
    public string SigningKey { get; set; } = string.Empty;
    public int AccessTokenMinutes { get; set; } = 30;
    public int RefreshTokenDays { get; set; } = 7;
}

public sealed class PasswordHashService : IPasswordHashService
{
    private readonly PasswordHasher<User> _hasher = new();

    public string Hash(User user, string password) => _hasher.HashPassword(user, password);

    public bool Verify(User user, string password) =>
        _hasher.VerifyHashedPassword(user, user.PasswordHash, password) is PasswordVerificationResult.Success or PasswordVerificationResult.SuccessRehashNeeded;

    public bool VerifyHash(User user, string hash, string value) =>
        _hasher.VerifyHashedPassword(user, hash, value) is PasswordVerificationResult.Success or PasswordVerificationResult.SuccessRehashNeeded;
}

public sealed class TokenService(IOptions<AuthOptions> options) : ITokenService
{
    public AuthSession Issue(User user, Customer? customer)
    {
        var settings = options.Value;
        var expires = DateTimeOffset.UtcNow.AddMinutes(settings.AccessTokenMinutes);
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(ClaimTypes.Role, user.Role.ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email)
        };
        if (customer is not null)
        {
            claims.Add(new Claim("customer_id", customer.Id.ToString()));
        }

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.SigningKey));
        var token = new JwtSecurityToken(
            settings.Issuer,
            settings.Audience,
            claims,
            expires: expires.UtcDateTime,
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        var access = new JwtSecurityTokenHandler().WriteToken(token);
        var secret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var refresh = $"{user.Id:D}.{secret}";
        return new AuthSession(access, expires, refresh, DateTimeOffset.UtcNow.AddDays(settings.RefreshTokenDays));
    }

    public bool TryReadRefreshUser(string refreshToken, out Guid userId)
    {
        userId = Guid.Empty;
        var separator = refreshToken.IndexOf('.');
        return separator > 0 && Guid.TryParse(refreshToken[..separator], out userId);
    }
}

public sealed class ActionConfirmation(IOptions<AuthOptions> options) : IActionConfirmation
{
    private readonly ConcurrentDictionary<string, byte> _used = new();

    public string Issue(Guid customerId, string orderNumber, string action)
    {
        var expiry = DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds();
        var payload = $"{customerId:D}|{orderNumber}|{action}|{expiry}";
        var signature = Sign(payload);
        return $"{Base64Url(payload)}.{signature}";
    }

    public bool TryConsume(string token, Guid customerId, string orderNumber, string action)
    {
        if (string.IsNullOrWhiteSpace(token) || _used.ContainsKey(token))
        {
            return false;
        }

        var parts = token.Split('.');
        if (parts.Length != 2)
        {
            return false;
        }

        string payload;
        try
        {
            payload = Encoding.UTF8.GetString(Base64UrlDecode(parts[0]));
        }
        catch (FormatException)
        {
            return false;
        }

        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(Sign(payload)), Encoding.UTF8.GetBytes(parts[1])))
        {
            return false;
        }

        var fields = payload.Split('|');
        if (fields.Length != 4 || fields[0] != customerId.ToString("D") || fields[1] != orderNumber || fields[2] != action)
        {
            return false;
        }

        if (!long.TryParse(fields[3], out var expiry) || DateTimeOffset.UtcNow.ToUnixTimeSeconds() > expiry)
        {
            return false;
        }

        _used.TryAdd(token, 0);
        return true;
    }

    private string Sign(string payload)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(options.Value.SigningKey));
        return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(payload)));
    }

    private static string Base64Url(string value) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(value)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] Base64UrlDecode(string value)
    {
        var padded = value.Replace('-', '+').Replace('_', '/');
        padded = padded.PadRight(padded.Length + (4 - padded.Length % 4) % 4, '=');
        return Convert.FromBase64String(padded);
    }
}
