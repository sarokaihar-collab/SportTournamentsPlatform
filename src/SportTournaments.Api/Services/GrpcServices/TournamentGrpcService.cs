using Grpc.Core;
using SportTournaments.Application.Contracts;
using SportTournaments.Application.Repositories;
using SportTournaments.Application.Tournaments.Interfaces;
using SportTournaments.Contracts.Tournaments.V1;

public sealed class TournamentGrpcService(ITournamentDetailsQuery tournamentDetailsQuery, IUserRepository userRepository, IConfiguration configuration, ITournamentChatAccessQuery tournamentChatAccessQuery)
    : TournamentService.TournamentServiceBase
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

    public override async Task<ResolveUserIdentityResponse> ResolveUserIdentity(ResolveUserIdentityRequest request, ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.Issuer) || request.Issuer.Length > 500)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Issuer is invalid."));
        }

        if (string.IsNullOrWhiteSpace(request.Subject) || request.Subject.Length > 255)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Subject is invalid."));
        }

        var expectedIssuer = configuration["Authentication:Authority"] ?? throw new InvalidOperationException("Authentication:Authority is not configured.");

        if (!string.Equals(request.Issuer, expectedIssuer, StringComparison.Ordinal))
        {
            throw new RpcException(new Status(StatusCode.PermissionDenied, "Issuer is not allowed."));
        }

        var user = await userRepository.GetByExternalIdentityAsync(request.Issuer, request.Subject, context.CancellationToken).ConfigureAwait(false);

        if (user is null)
        {
            return new ResolveUserIdentityResponse
            {
                Found = false
            };
        }

        return new ResolveUserIdentityResponse
        {
            Found = true,
            UserId = user.Id.ToString("D"),
            DisplayName = user.DisplayName
        };
    }

    public override async Task<CheckTournamentUserAccessResponse> CheckTournamentUserAccess(CheckTournamentUserAccessRequest request, ServerCallContext context)
    {
        if (!Guid.TryParse(request.TournamentId, out var tournamentId) || tournamentId == Guid.Empty)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Tournament ID must be a valid non-empty GUID."));
        }

        if (!Guid.TryParse(request.UserId, out var userId) || userId == Guid.Empty)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "User ID must be a valid non-empty GUID."));
        }

        var allowed = await tournamentChatAccessQuery.CanAccessAsync(tournamentId, userId, context.CancellationToken).ConfigureAwait(false);

        return new CheckTournamentUserAccessResponse
        {
            Allowed = allowed
        };
    }

    public override async Task<CheckTournamentChatAccessResponse> CheckTournamentChatAccess(CheckTournamentChatAccessRequest request, ServerCallContext context)
    {
        if (!Guid.TryParse(request.TournamentId, out var tournamentId) || tournamentId == Guid.Empty)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Tournament ID must be a valid non-empty GUID."));
        }

        if (string.IsNullOrWhiteSpace(request.Issuer) || request.Issuer.Length > 500)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Issuer is invalid."));
        }

        if (string.IsNullOrWhiteSpace(request.Subject) || request.Subject.Length > 255)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Subject is invalid."));
        }

        var expectedIssuer = configuration["Authentication:Authority"] ?? throw new InvalidOperationException("Authentication:Authority is not configured.");

        if (!string.Equals(request.Issuer, expectedIssuer, StringComparison.Ordinal))
        {
            throw new RpcException(new Status(StatusCode.PermissionDenied, "Issuer is not allowed."));
        }

        var user = await userRepository.GetByExternalIdentityAsync(request.Issuer, request.Subject, context.CancellationToken).ConfigureAwait(false);

        if (user is null)
        {
            return new CheckTournamentChatAccessResponse
            {
                Status = CheckTournamentChatAccessStatus.UserNotFound
            };
        }

        var accessResult = await tournamentChatAccessQuery.GetAccessStatusAsync(tournamentId, user.Id, context.CancellationToken).ConfigureAwait(false);

        var status = accessResult switch
        {
            TournamentChatAccessResult.TournamentNotFound => CheckTournamentChatAccessStatus.TournamentNotFound,

            TournamentChatAccessResult.AccessDenied => CheckTournamentChatAccessStatus.AccessDenied,

            TournamentChatAccessResult.AccessGranted => CheckTournamentChatAccessStatus.AccessGranted,

            _ => throw new InvalidOperationException($"Unexpected tournament chat access result: {accessResult}.")
        };

        return new CheckTournamentChatAccessResponse
        {
            Status = status,
            UserId = user.Id.ToString("D"),
            DisplayName = user.DisplayName
        };
    }
}
