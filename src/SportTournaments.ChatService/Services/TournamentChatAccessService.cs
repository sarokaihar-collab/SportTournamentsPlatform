using Grpc.Core;
using SportTournaments.Contracts.Tournaments.V1;
using SportTournaments.ChatService.Services.Exceptions;

namespace SportTournaments.ChatService.Services;

public sealed class TournamentChatAccessService(TournamentService.TournamentServiceClient tournamentServiceClient) : ITournamentChatAccessService
{
    private static readonly TimeSpan _requestTimeout = TimeSpan.FromSeconds(5);

    public async Task<bool> TournamentExistsAsync(Guid tournamentId, CancellationToken cancellationToken)
    {
        if (tournamentId == Guid.Empty)
        {
            throw new ArgumentException("Tournament ID cannot be empty.", nameof(tournamentId));
        }

        var request = new CheckTournamentExistsRequest
        {
            TournamentId = tournamentId.ToString("D")
        };

        try
        {
            var response = await tournamentServiceClient
                .CheckTournamentExistsAsync(request, deadline: DateTime.UtcNow.Add(_requestTimeout), cancellationToken: cancellationToken)
                .ResponseAsync
                .ConfigureAwait(false);

            return response.Exists;
        }
        catch (RpcException exception) when (exception.StatusCode == StatusCode.Cancelled && cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException("Tournament verification was cancelled.", exception, cancellationToken);
        }
        catch (RpcException exception)
        {
            throw new TournamentChatAccessException("Failed to verify tournament availability.", exception);
        }
    }
}
