using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportTournaments.Api.Contracts.Tournaments;
using SportTournaments.Application.Services.Authentication;
using SportTournaments.Application.Tournaments.Commands.CreateTournament;
using SportTournaments.Application.Tournaments.Commands.OpenTournamentRegistration;
using SportTournaments.Application.Tournaments.Interfaces;
using SportTournaments.Application.Tournaments.Queries;

namespace SportTournaments.Api.Controllers;

[ApiController]
[Route("api/tournaments")]
public sealed class TournamentsController(
    ITournamentListQuery tournamentListQuery,
    ICreateTournamentHandler createTournamentHandler,
    ICurrentUserService currentUserService,
    ITournamentDetailsQuery tournamentDetailsQuery,
    IOpenTournamentRegistrationHandler openTournamentRegistrationHandler) : ControllerBase

{
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] CreateTournamentRequest request, CancellationToken cancellationToken)
    {
        var userId = await currentUserService.GetUserAsync(cancellationToken).ConfigureAwait(false);

        var command = new CreateTournamentCommand(
            request.Name,
            userId,
            request.RegistrationDeadline!.Value,
            request.StartDate!.Value,
            request.EndDate!.Value,
            request.MaxTeams,
            request.PlayersOnFieldPerTeam);

        var tournamentId = await createTournamentHandler.HandleAsync(command, cancellationToken).ConfigureAwait(false);

        return Created($"/api/tournaments/{tournamentId}", new { id = tournamentId });
    }

    [HttpGet]
    [Authorize]
    [ProducesResponseType(typeof(IReadOnlyList<TournamentListItem>), 200)]
    public async Task<ActionResult<IReadOnlyList<TournamentListItem>>> Get(CancellationToken cancellationToken)
    {
        var tournaments = await tournamentListQuery.ExecuteAsync(cancellationToken).ConfigureAwait(false);

        return Ok(tournaments);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(TournamentListItem), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TournamentListItem>> GetById(Guid id, CancellationToken cancellationToken)
    {
        var tournament = await tournamentDetailsQuery.ExecuteAsync(id, cancellationToken).ConfigureAwait(false);

        if (tournament is null)
        {
            return NotFound();
        }

        return Ok(tournament);
    }

    [HttpPost("{id:guid}/registration/open")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> OpenRegistration(Guid id, CancellationToken cancellationToken)
    {
        var opened = await openTournamentRegistrationHandler.HandleAsync(new OpenTournamentRegistrationCommand(id), cancellationToken).ConfigureAwait(false);

        if (!opened)
        {
            return NotFound();
        }

        return NoContent();
    }
}
