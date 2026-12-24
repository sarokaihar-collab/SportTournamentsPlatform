using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using SportTournaments.ChatService.Contracts;
using SportTournaments.ChatService.Exceptions;
using SportTournaments.ChatService.Persistence.Documents;
using SportTournaments.ChatService.Persistence.Repositories;
using SportTournaments.ChatService.Services;

namespace SportTournaments.ChatService.Hubs;

[Authorize]
public sealed class ChatHub(IChatMessageWriter messageRepository, ITournamentChatAccessService tournamentChatAccessService) : Hub<IChatClient>
{
    private const int _maxMessageLength = 2000;

    private static readonly object _resolvedChatUserKey = new();

    public async Task JoinTournament(Guid tournamentId)
    {
        ValidateTournamentId(tournamentId);

        await GetCurrentUserAsync().ConfigureAwait(false);

        await EnsureTournamentExistsAsync(tournamentId).ConfigureAwait(false);

        await Groups.AddToGroupAsync(Context.ConnectionId, GetTournamentGroupName(tournamentId), Context.ConnectionAborted).ConfigureAwait(false);
    }

    public async Task LeaveTournament(Guid tournamentId)
    {
        ValidateTournamentId(tournamentId);

        await Groups.RemoveFromGroupAsync(Context.ConnectionId, GetTournamentGroupName(tournamentId), Context.ConnectionAborted).ConfigureAwait(false);
    }

    public async Task SendMessage(Guid tournamentId, string text)
    {
        ValidateTournamentId(tournamentId);

        if (string.IsNullOrWhiteSpace(text))
        {
            throw new HubException("Message cannot be empty.");
        }

        var normalizedText = text.Trim();

        if (normalizedText.Length > _maxMessageLength)
        {
            throw new HubException($"Message cannot exceed {_maxMessageLength} characters.");
        }

        var currentUser = await GetCurrentUserAsync().ConfigureAwait(false);

        await EnsureTournamentExistsAsync(tournamentId).ConfigureAwait(false);

        var message = new ChatMessageDocument
        {
            TournamentId = tournamentId,
            SenderUserId = currentUser.UserId,
            SenderDisplayName = currentUser.DisplayName,
            Text = normalizedText,
            SentAtUtc = DateTime.UtcNow
        };

        await messageRepository.AddAsync(message, Context.ConnectionAborted).ConfigureAwait(false);

        var messageDto = new ChatMessageDto(message.Id.ToString(), message.TournamentId, message.SenderUserId, message.SenderDisplayName, message.Text, message.SentAtUtc);

        await Clients.Group(GetTournamentGroupName(tournamentId)).ReceiveMessage(messageDto).ConfigureAwait(false);
    }

    private async Task EnsureTournamentExistsAsync(Guid tournamentId)
    {
        try
        {
            var exists = await tournamentChatAccessService.TournamentExistsAsync(tournamentId, Context.ConnectionAborted).ConfigureAwait(false);

            if (!exists)
            {
                throw new HubException("Tournament was not found.");
            }
        }
        catch (OperationCanceledException) when (Context.ConnectionAborted.IsCancellationRequested)
        {
            throw;
        }
        catch (TournamentChatAccessException)
        {
            throw new HubException("Tournament verification is temporarily unavailable. Please try again.");
        }
    }

    private static void ValidateTournamentId(Guid tournamentId)
    {
        if (tournamentId == Guid.Empty)
        {
            throw new HubException("Tournament ID cannot be empty.");
        }
    }

    private static string GetTournamentGroupName(Guid tournamentId)
    {
        return $"tournament:{tournamentId:N}";
    }

    private async Task<ResolvedChatUser> GetCurrentUserAsync()
    {
        if (Context.Items.TryGetValue(_resolvedChatUserKey, out var cachedUser) && cachedUser is ResolvedChatUser resolvedCachedUser)
        {
            return resolvedCachedUser;
        }

        var principal = Context.User;

        if (principal?.Identity?.IsAuthenticated != true)
        {
            throw new HubException("Authentication is required.");
        }

        var issuer = principal.FindFirst("iss")?.Value;
        var subject = principal.FindFirst("sub")?.Value;

        if (string.IsNullOrWhiteSpace(issuer) || string.IsNullOrWhiteSpace(subject))
        {
            throw new HubException("Authenticated user identity is incomplete.");
        }

        try
        {
            var user = await tournamentChatAccessService.ResolveUserIdentityAsync(issuer, subject, Context.ConnectionAborted).ConfigureAwait(false);

            if (user is null)
            {
                throw new HubException("Your account is not registered in the platform.");
            }

            Context.Items[_resolvedChatUserKey] = user;

            return user;
        }
        catch (OperationCanceledException) when (Context.ConnectionAborted.IsCancellationRequested)
        {
            throw;
        }
        catch (TournamentChatAccessException)
        {
            throw new HubException("User identity verification is temporarily unavailable. Please try again.");
        }
    }
}
