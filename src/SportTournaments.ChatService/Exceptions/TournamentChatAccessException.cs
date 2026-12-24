namespace SportTournaments.ChatService.Exceptions;

public sealed class TournamentChatAccessException(string message, Exception innerException) : Exception(message, innerException);
