namespace SportTournaments.ChatService.Services.Models;

public enum TournamentChatAccessCheckStatus
{
    UserNotFound,
    TournamentNotFound,
    AccessDenied,
    AccessGranted
}

public sealed record TournamentChatAccessCheckResult(TournamentChatAccessCheckStatus Status, ResolvedChatUser? User);
