using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SportTournaments.Domain.Common;
using SportTournaments.Infrastructure.Persistence;
using SportTournaments.Infrastructure.Persistence.Users;

namespace SportTournaments.IntegrationTests.Infrastructure.Persistence;

public sealed class UserRepositoryConcurrencyTests : IClassFixture<PostgreSqlFixture>
{
    private readonly PostgreSqlFixture _fixture;

    public UserRepositoryConcurrencyTests(PostgreSqlFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task GetOrCreateByExternalIdentityAsyncWhenCalledConcurrentlyCreatesOnlyOneUser()
    {
        // Arrange
        var suffix = Guid.NewGuid().ToString("N");
        var issuer = $"https://test.local/realms/{suffix}";
        var subject = Guid.NewGuid().ToString("N");

        var firstUser = new User("First Candidate", $"first-{suffix}@example.test");
        var secondUser = new User("Second Candidate", $"second-{suffix}@example.test");
        var firstIdentity = new UserIdentity(firstUser.Id, issuer, subject);
        var secondIdentity = new UserIdentity(secondUser.Id, issuer, subject);

        var lookupBarrier = new ConcurrentIdentityLookupBarrier();

        try
        {
            await using var firstContext = CreateDbContext(lookupBarrier);
            await using var secondContext = CreateDbContext(lookupBarrier);

            var firstRepository = new UserRepository(firstContext);
            var secondRepository = new UserRepository(secondContext);

            var startSignal = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            // Act
            var firstTask = Task.Run(async () =>
            {
                await startSignal.Task.ConfigureAwait(false);

                return await firstRepository.GetOrCreateByExternalIdentityAsync(firstUser, firstIdentity);
            });

            var secondTask = Task.Run(async () =>
            {
                await startSignal.Task.ConfigureAwait(false);

                return await secondRepository.GetOrCreateByExternalIdentityAsync(secondUser, secondIdentity);
            });

            startSignal.SetResult(true);

            var results = await Task.WhenAll(firstTask, secondTask);

            // Assert: both requests received the same local user.
            Assert.Equal(results[0].Id, results[1].Id);

            // Both initial lookups were completed before either insert.
            // The third lookup is the recovery query after the unique conflict.
            Assert.Equal(3, lookupBarrier.LookupCount);

            await using var verificationContext = _fixture.CreateDbContext();

            var persistedIdentity = await verificationContext.UserIdentities.AsNoTracking().SingleAsync(identity => identity.Issuer == issuer && identity.Subject == subject);

            var persistedUser = await verificationContext.Users.AsNoTracking().SingleAsync(user => user.Id == persistedIdentity.UserId);

            Assert.Equal(results[0].Id, persistedUser.Id);

            var candidateUsersCount = await verificationContext.Users.CountAsync(user => user.Email == firstUser.Email || user.Email == secondUser.Email);

            Assert.Equal(1, candidateUsersCount);
        }
        finally
        {
            await CleanupAsync(issuer, subject, firstUser.Email, secondUser.Email);
        }
    }

    private PlatformDbContext CreateDbContext(DbCommandInterceptor interceptor)
    {
        var options = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(_fixture.ConnectionString)
            .AddInterceptors(interceptor)
            .Options;

        return new PlatformDbContext(options);
    }

    private async Task CleanupAsync(string issuer, string subject, string firstEmail, string secondEmail)
    {
        await using var context = _fixture.CreateDbContext();

        var identities = await context.UserIdentities.Where(identity => identity.Issuer == issuer && identity.Subject == subject).ToListAsync();

        var userIds = identities.Select(identity => identity.UserId).ToArray();

        var users = await context.Users.Where(user => userIds.Contains(user.Id) || user.Email == firstEmail || user.Email == secondEmail).ToListAsync();

        context.UserIdentities.RemoveRange(identities);
        context.Users.RemoveRange(users);

        await context.SaveChangesAsync();
    }

    private sealed class ConcurrentIdentityLookupBarrier : DbCommandInterceptor
    {
        private readonly TaskCompletionSource<bool> _bothLookupsCompleted = new(TaskCreationOptions.RunContinuationsAsynchronously);

        private int _lookupCount;

        public int LookupCount => Volatile.Read(ref _lookupCount);

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken = default)
        {
            var sql = command.CommandText.TrimStart();

            if (sql.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) && sql.Contains("user_identities", StringComparison.OrdinalIgnoreCase))
            {
                var currentCount = Interlocked.Increment(ref _lookupCount);

                if (currentCount == 2)
                {
                    _bothLookupsCompleted.TrySetResult(true);
                }

                if (currentCount <= 2)
                {
                    await _bothLookupsCompleted.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken).ConfigureAwait(false);
                }
            }

            return result;
        }
    }
}
