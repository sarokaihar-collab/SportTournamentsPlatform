namespace SportTournaments.ChatService.Hubs;

public static class TournamentChatGroupNames
{
    public static string ForTournament(Guid tournamentId)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(tournamentId, Guid.Empty);

        return $"tournament:{tournamentId:N}";
    }
}
