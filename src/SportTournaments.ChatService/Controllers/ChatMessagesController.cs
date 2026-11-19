using Microsoft.AspNetCore.Mvc;
using SportTournaments.ChatService.Contracts;
using SportTournaments.ChatService.Persistence.Repositories;

namespace SportTournaments.ChatService.Controllers;

[ApiController]
[Route("api/tournaments/{tournamentId:guid}/messages")]
public sealed class ChatMessagesController(ChatMessageRepository messageRepository)
    : ControllerBase
{
    private const int DefaultPageSize = 50;
    private const int MaxPageSize = 100;

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ChatMessageDto>>> GetLatest(Guid tournamentId, [FromQuery] int limit = DefaultPageSize, CancellationToken cancellationToken = default)
    {
        if (tournamentId == Guid.Empty)
        {
            return BadRequest("Tournament ID cannot be empty.");
        }

        if (limit is < 1 or > MaxPageSize)
        {
            return BadRequest($"Limit must be between 1 and {MaxPageSize}.");
        }

        var messages = await messageRepository.GetLatestAsync(tournamentId, limit, cancellationToken);

        var result = messages
            .Reverse()
            .Select(message => new ChatMessageDto(
                message.Id.ToString(),
                message.TournamentId,
                message.SenderUserId,
                message.SenderDisplayName,
                message.Text,
                message.SentAtUtc))
            .ToArray();

        return Ok(result);
    }
}
