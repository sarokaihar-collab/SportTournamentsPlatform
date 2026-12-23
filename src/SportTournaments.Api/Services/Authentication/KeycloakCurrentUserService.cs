using System.Security.Claims;
using SportTournaments.Application.Repositories;
using SportTournaments.Application.Services.Authentication;
using SportTournaments.Domain.Common;

namespace SportTournaments.Api.Authentication;

public sealed class KeycloakCurrentUserService(IHttpContextAccessor httpContextAccessor, IUserRepository userRepository, IConfiguration configuration) : ICurrentUserService
{
    private Guid? _userId;

    public async Task<Guid> GetUserAsync(CancellationToken cancellationToken = default)
    {
        if (_userId.HasValue)
        {
            return _userId.Value;
        }

        var principal = httpContextAccessor.HttpContext?.User;

        if (principal?.Identity?.IsAuthenticated != true)
        {
            throw new InvalidOperationException("The current user is not authenticated.");
        }

        var issuer = configuration["Authentication:Authority"] ?? throw new InvalidOperationException("Authentication:Authority is not configured.");
        var subject = FindClaim(principal, "sub", ClaimTypes.NameIdentifier) ?? throw new InvalidOperationException("The authenticated user does not have a subject claim.");
        var existingUser = await userRepository.GetByExternalIdentityAsync(issuer, subject, cancellationToken).ConfigureAwait(false);

        if (existingUser is not null)
        {
            _userId = existingUser.Id;
            return _userId.Value;
        }

        var email = FindClaim(principal, "email", ClaimTypes.Email) ?? throw new InvalidOperationException("The authenticated user does not have an email claim.");

        var displayName = GetDisplayName(principal) ?? throw new InvalidOperationException("The authenticated user does not have a display name.");

        var candidateUser = new User(displayName, email);

        var candidateIdentity = new UserIdentity(candidateUser.Id, issuer, subject);

        var user = await userRepository.GetOrCreateByExternalIdentityAsync(candidateUser, candidateIdentity, cancellationToken).ConfigureAwait(false);

        _userId = user.Id;

        return user.Id;
    }

    private static string? FindClaim(ClaimsPrincipal principal, params string[] claimTypes)
    {
        foreach (var claimType in claimTypes)
        {
            var value = principal.FindFirst(claimType)?.Value;

            if (!string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
        }

        return null;
    }

    private static string? GetDisplayName(ClaimsPrincipal principal)
    {
        var name = FindClaim(principal, "name", ClaimTypes.Name);

        if (name is not null)
        {
            return name;
        }

        var givenName = FindClaim(principal, "given_name");
        var familyName = FindClaim(principal, "family_name");

        var fullName = $"{givenName} {familyName}".Trim();

        if (!string.IsNullOrWhiteSpace(fullName))
        {
            return fullName;
        }

        return FindClaim(principal, "preferred_username");
    }
}
