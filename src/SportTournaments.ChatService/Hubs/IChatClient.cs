using SportTournaments.ChatService.Contracts;

namespace SportTournaments.ChatService.Hubs;

public interface IChatClient
{
    Task ReceiveMessage(ChatMessageDto message);
}
