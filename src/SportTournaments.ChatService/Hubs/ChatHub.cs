using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using SportTournaments.ChatService.Contracts;
using SportTournaments.ChatService.Exceptions;
using SportTournaments.ChatService.Persistence.Documents;
using SportTournaments.ChatService.Persistence.Repositories;
using SportTournaments.ChatService.Services;
using SportTournaments.ChatService.Services.Models;

namespace SportTournaments.ChatService.Hubs;

[Authorize]
public sealed class ChatHub(IChatMessageWriter messageRepository, ITournamentChatAccessService tournamentChatAccessService, TournamentChatConnectionTracker connectionTracker) : Hub<IChatClient>
{
    private const int _maxMessageLength = 2000;

    private static readonly object _resolvedChatUserKey = new();

    public async Task JoinTournament(Guid tournamentId)
    {
        ValidateTournamentId(tournamentId);

        var currentUser = await GetCurrentUserForTournamentChatAsync(tournamentId).ConfigureAwait(false);

        await Groups.AddToGroupAsync(Context.ConnectionId, TournamentChatGroupNames.ForTournament(tournamentId), Context.ConnectionAborted).ConfigureAwait(false);

        connectionTracker.Add(Context.ConnectionId, tournamentId, currentUser.UserId);
    }

    public async Task LeaveTournament(Guid tournamentId)
    {
        ValidateTournamentId(tournamentId);

        await Groups.RemoveFromGroupAsync(Context.ConnectionId, TournamentChatGroupNames.ForTournament(tournamentId), Context.ConnectionAborted).ConfigureAwait(false);

        connectionTracker.Remove(Context.ConnectionId, tournamentId);
    }

    public async Task<ChatMessageDto> SendMessage(Guid tournamentId, Guid clientMessageId, string text)
    {
        ValidateTournamentId(tournamentId);

        if (clientMessageId == Guid.Empty)
        {
            throw new HubException("Client message ID cannot be empty.");
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            throw new HubException("Message cannot be empty.");
        }

        var normalizedText = text.Trim();

        if (normalizedText.Length > _maxMessageLength)
        {
            throw new HubException($"Message cannot exceed {_maxMessageLength} characters.");
        }

        var currentUser = await GetCurrentUserForTournamentChatAsync(tournamentId).ConfigureAwait(false);

        var message = new ChatMessageDocument
        {
            ClientMessageId = clientMessageId,
            TournamentId = tournamentId,
            SenderUserId = currentUser.UserId,
            SenderDisplayName = currentUser.DisplayName,
            Text = normalizedText,
            SentAtUtc = DateTime.UtcNow
        };

        ChatMessageDocument savedMessage;

        try
        {
            savedMessage = await messageRepository.SaveIdempotentlyAsync(message, Context.ConnectionAborted).ConfigureAwait(false);
        }
        catch (ChatMessageIdempotencyConflictException)
        {
            throw new HubException("Client message ID has already been used with different content.");
        }

        var messageDto = new ChatMessageDto(savedMessage.Id.ToString(), savedMessage.TournamentId, savedMessage.SenderUserId, savedMessage.SenderDisplayName, savedMessage.Text, savedMessage.SentAtUtc);

        await Clients.Group(TournamentChatGroupNames.ForTournament(tournamentId)).ReceiveMessage(messageDto).ConfigureAwait(false);

        return messageDto;
    }

    private async Task EnsureTournamentAccessAsync(Guid tournamentId, Guid userId)
    {
        try
        {
            var allowed = await tournamentChatAccessService.CheckTournamentUserAccessAsync(tournamentId, userId, Context.ConnectionAborted).ConfigureAwait(false);
            if (!allowed)
            {
                throw new HubException("You do not have access to this tournament chat.");
            }
        }
        catch (OperationCanceledException) when (Context.ConnectionAborted.IsCancellationRequested)
        {
            throw;
        }
        catch (TournamentChatAccessException)
        {
            throw new HubException("Tournament access verification is temporarily unavailable. Please try again.");
        }
    }

    private static void ValidateTournamentId(Guid tournamentId)
    {
        if (tournamentId == Guid.Empty)
        {
            throw new HubException("Tournament ID cannot be empty.");
        }
    }

    private async Task<ResolvedChatUser> GetCurrentUserForTournamentChatAsync(Guid tournamentId)
    {
        if (Context.Items.TryGetValue(_resolvedChatUserKey, out var cachedUser) && cachedUser is ResolvedChatUser resolvedCachedUser)
        {
            await EnsureTournamentAccessAsync(tournamentId, resolvedCachedUser.UserId).ConfigureAwait(false);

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
            var result = await tournamentChatAccessService.CheckTournamentChatAccessAsync(tournamentId, issuer, subject, Context.ConnectionAborted).ConfigureAwait(false);

            if (result.Status == TournamentChatAccessCheckStatus.UserNotFound)
            {
                if (result.User is not null)
                {
                    throw new InvalidOperationException("Main API returned a user for USER_NOT_FOUND status.");
                }

                throw new HubException("Your account is not registered in the platform.");
            }

            if (result.User is null)
            {
                throw new InvalidOperationException("Main API did not return a user for a resolved identity.");
            }

            // Cache identity, not access rights.
            Context.Items[_resolvedChatUserKey] = result.User;

            switch (result.Status)
            {
                case TournamentChatAccessCheckStatus.TournamentNotFound: throw new HubException("Tournament was not found.");

                case TournamentChatAccessCheckStatus.AccessDenied: throw new HubException("You do not have access to this tournament chat.");

                case TournamentChatAccessCheckStatus.AccessGranted: return result.User;

                default: throw new InvalidOperationException($"Unexpected tournament chat access status: {result.Status}.");
            }
        }
        catch (OperationCanceledException) when (Context.ConnectionAborted.IsCancellationRequested)
        {
            throw;
        }
        catch (TournamentChatAccessException)
        {
            throw new HubException("Tournament access verification is temporarily unavailable. Please try again.");
        }
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        connectionTracker.RemoveConnection(Context.ConnectionId);

        await base.OnDisconnectedAsync(exception).ConfigureAwait(false);
    }
}
