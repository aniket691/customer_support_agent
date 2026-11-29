using FluentValidation;
using Microsoft.Extensions.Logging;
using SupportAgent.Application.Abstractions;
using SupportAgent.Application.Common;
using SupportAgent.Application.Contracts;
using SupportAgent.Domain.Entities;
using SupportAgent.Domain.Enums;

namespace SupportAgent.Application.Services;

public sealed class AuthService(
    IUserRepository users,
    IPasswordHashService passwords,
    ITokenService tokens,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IClock clock,
    IValidator<RegisterRequest> registerValidator,
    IValidator<LoginRequest> loginValidator,
    ILogger<AuthService> logger) : IAuthService
{
    public async Task<CurrentUserDto> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken)
    {
        await ValidateAsync(registerValidator, request, cancellationToken);
        var email = request.Email.Trim().ToLowerInvariant();
        if (await users.FindByEmailAsync(email, cancellationToken) is not null)
        {
            throw new AppValidationException([new FluentValidation.Results.ValidationFailure("Email", "An account with this email already exists.")]);
        }

        var now = clock.UtcNow;
        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = email,
            Role = UserRole.Customer,
            CreatedAt = now,
            UpdatedAt = now
        };
        user.PasswordHash = passwords.Hash(user, request.Password);
        user.Customer = new Customer
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            FullName = request.FullName.Trim(),
            Phone = string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim(),
            CreatedAt = now,
            UpdatedAt = now
        };
        await users.AddAsync(user, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Registered customer {UserId}", user.Id);
        return ToDto(user);
    }

    public async Task<(CurrentUserDto User, AuthSession Session)> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        await ValidateAsync(loginValidator, request, cancellationToken);
        var email = request.Email.Trim().ToLowerInvariant();
        var user = await users.FindByEmailAsync(email, cancellationToken);
        if (user is null || !passwords.Verify(user, request.Password))
        {
            throw new AppValidationException([new FluentValidation.Results.ValidationFailure("Email", "Email or password is incorrect.")]);
        }

        var session = tokens.Issue(user, user.Customer);
        user.RefreshTokenHash = passwords.Hash(user, session.RefreshToken);
        user.RefreshTokenExpiresAt = session.RefreshExpiresAt;
        user.UpdatedAt = clock.UtcNow;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return (ToDto(user), session);
    }

    public async Task<(CurrentUserDto User, AuthSession Session)> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken) || !tokens.TryReadRefreshUser(refreshToken, out var userId))
        {
            throw new ForbiddenException("Refresh token is missing.");
        }

        var user = await users.FindByIdAsync(userId, cancellationToken);
        if (user is null || user.RefreshTokenExpiresAt is null || user.RefreshTokenExpiresAt < clock.UtcNow || user.RefreshTokenHash is null || !passwords.VerifyHash(user, user.RefreshTokenHash, refreshToken))
        {
            throw new ForbiddenException("Refresh token is invalid.");
        }

        var session = tokens.Issue(user, user.Customer);
        user.RefreshTokenHash = passwords.Hash(user, session.RefreshToken);
        user.RefreshTokenExpiresAt = session.RefreshExpiresAt;
        user.UpdatedAt = clock.UtcNow;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return (ToDto(user), session);
    }

    public async Task LogoutAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(userId, cancellationToken);
        if (user is null)
        {
            return;
        }

        user.RefreshTokenHash = null;
        user.RefreshTokenExpiresAt = null;
        user.UpdatedAt = clock.UtcNow;
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<CurrentUserDto> MeAsync(CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            throw new ForbiddenException("Sign in required.");
        }

        var user = await users.FindByIdAsync(currentUser.UserId, cancellationToken)
            ?? throw new NotFoundException("User was not found.");
        return ToDto(user);
    }

    private static async Task ValidateAsync<T>(IValidator<T> validator, T request, CancellationToken cancellationToken)
    {
        var result = await validator.ValidateAsync(request, cancellationToken);
        if (!result.IsValid)
        {
            throw new AppValidationException(result.Errors);
        }
    }

    private static CurrentUserDto ToDto(User user) => new(
        user.Id,
        user.Email,
        user.Role.ToString(),
        user.Customer?.Id,
        user.Customer?.FullName);
}
