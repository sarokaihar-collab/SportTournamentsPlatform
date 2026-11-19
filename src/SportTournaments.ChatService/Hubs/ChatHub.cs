using Microsoft.AspNetCore.SignalR;
using SportTournaments.ChatService.Contracts;
using SportTournaments.ChatService.Persistence.Documents;
using SportTournaments.ChatService.Persistence.Repositories;

namespace SportTournaments.ChatService.Hubs;

public sealed class ChatHub(ChatMessageRepository messageRepository)
    : Hub<IChatClient>
{
    private const int MaxMessageLength = 2000;

    // Temporary development identity.
    // Will be replaced with authenticated user context later.
    private static readonly Guid DevelopmentUserId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private const string DevelopmentUserDisplayName = "Development User";

    public async Task JoinTournament(Guid tournamentId)
    {
        if (tournamentId == Guid.Empty)
        {
            throw new HubException("Tournament ID cannot be empty.");
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, GetTournamentGroupName(tournamentId), Context.ConnectionAborted);
    }

    public async Task LeaveTournament(Guid tournamentId)
    {
        if (tournamentId == Guid.Empty)
        {
            throw new HubException("Tournament ID cannot be empty.");
        }

        await Groups.RemoveFromGroupAsync(Context.ConnectionId, GetTournamentGroupName(tournamentId), Context.ConnectionAborted);
    }

    public async Task SendMessage(Guid tournamentId, string text)
    {
        if (tournamentId == Guid.Empty)
        {
            throw new HubException("Tournament ID cannot be empty.");
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            throw new HubException("Message cannot be empty.");
        }

        var normalizedText = text.Trim();

        if (normalizedText.Length > MaxMessageLength)
        {
            throw new HubException($"Message cannot exceed {MaxMessageLength} characters.");
        }

        var message = new ChatMessageDocument
        {
            TournamentId = tournamentId,
            SenderUserId = DevelopmentUserId,
            SenderDisplayName = DevelopmentUserDisplayName,
            Text = normalizedText,
            SentAtUtc = DateTime.UtcNow
        };

        // 1. Persist message in MongoDB.
        await messageRepository.AddAsync(message, Context.ConnectionAborted);

        // 2. Create response DTO.
        var messageDto = new ChatMessageDto(message.Id.ToString(), message.TournamentId, message.SenderUserId, message.SenderDisplayName, message.Text, message.SentAtUtc);

        // 3. Broadcast to tournament participants.
        await Clients.Group(GetTournamentGroupName(tournamentId)).ReceiveMessage(messageDto);
    }

    private static string GetTournamentGroupName(Guid tournamentId)
    {
        return $"tournament:{tournamentId:N}";
    }
}