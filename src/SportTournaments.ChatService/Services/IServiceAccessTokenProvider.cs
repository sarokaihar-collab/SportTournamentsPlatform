namespace SportTournaments.ChatService.Services;

public interface IServiceAccessTokenProvider
{
    Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default);
}
