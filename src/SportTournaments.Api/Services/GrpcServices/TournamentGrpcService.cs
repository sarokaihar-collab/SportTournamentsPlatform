using Grpc.Core;
using SportTournaments.Application.Tournaments.Interfaces;
using SportTournaments.Contracts.Tournaments.V1;

namespace SportTournaments.Api.GrpcServices;

public sealed class TournamentGrpcService(ITournamentDetailsQuery tournamentDetailsQuery) : TournamentService.TournamentServiceBase
{
    public override async Task<CheckTournamentExistsResponse> CheckTournamentExists(CheckTournamentExistsRequest request, ServerCallContext context)
    {
        if (!Guid.TryParse(request.TournamentId, out var tournamentId) || tournamentId == Guid.Empty)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Tournament ID must be a valid non-empty GUID."));
        }

        var tournament = await tournamentDetailsQuery.ExecuteAsync(tournamentId, context.CancellationToken).ConfigureAwait(false);

        return new CheckTournamentExistsResponse
        {
            Exists = tournament is not null
        };
    }
}
