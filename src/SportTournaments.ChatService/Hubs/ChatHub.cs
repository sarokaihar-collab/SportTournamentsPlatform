using Microsoft.AspNetCore.SignalR;
using SportTournaments.ChatService.Contracts;
using SportTournaments.ChatService.Persistence.Documents;
using SportTournaments.ChatService.Persistence.Repositories;
using SportTournaments.ChatService.Services;
using SportTournaments.ChatService.Services.Exceptions;

namespace SportTournaments.ChatService.Hubs;

public sealed class ChatHub(IChatMessageWriter messageRepository, ITournamentChatAccessService tournamentChatAccessService) : Hub<IChatClient>
{
    private const int _maxMessageLength = 2000;

    // Temporary development identity.
    // Will be replaced with authenticated user context later.
    private static readonly Guid _developmentUserId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private const string _developmentUserDisplayName = "Development User";

    public async Task JoinTournament(Guid tournamentId)
    {
        ValidateTournamentId(tournamentId);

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

        await EnsureTournamentExistsAsync(tournamentId).ConfigureAwait(false);

        var message = new ChatMessageDocument
        {
            TournamentId = tournamentId,
            SenderUserId = _developmentUserId,
            SenderDisplayName = _developmentUserDisplayName,
            Text = normalizedText,
            SentAtUtc = DateTime.UtcNow
        };

        await messageRepository.AddAsync(message, Context.ConnectionAborted).ConfigureAwait(false);

        var messageDto = new ChatMessageDto(
            message.Id.ToString(),
            message.TournamentId,
            message.SenderUserId,
            message.SenderDisplayName,
            message.Text,
            message.SentAtUtc);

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
}
