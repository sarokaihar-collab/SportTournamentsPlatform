using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using SportTournaments.Api.Authentication;
using SportTournaments.Application.Repositories;
using SportTournaments.Domain.Common;

namespace SportTournaments.UnitTests.Api.Authentication;

public sealed class KeycloakCurrentUserServiceTests
{
    private const string _issuer =
        "http://localhost:8080/realms/sports-tournament";

    private const string _subject = "keycloak-user-123";

    [Fact]
    public async Task GetUserAsyncWhenUserIsNotAuthenticatedThrowsException()
    {
        // Arrange
        var repository = new StubUserRepository();
        var service = CreateService(
            new ClaimsPrincipal(new ClaimsIdentity()),
            repository);

        // Act
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.GetUserAsync());

        // Assert
        Assert.Equal("The current user is not authenticated.", exception.Message);
        Assert.Equal(0, repository.GetByExternalIdentityCallCount);
        Assert.Equal(0, repository.GetOrCreateCallCount);
    }

    [Fact]
    public async Task GetUserAsyncWhenUserAlreadyExistsReturnsExistingUserId()
    {
        // Arrange
        var existingUser = new User("Existing User", "existing@example.test");

        var repository = new StubUserRepository
        {
            ExistingUser = existingUser
        };

        // Email and display name are deliberately omitted.
        // They are not required for an already registered user.
        var principal = CreateAuthenticatedPrincipal(
            new Claim("sub", _subject));

        var service = CreateService(principal, repository);

        // Act
        var result = await service.GetUserAsync();

        // Assert
        Assert.Equal(existingUser.Id, result);

        Assert.Equal(1, repository.GetByExternalIdentityCallCount);
        Assert.Equal(0, repository.GetOrCreateCallCount);

        Assert.Equal(_issuer, repository.LastIssuer);
        Assert.Equal(_subject, repository.LastSubject);
    }

    [Fact]
    public async Task GetUserAsyncWhenUserDoesNotExistCreatesUserAndIdentity()
    {
        // Arrange
        const string email = "test.user@example.test";
        const string displayName = "Test User";

        var repository = new StubUserRepository();

        var principal = CreateAuthenticatedPrincipal(
            new Claim("sub", _subject),
            new Claim("email", email),
            new Claim("name", displayName));

        var service = CreateService(principal, repository);

        // Act
        var result = await service.GetUserAsync();

        // Assert
        Assert.NotEqual(Guid.Empty, result);

        Assert.NotNull(repository.CreatedUser);
        Assert.NotNull(repository.CreatedIdentity);

        Assert.Equal(result, repository.CreatedUser.Id);
        Assert.Equal(displayName, repository.CreatedUser.DisplayName);
        Assert.Equal(email, repository.CreatedUser.Email);

        Assert.Equal(result, repository.CreatedIdentity.UserId);
        Assert.Equal(_issuer, repository.CreatedIdentity.Issuer);
        Assert.Equal(_subject, repository.CreatedIdentity.Subject);

        Assert.Equal(1, repository.GetByExternalIdentityCallCount);
        Assert.Equal(1, repository.GetOrCreateCallCount);
    }

    [Fact]
    public async Task GetUserAsyncWhenCalledMultipleTimesUsesCachedUserId()
    {
        // Arrange
        var existingUser = new User("Existing User", "existing@example.test");

        var repository = new StubUserRepository
        {
            ExistingUser = existingUser
        };

        var principal = CreateAuthenticatedPrincipal(
            new Claim("sub", _subject));

        var service = CreateService(principal, repository);

        // Act
        var firstResult = await service.GetUserAsync();
        var secondResult = await service.GetUserAsync();

        // Assert
        Assert.Equal(existingUser.Id, firstResult);
        Assert.Equal(firstResult, secondResult);

        Assert.Equal(1, repository.GetByExternalIdentityCallCount);
        Assert.Equal(0, repository.GetOrCreateCallCount);
    }

    private static KeycloakCurrentUserService CreateService(
        ClaimsPrincipal principal,
        StubUserRepository repository)
    {
        var httpContext = new DefaultHttpContext
        {
            User = principal
        };

        var httpContextAccessor = new HttpContextAccessor
        {
            HttpContext = httpContext
        };

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Authentication:Authority"] = _issuer
            })
            .Build();

        return new KeycloakCurrentUserService(
            httpContextAccessor,
            repository,
            configuration);
    }

    private static ClaimsPrincipal CreateAuthenticatedPrincipal(
        params Claim[] claims)
    {
        var identity = new ClaimsIdentity(
            claims,
            authenticationType: "Bearer");

        return new ClaimsPrincipal(identity);
    }

    private sealed class StubUserRepository : IUserRepository
    {
        public User? ExistingUser { get; init; }

        public User? CreatedUser { get; private set; }

        public UserIdentity? CreatedIdentity { get; private set; }

        public int GetByExternalIdentityCallCount { get; private set; }

        public int GetOrCreateCallCount { get; private set; }

        public string? LastIssuer { get; private set; }

        public string? LastSubject { get; private set; }

        public Task<User?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<User?>(null);
        }

        public Task<User?> GetByExternalIdentityAsync(
            string issuer,
            string subject,
            CancellationToken cancellationToken = default)
        {
            GetByExternalIdentityCallCount++;

            LastIssuer = issuer;
            LastSubject = subject;

            return Task.FromResult(ExistingUser);
        }

        public Task<User> GetOrCreateByExternalIdentityAsync(
            User user,
            UserIdentity identity,
            CancellationToken cancellationToken = default)
        {
            GetOrCreateCallCount++;

            CreatedUser = user;
            CreatedIdentity = identity;

            return Task.FromResult(user);
        }
    }
}
