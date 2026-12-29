using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using SportTournaments.ChatService.Contracts;
using SportTournaments.ChatService.Exceptions;
using SportTournaments.ChatService.Persistence.Repositories;
using SportTournaments.ChatService.Services;
using SportTournaments.ChatService.Services.Models;

namespace SportTournaments.ChatService.Controllers;

[Authorize]
[ApiController]
[Route("api/tournaments/{tournamentId:guid}/messages")]
public sealed class ChatMessagesController(IChatMessageReader messageRepository, ITournamentChatAccessService tournamentChatAccessService, ILogger<ChatMessagesController> logger) : ControllerBase
{
    private const int _defaultPageSize = 50;
    private const int _maxPageSize = 100;

    [HttpGet]
    public async Task<ActionResult<ChatMessagesPageDto>> GetPage(Guid tournamentId, [FromQuery] int limit = _defaultPageSize, [FromQuery] DateTimeOffset? beforeSentAtUtc = null, [FromQuery] string? beforeId = null, CancellationToken cancellationToken = default)
    {
        if (tournamentId == Guid.Empty)
        {
            return BadRequest("Tournament ID cannot be empty.");
        }

        if (limit is < 1 or > _maxPageSize)
        {
            return BadRequest($"Limit must be between 1 and {_maxPageSize}.");
        }

        var hasTimestamp = beforeSentAtUtc.HasValue;
        var hasId = !string.IsNullOrWhiteSpace(beforeId);

        if (hasTimestamp != hasId)
        {
            return BadRequest("Both cursor parameters must be provided together.");
        }

        ObjectId? cursorId = null;

        if (hasId)
        {
            if (!ObjectId.TryParse(beforeId, out var parsedId))
            {
                return BadRequest("Cursor ID is invalid.");
            }

            cursorId = parsedId;
        }

        var accessFailure = await EnsureTournamentAccessAsync(tournamentId, cancellationToken).ConfigureAwait(false);

        if (accessFailure is not null)
        {
            return accessFailure;
        }

        var messages = await messageRepository.GetPageAsync(tournamentId, limit, beforeSentAtUtc?.UtcDateTime, cursorId, cancellationToken).ConfigureAwait(false);

        var hasMore = messages.Count > limit;

        var pageMessages = messages.Take(limit).ToArray();

        ChatMessagesCursorDto? nextCursor = null;

        if (hasMore && pageMessages.Length > 0)
        {
            var oldestMessage = pageMessages[^1];

            nextCursor = new ChatMessagesCursorDto(oldestMessage.SentAtUtc, oldestMessage.Id.ToString());
        }

        var items = pageMessages.Reverse().Select(message => new ChatMessageDto(message.Id.ToString(), message.TournamentId, message.SenderUserId, message.SenderDisplayName, message.Text, message.SentAtUtc)).ToArray();

        return Ok(new ChatMessagesPageDto(items, nextCursor));
    }

    [HttpGet("after")]
    public async Task<ActionResult<ChatMessagesPageDto>> GetPageAfter(Guid tournamentId, [FromQuery] int limit = _defaultPageSize, [FromQuery] DateTimeOffset? afterSentAtUtc = null, [FromQuery] string? afterId = null, CancellationToken cancellationToken = default)
    {
        if (tournamentId == Guid.Empty)
        {
            return BadRequest("Tournament ID cannot be empty.");
        }

        if (limit is < 1 or > _maxPageSize)
        {
            return BadRequest($"Limit must be between 1 and {_maxPageSize}.");
        }

        var hasTimestamp = afterSentAtUtc.HasValue;
        var hasId = !string.IsNullOrWhiteSpace(afterId);

        if (hasTimestamp != hasId)
        {
            return BadRequest("Both cursor parameters must be provided together.");
        }

        ObjectId? cursorId = null;

        if (hasId)
        {
            if (!ObjectId.TryParse(afterId, out var parsedId))
            {
                return BadRequest("Cursor ID is invalid.");
            }

            cursorId = parsedId;
        }

        var accessFailure = await EnsureTournamentAccessAsync(tournamentId, cancellationToken).ConfigureAwait(false);

        if (accessFailure is not null)
        {
            return accessFailure;
        }

        var messages = await messageRepository.GetPageAfterAsync(tournamentId, limit, afterSentAtUtc?.UtcDateTime, cursorId, cancellationToken).ConfigureAwait(false);

        var hasMore = messages.Count > limit;

        var pageMessages = messages.Take(limit).ToArray();

        ChatMessagesCursorDto? nextCursor = null;

        if (hasMore && pageMessages.Length > 0)
        {
            var newestMessage = pageMessages[^1];

            nextCursor = new ChatMessagesCursorDto(newestMessage.SentAtUtc, newestMessage.Id.ToString());
        }

        var items = pageMessages.Select(message => new ChatMessageDto(message.Id.ToString(), message.TournamentId, message.SenderUserId, message.SenderDisplayName, message.Text, message.SentAtUtc)).ToArray();

        return Ok(new ChatMessagesPageDto(items, nextCursor));
    }

    private async Task<ActionResult?> EnsureTournamentAccessAsync(Guid tournamentId, CancellationToken cancellationToken)
    {
        if (User.Identity?.IsAuthenticated != true)
        {
            return Unauthorized();
        }

        var issuer = User.FindFirst("iss")?.Value;
        var subject = User.FindFirst("sub")?.Value;

        if (string.IsNullOrWhiteSpace(issuer) || string.IsNullOrWhiteSpace(subject))
        {
            return Forbid();
        }

        try
        {
            var result = await tournamentChatAccessService.CheckTournamentChatAccessAsync(tournamentId, issuer, subject, cancellationToken).ConfigureAwait(false);

            return result.Status switch
            {
                TournamentChatAccessCheckStatus.AccessGranted => null,
                TournamentChatAccessCheckStatus.UserNotFound or
                TournamentChatAccessCheckStatus.TournamentNotFound or
                TournamentChatAccessCheckStatus.AccessDenied => Forbid(),

                _ => throw new InvalidOperationException($"Unexpected tournament chat access status: {result.Status}.")
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (TournamentChatAccessException exception)
        {
            logger.LogError(exception, "Failed to verify chat access for tournament {TournamentId}.", tournamentId);
            return Problem(title: "Tournament access verification is temporarily unavailable.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }
}
