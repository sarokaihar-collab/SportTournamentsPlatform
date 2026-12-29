using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Bson;
using SportTournaments.ChatService.Controllers;
using SportTournaments.ChatService.Contracts;
using SportTournaments.ChatService.Exceptions;
using SportTournaments.ChatService.Persistence.Documents;
using SportTournaments.ChatService.Persistence.Repositories;
using SportTournaments.ChatService.Services;
using SportTournaments.ChatService.Services.Models;

namespace SportTournaments.UnitTests.ChatService;

public sealed class ChatMessagesControllerTests
{
    private static readonly Guid _tournamentId =
        Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");

    private static readonly ResolvedChatUser _resolvedUser = new(
        Guid.Parse("22222222-3333-4444-5555-666666666666"),
        "Test User");

    private const string _issuer =
        "http://localhost:8080/realms/sports-tournament";

    private const string _subject = "test-keycloak-subject";

    [Fact]
    public async Task GetPageReturnsUnauthorizedWhenUserIsNotAuthenticated()
    {
        var fixture = CreateFixture(user: CreatePrincipal(isAuthenticated: false));

        var result = await fixture.Controller.GetPage(_tournamentId);

        Assert.IsType<UnauthorizedResult>(result.Result);
        AssertAccessWasNotChecked(fixture.Access);
        Assert.Equal(0, fixture.Reader.GetPageCallCount);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task GetPageReturnsForbidWhenIdentityClaimsAreMissing(
        bool includeIssuer,
        bool includeSubject)
    {
        var fixture = CreateFixture(
            user: CreatePrincipal(includeIssuer, includeSubject));

        var result = await fixture.Controller.GetPage(_tournamentId);

        Assert.IsType<ForbidResult>(result.Result);
        AssertAccessWasNotChecked(fixture.Access);
        Assert.Equal(0, fixture.Reader.GetPageCallCount);
    }

    [Fact]
    public async Task GetPageReturnsForbidWhenLocalUserIsNotFound()
    {
        var fixture = CreateFixture(
            chatAccessHandler: (_, _, _, _) =>
                Task.FromResult(new TournamentChatAccessCheckResult(
                    TournamentChatAccessCheckStatus.UserNotFound,
                    null)));

        var result = await fixture.Controller.GetPage(_tournamentId);

        Assert.IsType<ForbidResult>(result.Result);
        Assert.Equal(1, fixture.Access.CheckTournamentChatAccessCallCount);
        Assert.Equal(0, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(0, fixture.Access.CheckAccessCallCount);
        Assert.Equal(_tournamentId, fixture.Access.LastTournamentId);
        Assert.Equal(_issuer, fixture.Access.LastIssuer);
        Assert.Equal(_subject, fixture.Access.LastSubject);
        Assert.Equal(0, fixture.Reader.GetPageCallCount);
    }

    [Fact]
    public async Task GetPageReturnsForbidWhenTournamentDoesNotExist()
    {
        var fixture = CreateFixture(
            chatAccessHandler: (_, _, _, _) =>
                Task.FromResult(new TournamentChatAccessCheckResult(
                    TournamentChatAccessCheckStatus.TournamentNotFound,
                    _resolvedUser)));

        var result = await fixture.Controller.GetPage(_tournamentId);

        Assert.IsType<ForbidResult>(result.Result);
        Assert.Equal(1, fixture.Access.CheckTournamentChatAccessCallCount);
        Assert.Equal(0, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(0, fixture.Access.CheckAccessCallCount);
        Assert.Equal(0, fixture.Reader.GetPageCallCount);
    }

    [Fact]
    public async Task GetPageReturnsForbidWhenUserHasNoTournamentAccess()
    {
        var fixture = CreateFixture(
            chatAccessHandler: (_, _, _, _) =>
                Task.FromResult(new TournamentChatAccessCheckResult(
                    TournamentChatAccessCheckStatus.AccessDenied,
                    _resolvedUser)));

        var result = await fixture.Controller.GetPage(_tournamentId);

        Assert.IsType<ForbidResult>(result.Result);
        Assert.Equal(1, fixture.Access.CheckTournamentChatAccessCallCount);
        Assert.Equal(0, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(0, fixture.Access.CheckAccessCallCount);
        Assert.Equal(_tournamentId, fixture.Access.LastTournamentId);
        Assert.Equal(_issuer, fixture.Access.LastIssuer);
        Assert.Equal(_subject, fixture.Access.LastSubject);
        Assert.Equal(_resolvedUser.UserId, fixture.Access.LastUserId);
        Assert.Equal(0, fixture.Reader.GetPageCallCount);
    }

    [Fact]
    public async Task GetPageReturnsServiceUnavailableWhenChatAccessVerificationFails()
    {
        var fixture = CreateFixture(
            chatAccessHandler: (_, _, _, _) =>
                Task.FromException<TournamentChatAccessCheckResult>(CreateAccessException()));

        var result = await fixture.Controller.GetPage(_tournamentId);

        var objectResult = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, objectResult.StatusCode);
        Assert.Equal(1, fixture.Access.CheckTournamentChatAccessCallCount);
        Assert.Equal(0, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(0, fixture.Access.CheckAccessCallCount);
        Assert.Equal(0, fixture.Reader.GetPageCallCount);
    }

    [Fact]
    public async Task GetPageReturnsMessagesWhenUserHasAccess()
    {
        var first = CreateMessage("First message", 1);
        var second = CreateMessage("Second message", 2);
        var third = CreateMessage("Third message", 3);

        var fixture = CreateFixture();
        fixture.Reader.PageMessages = [third, second, first];

        var result = await fixture.Controller.GetPage(_tournamentId, limit: 2);

        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var page = Assert.IsType<ChatMessagesPageDto>(okResult.Value);

        Assert.Equal(1, fixture.Access.CheckTournamentChatAccessCallCount);
        Assert.Equal(0, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(0, fixture.Access.CheckAccessCallCount);
        Assert.Equal(_tournamentId, fixture.Access.LastTournamentId);
        Assert.Equal(_issuer, fixture.Access.LastIssuer);
        Assert.Equal(_subject, fixture.Access.LastSubject);
        Assert.Equal(_resolvedUser.UserId, fixture.Access.LastUserId);
        Assert.Equal(1, fixture.Reader.GetPageCallCount);
        Assert.Equal(0, fixture.Reader.GetPageAfterCallCount);
        Assert.Equal(_tournamentId, fixture.Reader.LastTournamentId);
        Assert.Equal(2, fixture.Reader.LastLimit);
        Assert.Equal(
            new[] { "Second message", "Third message" },
            page.Items.Select(message => message.Text));
        Assert.NotNull(page.NextCursor);
    }

    [Fact]
    public async Task GetPagePassesBeforeCursorToRepository()
    {
        var beforeSentAtUtc = new DateTimeOffset(2026, 12, 27, 10, 0, 0, TimeSpan.Zero);
        var beforeId = ObjectId.GenerateNewId();
        var fixture = CreateFixture();

        var result = await fixture.Controller.GetPage(
            _tournamentId,
            limit: 25,
            beforeSentAtUtc: beforeSentAtUtc,
            beforeId: beforeId.ToString());

        Assert.IsType<OkObjectResult>(result.Result);
        Assert.Equal(
            DateTime.SpecifyKind(beforeSentAtUtc.UtcDateTime, DateTimeKind.Utc),
            fixture.Reader.LastBeforeSentAtUtc);
        Assert.Equal(beforeId, fixture.Reader.LastBeforeId);
        Assert.Equal(1, fixture.Reader.GetPageCallCount);
        Assert.Equal(1, fixture.Access.CheckTournamentChatAccessCallCount);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public async Task GetPageReturnsBadRequestWhenLimitIsOutOfRange(int limit)
    {
        var fixture = CreateFixture();

        var result = await fixture.Controller.GetPage(_tournamentId, limit);

        Assert.IsType<BadRequestObjectResult>(result.Result);
        AssertAccessWasNotChecked(fixture.Access);
        Assert.Equal(0, fixture.Reader.GetPageCallCount);
    }

    [Fact]
    public async Task GetPageReturnsBadRequestWhenOnlyOneCursorParameterIsProvided()
    {
        var fixture = CreateFixture();

        var result = await fixture.Controller.GetPage(
            _tournamentId,
            beforeSentAtUtc: DateTimeOffset.UtcNow);

        Assert.IsType<BadRequestObjectResult>(result.Result);
        AssertAccessWasNotChecked(fixture.Access);
        Assert.Equal(0, fixture.Reader.GetPageCallCount);
    }

    [Fact]
    public async Task GetPageReturnsBadRequestWhenCursorIdIsInvalid()
    {
        var fixture = CreateFixture();

        var result = await fixture.Controller.GetPage(
            _tournamentId,
            beforeSentAtUtc: DateTimeOffset.UtcNow,
            beforeId: "not-an-object-id");

        Assert.IsType<BadRequestObjectResult>(result.Result);
        AssertAccessWasNotChecked(fixture.Access);
        Assert.Equal(0, fixture.Reader.GetPageCallCount);
    }

    [Fact]
    public async Task GetPageAfterReturnsUnauthorizedWhenUserIsNotAuthenticated()
    {
        var fixture = CreateFixture(user: CreatePrincipal(isAuthenticated: false));

        var result = await fixture.Controller.GetPageAfter(_tournamentId);

        Assert.IsType<UnauthorizedResult>(result.Result);
        AssertAccessWasNotChecked(fixture.Access);
        Assert.Equal(0, fixture.Reader.GetPageAfterCallCount);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task GetPageAfterReturnsForbidWhenIdentityClaimsAreMissing(
        bool includeIssuer,
        bool includeSubject)
    {
        var fixture = CreateFixture(
            user: CreatePrincipal(includeIssuer, includeSubject));

        var result = await fixture.Controller.GetPageAfter(_tournamentId);

        Assert.IsType<ForbidResult>(result.Result);
        AssertAccessWasNotChecked(fixture.Access);
        Assert.Equal(0, fixture.Reader.GetPageAfterCallCount);
    }

    [Fact]
    public async Task GetPageAfterReturnsForbidWhenLocalUserIsNotFound()
    {
        var fixture = CreateFixture(
            chatAccessHandler: (_, _, _, _) =>
                Task.FromResult(new TournamentChatAccessCheckResult(
                    TournamentChatAccessCheckStatus.UserNotFound,
                    null)));

        var result = await fixture.Controller.GetPageAfter(_tournamentId);

        Assert.IsType<ForbidResult>(result.Result);
        Assert.Equal(1, fixture.Access.CheckTournamentChatAccessCallCount);
        Assert.Equal(0, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(0, fixture.Access.CheckAccessCallCount);
        Assert.Equal(0, fixture.Reader.GetPageAfterCallCount);
    }

    [Fact]
    public async Task GetPageAfterReturnsForbidWhenUserHasNoTournamentAccess()
    {
        var fixture = CreateFixture(
            chatAccessHandler: (_, _, _, _) =>
                Task.FromResult(new TournamentChatAccessCheckResult(
                    TournamentChatAccessCheckStatus.AccessDenied,
                    _resolvedUser)));

        var result = await fixture.Controller.GetPageAfter(_tournamentId);

        Assert.IsType<ForbidResult>(result.Result);
        Assert.Equal(1, fixture.Access.CheckTournamentChatAccessCallCount);
        Assert.Equal(0, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(0, fixture.Access.CheckAccessCallCount);
        Assert.Equal(0, fixture.Reader.GetPageAfterCallCount);
    }

    [Fact]
    public async Task GetPageAfterReturnsServiceUnavailableWhenChatAccessVerificationFails()
    {
        var fixture = CreateFixture(
            chatAccessHandler: (_, _, _, _) =>
                Task.FromException<TournamentChatAccessCheckResult>(CreateAccessException()));

        var result = await fixture.Controller.GetPageAfter(_tournamentId);

        var objectResult = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, objectResult.StatusCode);
        Assert.Equal(1, fixture.Access.CheckTournamentChatAccessCallCount);
        Assert.Equal(0, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(0, fixture.Access.CheckAccessCallCount);
        Assert.Equal(0, fixture.Reader.GetPageAfterCallCount);
    }

    [Fact]
    public async Task GetPageAfterReturnsMessagesWhenUserHasAccess()
    {
        var first = CreateMessage("First message", 1);
        var second = CreateMessage("Second message", 2);
        var third = CreateMessage("Third message", 3);

        var fixture = CreateFixture();
        fixture.Reader.PageAfterMessages = [first, second, third];

        var result = await fixture.Controller.GetPageAfter(_tournamentId, limit: 2);

        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var page = Assert.IsType<ChatMessagesPageDto>(okResult.Value);

        Assert.Equal(1, fixture.Access.CheckTournamentChatAccessCallCount);
        Assert.Equal(0, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(0, fixture.Access.CheckAccessCallCount);
        Assert.Equal(_tournamentId, fixture.Access.LastTournamentId);
        Assert.Equal(_issuer, fixture.Access.LastIssuer);
        Assert.Equal(_subject, fixture.Access.LastSubject);
        Assert.Equal(_resolvedUser.UserId, fixture.Access.LastUserId);
        Assert.Equal(1, fixture.Reader.GetPageAfterCallCount);
        Assert.Equal(0, fixture.Reader.GetPageCallCount);
        Assert.Equal(_tournamentId, fixture.Reader.LastTournamentId);
        Assert.Equal(2, fixture.Reader.LastLimit);
        Assert.Equal(
            new[] { "First message", "Second message" },
            page.Items.Select(message => message.Text));
        Assert.NotNull(page.NextCursor);
    }

    [Fact]
    public async Task GetPageAfterPassesAfterCursorToRepository()
    {
        var afterSentAtUtc = new DateTimeOffset(2026, 12, 27, 10, 0, 0, TimeSpan.Zero);
        var afterId = ObjectId.GenerateNewId();
        var fixture = CreateFixture();

        var result = await fixture.Controller.GetPageAfter(
            _tournamentId,
            limit: 25,
            afterSentAtUtc: afterSentAtUtc,
            afterId: afterId.ToString());

        Assert.IsType<OkObjectResult>(result.Result);
        Assert.Equal(
            DateTime.SpecifyKind(afterSentAtUtc.UtcDateTime, DateTimeKind.Utc),
            fixture.Reader.LastAfterSentAtUtc);
        Assert.Equal(afterId, fixture.Reader.LastAfterId);
        Assert.Equal(1, fixture.Reader.GetPageAfterCallCount);
        Assert.Equal(1, fixture.Access.CheckTournamentChatAccessCallCount);
    }

    [Fact]
    public async Task GetPageAfterReturnsBadRequestWhenCursorIdIsInvalid()
    {
        var fixture = CreateFixture();

        var result = await fixture.Controller.GetPageAfter(
            _tournamentId,
            afterSentAtUtc: DateTimeOffset.UtcNow,
            afterId: "invalid");

        Assert.IsType<BadRequestObjectResult>(result.Result);
        AssertAccessWasNotChecked(fixture.Access);
        Assert.Equal(0, fixture.Reader.GetPageAfterCallCount);
    }

    [Fact]
    public async Task GetPagePropagatesCancellationFromAccessVerification()
    {
        using var cancellationTokenSource = new CancellationTokenSource();
        await cancellationTokenSource.CancelAsync();

        var cancellationToken = cancellationTokenSource.Token;
        var fixture = CreateFixture(
            chatAccessHandler: (_, _, _, token) =>
            {
                Assert.Equal(cancellationToken, token);

                return Task.FromException<TournamentChatAccessCheckResult>(
                    new OperationCanceledException(token));
            });

        var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => fixture.Controller.GetPage(
                _tournamentId,
                cancellationToken: cancellationToken));

        Assert.Equal(cancellationToken, exception.CancellationToken);
        Assert.Equal(1, fixture.Access.CheckTournamentChatAccessCallCount);
        Assert.Equal(cancellationToken, fixture.Access.LastCancellationToken);
        Assert.Equal(0, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(0, fixture.Access.CheckAccessCallCount);
        Assert.Equal(0, fixture.Reader.GetPageCallCount);
    }

    private static ChatMessagesControllerTestFixture CreateFixture(
        Func<Guid, Guid, CancellationToken, Task<bool>>? accessHandler = null,
        Func<string, string, CancellationToken, Task<ResolvedChatUser?>>? identityHandler = null,
        ClaimsPrincipal? user = null,
        Func<Guid, string, string, CancellationToken, Task<TournamentChatAccessCheckResult>>? chatAccessHandler = null)
    {
        var reader = new StubChatMessageReader();
        var access = new StubTournamentChatAccessService(
            accessHandler ?? ((_, _, _) => Task.FromResult(true)),
            identityHandler ?? ((_, _, _) => Task.FromResult<ResolvedChatUser?>(_resolvedUser)),
            chatAccessHandler);

        var controller = new ChatMessagesController(
            reader,
            access,
            NullLogger<ChatMessagesController>.Instance)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = user ?? CreatePrincipal()
                }
            }
        };

        return new ChatMessagesControllerTestFixture(controller, reader, access);
    }

    private static ClaimsPrincipal CreatePrincipal(
        bool includeIssuer = true,
        bool includeSubject = true,
        bool isAuthenticated = true)
    {
        var claims = new List<Claim>();

        if (includeIssuer)
        {
            claims.Add(new Claim("iss", _issuer));
        }

        if (includeSubject)
        {
            claims.Add(new Claim("sub", _subject));
        }

        var identity = new ClaimsIdentity(
            claims,
            isAuthenticated ? "Bearer" : null);

        return new ClaimsPrincipal(identity);
    }

    private static TournamentChatAccessException CreateAccessException()
    {
        return new TournamentChatAccessException(
            "Main API unavailable.",
            new InvalidOperationException("Connection failed."));
    }

    private static ChatMessageDocument CreateMessage(string text, int minute)
    {
        return new ChatMessageDocument
        {
            Id = ObjectId.GenerateNewId(),
            TournamentId = _tournamentId,
            SenderUserId = _resolvedUser.UserId,
            SenderDisplayName = _resolvedUser.DisplayName,
            Text = text,
            SentAtUtc = new DateTime(2026, 12, 27, 10, minute, 0, DateTimeKind.Utc)
        };
    }

    private static void AssertAccessWasNotChecked(StubTournamentChatAccessService access)
    {
        Assert.Equal(0, access.CheckTournamentChatAccessCallCount);
        Assert.Equal(0, access.ResolveUserIdentityCallCount);
        Assert.Equal(0, access.CheckAccessCallCount);
        Assert.Equal(0, access.TournamentExistsCallCount);
    }

    private sealed record ChatMessagesControllerTestFixture(
        ChatMessagesController Controller,
        StubChatMessageReader Reader,
        StubTournamentChatAccessService Access);

    private sealed class StubChatMessageReader : IChatMessageReader
    {
        public IReadOnlyList<ChatMessageDocument> PageMessages { get; set; } = [];

        public IReadOnlyList<ChatMessageDocument> PageAfterMessages { get; set; } = [];

        public int GetPageCallCount { get; private set; }

        public int GetPageAfterCallCount { get; private set; }

        public Guid LastTournamentId { get; private set; }

        public int LastLimit { get; private set; }

        public DateTime? LastBeforeSentAtUtc { get; private set; }

        public ObjectId? LastBeforeId { get; private set; }

        public DateTime? LastAfterSentAtUtc { get; private set; }

        public ObjectId? LastAfterId { get; private set; }

        public Task<IReadOnlyList<ChatMessageDocument>> GetPageAsync(
            Guid tournamentId,
            int limit,
            DateTime? beforeSentAtUtc = null,
            ObjectId? beforeId = null,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            GetPageCallCount++;
            LastTournamentId = tournamentId;
            LastLimit = limit;
            LastBeforeSentAtUtc = beforeSentAtUtc;
            LastBeforeId = beforeId;

            return Task.FromResult(PageMessages);
        }

        public Task<IReadOnlyList<ChatMessageDocument>> GetPageAfterAsync(
            Guid tournamentId,
            int limit,
            DateTime? afterSentAtUtc = null,
            ObjectId? afterId = null,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            GetPageAfterCallCount++;
            LastTournamentId = tournamentId;
            LastLimit = limit;
            LastAfterSentAtUtc = afterSentAtUtc;
            LastAfterId = afterId;

            return Task.FromResult(PageAfterMessages);
        }
    }

    private sealed class StubTournamentChatAccessService(
        Func<Guid, Guid, CancellationToken, Task<bool>> accessHandler,
        Func<string, string, CancellationToken, Task<ResolvedChatUser?>> identityHandler,
        Func<Guid, string, string, CancellationToken, Task<TournamentChatAccessCheckResult>>? chatAccessHandler = null)
        : ITournamentChatAccessService
    {
        public int TournamentExistsCallCount { get; private set; }

        public int ResolveUserIdentityCallCount { get; private set; }

        public int CheckAccessCallCount { get; private set; }

        public int CheckTournamentChatAccessCallCount { get; private set; }

        public Guid LastTournamentId { get; private set; }

        public Guid LastUserId { get; private set; }

        public string? LastIssuer { get; private set; }

        public string? LastSubject { get; private set; }

        public CancellationToken LastCancellationToken { get; private set; }

        public Task<bool> TournamentExistsAsync(
            Guid tournamentId,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            TournamentExistsCallCount++;

            return Task.FromResult(true);
        }

        public Task<ResolvedChatUser?> ResolveUserIdentityAsync(
            string issuer,
            string subject,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            ResolveUserIdentityCallCount++;
            LastIssuer = issuer;
            LastSubject = subject;
            LastCancellationToken = cancellationToken;

            return identityHandler(issuer, subject, cancellationToken);
        }

        public Task<bool> CheckTournamentUserAccessAsync(
            Guid tournamentId,
            Guid userId,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            CheckAccessCallCount++;
            LastTournamentId = tournamentId;
            LastUserId = userId;
            LastCancellationToken = cancellationToken;

            return accessHandler(tournamentId, userId, cancellationToken);
        }

        public async Task<TournamentChatAccessCheckResult> CheckTournamentChatAccessAsync(
            Guid tournamentId,
            string issuer,
            string subject,
            CancellationToken cancellationToken)
        {
            CheckTournamentChatAccessCallCount++;
            LastTournamentId = tournamentId;
            LastIssuer = issuer;
            LastSubject = subject;
            LastCancellationToken = cancellationToken;

            if (chatAccessHandler is not null)
            {
                var result = await chatAccessHandler(
                    tournamentId,
                    issuer,
                    subject,
                    cancellationToken);

                LastUserId = result.User?.UserId ?? Guid.Empty;

                return result;
            }

            // Emulate the combined Main API operation without incrementing
            // counters for the legacy interface methods.
            cancellationToken.ThrowIfCancellationRequested();

            var user = await identityHandler(
                issuer,
                subject,
                cancellationToken);

            if (user is null)
            {
                LastUserId = Guid.Empty;

                return new TournamentChatAccessCheckResult(
                    TournamentChatAccessCheckStatus.UserNotFound,
                    null);
            }

            LastUserId = user.UserId;

            var allowed = await accessHandler(
                tournamentId,
                user.UserId,
                cancellationToken);

            return new TournamentChatAccessCheckResult(
                allowed
                    ? TournamentChatAccessCheckStatus.AccessGranted
                    : TournamentChatAccessCheckStatus.AccessDenied,
                user);
        }
    }
}
