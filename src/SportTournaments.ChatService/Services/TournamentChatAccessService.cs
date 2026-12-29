using Grpc.Core;
using SportTournaments.ChatService.Exceptions;
using SportTournaments.ChatService.Services.Models;
using SportTournaments.Contracts.Tournaments.V1;

namespace SportTournaments.ChatService.Services;

public sealed class TournamentChatAccessService(TournamentService.TournamentServiceClient tournamentServiceClient, ILogger<TournamentChatAccessService> logger) : ITournamentChatAccessService
{
    private static readonly TimeSpan _requestTimeout = TimeSpan.FromSeconds(15);

    public async Task<bool> CheckTournamentUserAccessAsync(Guid tournamentId, Guid userId, CancellationToken cancellationToken)
    {
        if (tournamentId == Guid.Empty)
        {
            throw new ArgumentException("Tournament ID cannot be empty.", nameof(tournamentId));
        }

        if (userId == Guid.Empty)
        {
            throw new ArgumentException("User ID cannot be empty.", nameof(userId));
        }

        var request = new CheckTournamentUserAccessRequest
        {
            TournamentId = tournamentId.ToString("D"),
            UserId = userId.ToString("D")
        };

        try
        {
            var response = await tournamentServiceClient.CheckTournamentUserAccessAsync(request, deadline: DateTime.UtcNow.Add(_requestTimeout), cancellationToken: cancellationToken).ResponseAsync.ConfigureAwait(false);
            return response.Allowed;
        }
        catch (RpcException exception) when (exception.StatusCode == StatusCode.Cancelled && cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException("Tournament access verification was cancelled.", exception, cancellationToken);
        }
        catch (RpcException exception)
        {
            logger.LogError(exception, "gRPC CheckTournamentUserAccess failed. StatusCode: {StatusCode}, Detail: {Detail}", exception.StatusCode, exception.Status.Detail);
            throw new TournamentChatAccessException("Failed to verify tournament user access.", exception);
        }
    }

    public async Task<TournamentChatAccessCheckResult> CheckTournamentChatAccessAsync(Guid tournamentId, string issuer, string subject, CancellationToken cancellationToken)
    {
        if (tournamentId == Guid.Empty)
        {
            throw new ArgumentException("Tournament ID cannot be empty.", nameof(tournamentId));
        }

        if (string.IsNullOrWhiteSpace(issuer) || issuer.Length > 500)
        {
            throw new ArgumentException("Issuer is invalid.", nameof(issuer));
        }

        if (string.IsNullOrWhiteSpace(subject) || subject.Length > 255)
        {
            throw new ArgumentException("Subject is invalid.", nameof(subject));
        }

        var request = new CheckTournamentChatAccessRequest
        {
            TournamentId = tournamentId.ToString("D"),
            Issuer = issuer,
            Subject = subject
        };

        CheckTournamentChatAccessResponse response;

        try
        {
            response = await tournamentServiceClient
                .CheckTournamentChatAccessAsync(request, deadline: DateTime.UtcNow.Add(_requestTimeout), cancellationToken: cancellationToken)
                .ResponseAsync
                .ConfigureAwait(false);
        }
        catch (RpcException exception) when (exception.StatusCode == StatusCode.Cancelled && cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException("Tournament chat access verification was cancelled.", exception, cancellationToken);
        }
        catch (RpcException exception)
        {
            logger.LogError(exception, "gRPC CheckTournamentChatAccess failed. StatusCode: {StatusCode}, Detail: {Detail}", exception.StatusCode, exception.Status.Detail);

            throw new TournamentChatAccessException("Failed to verify tournament chat access.", exception);
        }

        var status = response.Status switch
        {
            CheckTournamentChatAccessStatus.UserNotFound => TournamentChatAccessCheckStatus.UserNotFound,

            CheckTournamentChatAccessStatus.TournamentNotFound => TournamentChatAccessCheckStatus.TournamentNotFound,

            CheckTournamentChatAccessStatus.AccessDenied => TournamentChatAccessCheckStatus.AccessDenied,

            CheckTournamentChatAccessStatus.AccessGranted => TournamentChatAccessCheckStatus.AccessGranted,

            _ => throw new InvalidOperationException($"Main API returned an unsupported tournament chat access status: {response.Status}.")
        };

        if (status == TournamentChatAccessCheckStatus.UserNotFound)
        {
            return new TournamentChatAccessCheckResult(status, null);
        }

        if (!Guid.TryParse(response.UserId, out var userId) || userId == Guid.Empty)
        {
            throw new InvalidOperationException("Main API returned an invalid user ID.");
        }

        if (string.IsNullOrWhiteSpace(response.DisplayName))
        {
            throw new InvalidOperationException("Main API returned an empty display name.");
        }

        var user = new ResolvedChatUser(userId, response.DisplayName);

        return new TournamentChatAccessCheckResult(status, user);
    }

    public async Task<ResolvedChatUser?> ResolveUserIdentityAsync(string issuer, string subject, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(issuer))
        {
            throw new ArgumentException("Issuer cannot be empty.", nameof(issuer));
        }

        if (string.IsNullOrWhiteSpace(subject))
        {
            throw new ArgumentException("Subject cannot be empty.", nameof(subject));
        }

        var request = new ResolveUserIdentityRequest
        {
            Issuer = issuer,
            Subject = subject
        };

        try
        {
            var response = await tournamentServiceClient.ResolveUserIdentityAsync(request, deadline: DateTime.UtcNow.Add(_requestTimeout), cancellationToken: cancellationToken).ResponseAsync.ConfigureAwait(false);

            if (!response.Found)
            {
                return null;
            }

            if (!Guid.TryParse(response.UserId, out var userId) || userId == Guid.Empty)
            {
                throw new InvalidOperationException("Main API returned an invalid user ID.");
            }

            if (string.IsNullOrWhiteSpace(response.DisplayName))
            {
                throw new InvalidOperationException("Main API returned an empty display name.");
            }

            return new ResolvedChatUser(userId, response.DisplayName);
        }
        catch (RpcException exception) when (exception.StatusCode == StatusCode.Cancelled && cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException("User identity resolution was cancelled.", exception, cancellationToken);
        }
        catch (RpcException exception)
        {
            throw new TournamentChatAccessException("Failed to resolve user identity.", exception);
        }
    }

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
            logger.LogError(exception, "gRPC CheckTournamentExists failed. StatusCode: {StatusCode}, Detail: {Detail}", exception.StatusCode, exception.Status.Detail);
            throw new TournamentChatAccessException("Failed to verify tournament availability.", exception);
        }
    }
}
