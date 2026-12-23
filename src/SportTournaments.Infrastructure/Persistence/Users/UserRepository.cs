using Microsoft.EntityFrameworkCore;
using SportTournaments.Application.Repositories;
using SportTournaments.Domain.Common;

namespace SportTournaments.Infrastructure.Persistence.Users;

public sealed class UserRepository(PlatformDbContext dbContext) : IUserRepository
{
    public Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return dbContext.Users.AsNoTracking().SingleOrDefaultAsync(user => user.Id == id, cancellationToken);
    }

    public Task<User?> GetByExternalIdentityAsync(string issuer, string subject, CancellationToken cancellationToken = default)
    {
        return dbContext.UserIdentities.AsNoTracking()
            .Where(identity => identity.Issuer == issuer && identity.Subject == subject)
            .Join(dbContext.Users.AsNoTracking(), identity => identity.UserId, user => user.Id, (_, user) => user)
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<User> GetOrCreateByExternalIdentityAsync(User user, UserIdentity identity, CancellationToken cancellationToken = default)
    {
        var existingUser = await GetByExternalIdentityAsync(identity.Issuer, identity.Subject, cancellationToken).ConfigureAwait(false);

        if (existingUser is not null)
        {
            return existingUser;
        }

        dbContext.Users.Add(user);
        dbContext.UserIdentities.Add(identity);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            return user;
        }
        catch (DbUpdateException)
        {
            dbContext.Entry(user).State = EntityState.Detached;
            dbContext.Entry(identity).State = EntityState.Detached;

            var concurrentUser = await GetByExternalIdentityAsync(identity.Issuer, identity.Subject, cancellationToken).ConfigureAwait(false);

            if (concurrentUser is not null)
            {
                return concurrentUser;
            }

            throw;
        }
    }
}
