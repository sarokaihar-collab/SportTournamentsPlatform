using SportTournaments.Domain.Common;

namespace SportTournaments.Application.Repositories;

public interface IUserRepository
{
    Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<User?> GetByExternalIdentityAsync(string issuer, string subject, CancellationToken cancellationToken = default);

    Task<User> GetOrCreateByExternalIdentityAsync(User user, UserIdentity identity, CancellationToken cancellationToken = default);
}
