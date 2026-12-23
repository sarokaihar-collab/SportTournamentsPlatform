namespace SportTournaments.Application.Services.Authentication;

public interface ICurrentUserService
{
    Task<Guid> GetUserAsync(CancellationToken cancellationToken = default);
}
