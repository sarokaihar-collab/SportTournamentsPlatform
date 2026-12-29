using System.Security.Claims;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;
using MongoDB.Bson;
using SportTournaments.ChatService.Contracts;
using SportTournaments.ChatService.Exceptions;
using SportTournaments.ChatService.Hubs;
using SportTournaments.ChatService.Persistence.Documents;
using SportTournaments.ChatService.Persistence.Repositories;
using SportTournaments.ChatService.Services;
using SportTournaments.ChatService.Services.Models;

namespace SportTournaments.UnitTests.ChatService;

public sealed class ChatHubTests
{
    private static readonly Guid _tournamentId =
        Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");

    private const string _issuer =
        "http://localhost:8080/realms/sports-tournament";

    private const string _subject = "test-keycloak-subject";

    private static readonly ResolvedChatUser _resolvedUser = new(
        Guid.Parse("22222222-3333-4444-5555-666666666666"),
        "Test User");

    // JoinTournament

    [Fact]
    public async Task JoinTournamentThrowsHubExceptionWhenIdIsEmpty()
    {
        var fixture = CreateFixture();

        var exception = await Assert.ThrowsAsync<HubException>(
            () => fixture.Hub.JoinTournament(Guid.Empty));

        Assert.Equal("Tournament ID cannot be empty.", exception.Message);
        Assert.Equal(0, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(0, fixture.Access.CheckAccessCallCount);
        Assert.Equal(0, fixture.Groups.AddCallCount);
    }

    [Fact]
    public async Task JoinTournamentThrowsHubExceptionWhenUserIsNotAuthenticated()
    {
        var fixture = CreateFixture(
            user: new ClaimsPrincipal(new ClaimsIdentity()));

        var exception = await Assert.ThrowsAsync<HubException>(
            () => fixture.Hub.JoinTournament(_tournamentId));

        Assert.Equal("Authentication is required.", exception.Message);
        Assert.Equal(0, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(0, fixture.Access.CheckAccessCallCount);
        Assert.Equal(0, fixture.Groups.AddCallCount);
    }

    [Theory]
    [InlineData("iss")]
    [InlineData("sub")]
    public async Task JoinTournamentThrowsHubExceptionWhenIdentityClaimIsMissing(string missingClaim)
    {
        var claims = missingClaim switch
        {
            "iss" => new[] { new Claim("sub", _subject) },
            "sub" => new[] { new Claim("iss", _issuer) },
            _ => throw new ArgumentOutOfRangeException(nameof(missingClaim))
        };

        var fixture = CreateFixture(user: CreatePrincipal(claims));

        var exception = await Assert.ThrowsAsync<HubException>(
            () => fixture.Hub.JoinTournament(_tournamentId));

        Assert.Equal(
            "Authenticated user identity is incomplete.",
            exception.Message);

        Assert.Equal(0, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(0, fixture.Access.CheckAccessCallCount);
        Assert.Equal(0, fixture.Groups.AddCallCount);
    }

    [Fact]
    public async Task JoinTournamentThrowsHubExceptionWhenLocalUserIsNotFound()
    {
        var fixture = CreateFixture(
            identityHandler: (_, _, _) =>
                Task.FromResult<ResolvedChatUser?>(null));

        var exception = await Assert.ThrowsAsync<HubException>(
            () => fixture.Hub.JoinTournament(_tournamentId));

        Assert.Equal(
            "Your account is not registered in the platform.",
            exception.Message);

        Assert.Equal(1, fixture.Access.CheckTournamentChatAccessCallCount);
        Assert.Equal(0, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(0, fixture.Access.CheckAccessCallCount);
        Assert.Equal(0, fixture.Groups.AddCallCount);
    }

    [Fact]
    public async Task JoinTournamentThrowsHubExceptionWhenIdentityResolutionFails()
    {
        var accessException = new TournamentChatAccessException(
            "Main API unavailable.",
            new InvalidOperationException("Connection failed."));

        var fixture = CreateFixture(
            identityHandler: (_, _, _) =>
                Task.FromException<ResolvedChatUser?>(accessException));

        var exception = await Assert.ThrowsAsync<HubException>(
            () => fixture.Hub.JoinTournament(_tournamentId));

        Assert.Equal(
            "Tournament access verification is temporarily unavailable. Please try again.",
            exception.Message);

        Assert.Equal(1, fixture.Access.CheckTournamentChatAccessCallCount);
        Assert.Equal(0, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(0, fixture.Access.CheckAccessCallCount);
        Assert.Equal(0, fixture.Groups.AddCallCount);
    }

    [Fact]
    public async Task JoinTournamentThrowsHubExceptionWhenUserHasNoAccess()
    {
        var fixture = CreateFixture(
            userAccessHandler: (_, _, _) => Task.FromResult(false));

        var exception = await Assert.ThrowsAsync<HubException>(
            () => fixture.Hub.JoinTournament(_tournamentId));

        Assert.Equal(
            "You do not have access to this tournament chat.",
            exception.Message);

        Assert.Equal(1, fixture.Access.CheckTournamentChatAccessCallCount);
        Assert.Equal(0, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(0, fixture.Access.CheckAccessCallCount);
        Assert.Equal(0, fixture.Access.TournamentExistsCallCount);
        Assert.Equal(0, fixture.Groups.AddCallCount);
        Assert.Empty(fixture.ConnectionTracker.GetAll());
    }

    [Fact]
    public async Task JoinTournamentThrowsHubExceptionWhenMainApiIsUnavailable()
    {
        var accessException = new TournamentChatAccessException(
            "Main API unavailable.",
            new InvalidOperationException("Connection failed."));

        var fixture = CreateFixture(
            userAccessHandler: (_, _, _) =>
                Task.FromException<bool>(accessException));

        var exception = await Assert.ThrowsAsync<HubException>(
            () => fixture.Hub.JoinTournament(_tournamentId));

        Assert.Equal(
            "Tournament access verification is temporarily unavailable. Please try again.",
            exception.Message);

        Assert.Equal(1, fixture.Access.CheckTournamentChatAccessCallCount);
        Assert.Equal(0, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(0, fixture.Access.CheckAccessCallCount);
        Assert.Equal(0, fixture.Groups.AddCallCount);
    }

    [Fact]
    public async Task JoinTournamentAddsConnectionToTournamentGroupWhenUserHasAccess()
    {
        var fixture = CreateFixture();

        await fixture.Hub.JoinTournament(_tournamentId);

        Assert.Equal(1, fixture.Access.CheckTournamentChatAccessCallCount);
        Assert.Equal(0, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(0, fixture.Access.CheckAccessCallCount);
        Assert.Equal(0, fixture.Access.TournamentExistsCallCount);

        Assert.Equal(_issuer, fixture.Access.LastIssuer);
        Assert.Equal(_subject, fixture.Access.LastSubject);
        Assert.Equal(_tournamentId, fixture.Access.LastTournamentId);
        Assert.Equal(_resolvedUser.UserId, fixture.Access.LastUserId);

        Assert.Equal(1, fixture.Groups.AddCallCount);
        Assert.Equal("connection-1", fixture.Groups.LastConnectionId);
        Assert.Equal($"tournament:{_tournamentId:N}", fixture.Groups.LastGroupName);

        var subscription = Assert.Single(fixture.ConnectionTracker.GetAll());
        Assert.Equal("connection-1", subscription.ConnectionId);
        Assert.Equal(_tournamentId, subscription.TournamentId);
        Assert.Equal(_resolvedUser.UserId, subscription.UserId);

        Assert.Equal(0, fixture.Groups.RemoveCallCount);
    }

    // LeaveTournament

    [Fact]
    public async Task LeaveTournamentThrowsHubExceptionWhenIdIsEmpty()
    {
        var fixture = CreateFixture();

        var exception = await Assert.ThrowsAsync<HubException>(
            () => fixture.Hub.LeaveTournament(Guid.Empty));

        Assert.Equal("Tournament ID cannot be empty.", exception.Message);
        Assert.Equal(0, fixture.Groups.RemoveCallCount);
    }

    [Fact]
    public async Task LeaveTournamentRemovesConnectionFromTournamentGroup()
    {
        var fixture = CreateFixture();
        fixture.ConnectionTracker.Add(
            "connection-1",
            _tournamentId,
            _resolvedUser.UserId);

        await fixture.Hub.LeaveTournament(_tournamentId);

        Assert.Empty(fixture.ConnectionTracker.GetAll());
        Assert.Equal(1, fixture.Groups.RemoveCallCount);
        Assert.Equal("connection-1", fixture.Groups.LastConnectionId);
        Assert.Equal(
            $"tournament:{_tournamentId:N}",
            fixture.Groups.LastGroupName);

        // Leaving does not require resolving the user or checking chat access.
        Assert.Equal(0, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(0, fixture.Access.CheckAccessCallCount);
    }

    [Fact]
    public async Task OnDisconnectedAsyncRemovesAllSubscriptionsForConnection()
    {
        var fixture = CreateFixture();
        var secondTournamentId = Guid.NewGuid();

        fixture.ConnectionTracker.Add(
            "connection-1",
            _tournamentId,
            _resolvedUser.UserId);

        fixture.ConnectionTracker.Add(
            "connection-1",
            secondTournamentId,
            _resolvedUser.UserId);

        fixture.ConnectionTracker.Add(
            "connection-2",
            Guid.NewGuid(),
            Guid.NewGuid());

        await fixture.Hub.OnDisconnectedAsync(exception: null);

        var remainingSubscription = Assert.Single(fixture.ConnectionTracker.GetAll());

        Assert.Equal("connection-2", remainingSubscription.ConnectionId);
        Assert.Equal(0, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(0, fixture.Access.CheckAccessCallCount);
    }

    // SendMessage: validation

    [Fact]
    public async Task SendMessageThrowsHubExceptionWhenTournamentIdIsEmpty()
    {
        var fixture = CreateFixture();

        var exception = await Assert.ThrowsAsync<HubException>(
            () => fixture.Hub.SendMessage(Guid.Empty, Guid.NewGuid(), "Hello"));

        Assert.Equal("Tournament ID cannot be empty.", exception.Message);
        Assert.Equal(0, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(0, fixture.Access.CheckAccessCallCount);
        Assert.Equal(0, fixture.Writer.AddCallCount);
        Assert.Equal(0, fixture.Client.ReceivedMessageCallCount);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\r\n")]
    public async Task SendMessageThrowsHubExceptionWhenTextIsEmpty(string? text)
    {
        var fixture = CreateFixture();

        var exception = await Assert.ThrowsAsync<HubException>(
            () => fixture.Hub.SendMessage(_tournamentId, Guid.NewGuid(), text!));

        Assert.Equal("Message cannot be empty.", exception.Message);
        Assert.Equal(0, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(0, fixture.Access.CheckAccessCallCount);
        Assert.Equal(0, fixture.Writer.AddCallCount);
        Assert.Equal(0, fixture.Client.ReceivedMessageCallCount);
    }

    [Fact]
    public async Task SendMessageThrowsHubExceptionWhenTextExceedsMaximumLength()
    {
        var fixture = CreateFixture();
        var text = new string('a', 2001);

        var exception = await Assert.ThrowsAsync<HubException>(
            () => fixture.Hub.SendMessage(_tournamentId, Guid.NewGuid(), text));

        Assert.Equal(
            "Message cannot exceed 2000 characters.",
            exception.Message);

        Assert.Equal(0, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(0, fixture.Access.CheckAccessCallCount);
        Assert.Equal(0, fixture.Writer.AddCallCount);
        Assert.Equal(0, fixture.Client.ReceivedMessageCallCount);
    }

    // SendMessage: tournament access

    [Fact]
    public async Task SendMessageDoesNotPersistWhenUserHasNoAccess()
    {
        var fixture = CreateFixture(
            userAccessHandler: (_, _, _) => Task.FromResult(false));

        var exception = await Assert.ThrowsAsync<HubException>(
            () => fixture.Hub.SendMessage(_tournamentId, Guid.NewGuid(), "Hello"));

        Assert.Equal(
            "You do not have access to this tournament chat.",
            exception.Message);

        Assert.Equal(1, fixture.Access.CheckTournamentChatAccessCallCount);
        Assert.Equal(0, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(0, fixture.Access.CheckAccessCallCount);
        Assert.Equal(0, fixture.Writer.AddCallCount);
        Assert.Empty(fixture.Writer.Messages);
        Assert.Equal(0, fixture.Client.ReceivedMessageCallCount);
    }

    [Fact]
    public async Task SendMessageDoesNotPersistWhenMainApiIsUnavailable()
    {
        var accessException = new TournamentChatAccessException(
            "Main API unavailable.",
            new InvalidOperationException("Connection failed."));

        var fixture = CreateFixture(
            userAccessHandler: (_, _, _) =>
                Task.FromException<bool>(accessException));

        var exception = await Assert.ThrowsAsync<HubException>(
            () => fixture.Hub.SendMessage(_tournamentId, Guid.NewGuid(), "Hello"));

        Assert.Equal(
            "Tournament access verification is temporarily unavailable. Please try again.",
            exception.Message);

        Assert.Equal(1, fixture.Access.CheckTournamentChatAccessCallCount);
        Assert.Equal(0, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(0, fixture.Access.CheckAccessCallCount);
        Assert.Equal(0, fixture.Writer.AddCallCount);
        Assert.Empty(fixture.Writer.Messages);
        Assert.Equal(0, fixture.Client.ReceivedMessageCallCount);
    }

    // SendMessage: successful operation

    [Fact]
    public async Task SendMessagePersistsAndBroadcastsMessageWhenUserHasAccess()
    {
        var fixture = CreateFixture();

        await fixture.Hub.SendMessage(_tournamentId, Guid.NewGuid(), "  Hello tournament chat!  ");

        var savedMessage = Assert.Single(fixture.Writer.Messages);

        Assert.Equal(1, fixture.Access.CheckTournamentChatAccessCallCount);
        Assert.Equal(0, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(0, fixture.Access.CheckAccessCallCount);
        Assert.Equal(0, fixture.Access.TournamentExistsCallCount);

        Assert.Equal(_tournamentId, fixture.Access.LastTournamentId);
        Assert.Equal(_resolvedUser.UserId, fixture.Access.LastUserId);
        Assert.Equal(_issuer, fixture.Access.LastIssuer);
        Assert.Equal(_subject, fixture.Access.LastSubject);

        Assert.Equal(1, fixture.Writer.SaveIdempotentlyCallCount);
        Assert.NotEqual(ObjectId.Empty, savedMessage.Id);
        Assert.Equal(_tournamentId, savedMessage.TournamentId);
        Assert.Equal(_resolvedUser.UserId, savedMessage.SenderUserId);
        Assert.Equal(_resolvedUser.DisplayName, savedMessage.SenderDisplayName);
        Assert.Equal("Hello tournament chat!", savedMessage.Text);
        Assert.Equal(DateTimeKind.Utc, savedMessage.SentAtUtc.Kind);

        Assert.Equal(1, fixture.Client.ReceivedMessageCallCount);
        var receivedMessage = Assert.IsType<ChatMessageDto>(fixture.Client.LastMessage);
        Assert.Equal(_resolvedUser.UserId, receivedMessage.SenderUserId);
        Assert.Equal(_resolvedUser.DisplayName, receivedMessage.SenderDisplayName);

        Assert.Equal(
            $"tournament:{_tournamentId:N}",
            fixture.Clients.LastGroupName);
    }

    [Fact]
    public async Task SendMessageAcceptsTextAtMaximumLength()
    {
        var fixture = CreateFixture();
        var text = new string('a', 2000);

        await fixture.Hub.SendMessage(_tournamentId, Guid.NewGuid(), text);

        var savedMessage = Assert.Single(fixture.Writer.Messages);

        Assert.Equal(text, savedMessage.Text);
        Assert.Equal(1, fixture.Access.CheckTournamentChatAccessCallCount);
        Assert.Equal(0, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(0, fixture.Access.CheckAccessCallCount);
        Assert.Equal(1, fixture.Client.ReceivedMessageCallCount);
    }

    [Fact]
    public async Task SendMessageDoesNotBroadcastWhenPersistenceFails()
    {
        var fixture = CreateFixture();
        var expectedException = new InvalidOperationException(
            "MongoDB insert failed.");

        fixture.Writer.ExceptionToThrow = expectedException;

        var actualException = await Assert.ThrowsAsync<InvalidOperationException>(
            () => fixture.Hub.SendMessage(_tournamentId, Guid.NewGuid(), "Hello"));

        Assert.Same(expectedException, actualException);
        Assert.Equal(0, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(0, fixture.Access.CheckAccessCallCount);
        Assert.Equal(1, fixture.Writer.SaveIdempotentlyCallCount);
        Assert.Empty(fixture.Writer.Messages);
        Assert.Equal(0, fixture.Client.ReceivedMessageCallCount);
    }

    [Fact]
    public async Task SendMessageReusesResolvedUserFromCurrentConnection()
    {
        var fixture = CreateFixture();

        await fixture.Hub.JoinTournament(_tournamentId);
        await fixture.Hub.SendMessage(_tournamentId, Guid.NewGuid(), "Hello");

        Assert.Equal(1, fixture.Access.CheckTournamentChatAccessCallCount);
        Assert.Equal(0, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(1, fixture.Access.CheckAccessCallCount);

        var savedMessage = Assert.Single(fixture.Writer.Messages);

        Assert.Equal(_resolvedUser.UserId, savedMessage.SenderUserId);
        Assert.Equal(_resolvedUser.DisplayName, savedMessage.SenderDisplayName);
        Assert.Equal(1, fixture.Client.ReceivedMessageCallCount);
    }

    // Test fixture

    private static ChatHubTestFixture CreateFixture(
        Func<Guid, Guid, CancellationToken, Task<bool>>? userAccessHandler = null,
        CancellationToken connectionAborted = default,
        Func<string, string, CancellationToken, Task<ResolvedChatUser?>>? identityHandler = null,
        ClaimsPrincipal? user = null)
    {
        var writer = new StubChatMessageWriter();

        var access = new StubTournamentChatAccessService(
            userAccessHandler ?? ((_, _, _) => Task.FromResult(true)),
            identityHandler ?? ((_, _, _) => Task.FromResult<ResolvedChatUser?>(_resolvedUser)));

        var groups = new StubGroupManager();
        var client = new StubChatClient();
        var clients = new StubHubCallerClients(client);

        var connectionTracker = new TournamentChatConnectionTracker();

        var hub = new ChatHub(writer, access, connectionTracker)
        {
            Context = new StubHubCallerContext(
                connectionAborted,
                user ?? CreateAuthenticatedPrincipal()),
            Groups = groups,
            Clients = clients
        };

        return new ChatHubTestFixture(
            hub,
            writer,
            access,
            groups,
            client,
            clients,
            connectionTracker);
    }

    private static ClaimsPrincipal CreateAuthenticatedPrincipal()
    {
        return CreatePrincipal(
            new Claim("iss", _issuer),
            new Claim("sub", _subject));
    }

    private static ClaimsPrincipal CreatePrincipal(params Claim[] claims)
    {
        var identity = new ClaimsIdentity(
            claims,
            authenticationType: "Bearer");

        return new ClaimsPrincipal(identity);
    }

    private sealed record ChatHubTestFixture(
        ChatHub Hub,
        StubChatMessageWriter Writer,
        StubTournamentChatAccessService Access,
        StubGroupManager Groups,
        StubChatClient Client,
        StubHubCallerClients Clients,
        TournamentChatConnectionTracker ConnectionTracker);

    private sealed class StubChatMessageWriter : IChatMessageWriter
    {
        public List<ChatMessageDocument> Messages { get; } = [];

        public int AddCallCount { get; private set; }

        public int SaveIdempotentlyCallCount { get; private set; }

        public Exception? ExceptionToThrow { get; set; }

        public Task AddAsync(
            ChatMessageDocument message,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            AddCallCount++;

            if (ExceptionToThrow is not null)
            {
                return Task.FromException(ExceptionToThrow);
            }

            if (message.Id == ObjectId.Empty)
            {
                message.Id = ObjectId.GenerateNewId();
            }

            Messages.Add(message);

            return Task.CompletedTask;
        }

        public Task<ChatMessageDocument> SaveIdempotentlyAsync(
            ChatMessageDocument message,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            SaveIdempotentlyCallCount++;

            if (ExceptionToThrow is not null)
            {
                return Task.FromException<ChatMessageDocument>(ExceptionToThrow);
            }

            var existingMessage = Messages.FirstOrDefault(existing =>
                existing.TournamentId == message.TournamentId &&
                existing.SenderUserId == message.SenderUserId &&
                existing.ClientMessageId == message.ClientMessageId);

            if (existingMessage is not null)
            {
                if (!string.Equals(
                        existingMessage.Text,
                        message.Text,
                        StringComparison.Ordinal))
                {
                    return Task.FromException<ChatMessageDocument>(
                        new ChatMessageIdempotencyConflictException(message.ClientMessageId));
                }

                return Task.FromResult(existingMessage);
            }

            if (message.Id == ObjectId.Empty)
            {
                message.Id = ObjectId.GenerateNewId();
            }

            Messages.Add(message);

            return Task.FromResult(message);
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
            cancellationToken.ThrowIfCancellationRequested();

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

            // Default behavior: emulate the combined Main API operation.
            var user = await identityHandler(
                issuer,
                subject,
                cancellationToken);

            if (user is null)
            {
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

    private sealed class StubGroupManager : IGroupManager
    {
        public int AddCallCount { get; private set; }

        public int RemoveCallCount { get; private set; }

        public string? LastConnectionId { get; private set; }

        public string? LastGroupName { get; private set; }

        public Task AddToGroupAsync(
            string connectionId,
            string groupName,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            AddCallCount++;
            LastConnectionId = connectionId;
            LastGroupName = groupName;

            return Task.CompletedTask;
        }

        public Task RemoveFromGroupAsync(
            string connectionId,
            string groupName,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            RemoveCallCount++;
            LastConnectionId = connectionId;
            LastGroupName = groupName;

            return Task.CompletedTask;
        }
    }

    private sealed class StubChatClient : IChatClient
    {
        public int ReceivedMessageCallCount { get; private set; }

        public ChatMessageDto? LastMessage { get; private set; }

        public Task ReceiveMessage(ChatMessageDto message)
        {
            ReceivedMessageCallCount++;
            LastMessage = message;

            return Task.CompletedTask;
        }
    }

    private sealed class StubHubCallerClients(IChatClient client)
        : IHubCallerClients<IChatClient>
    {
        public string? LastGroupName { get; private set; }

        public IChatClient All => client;

        public IChatClient Caller => client;

        public IChatClient Others => client;

        public IChatClient AllExcept(IReadOnlyList<string> excludedConnectionIds)
            => client;

        public IChatClient Client(string connectionId)
            => client;

        public IChatClient Clients(IReadOnlyList<string> connectionIds)
            => client;

        public IChatClient Group(string groupName)
        {
            LastGroupName = groupName;
            return client;
        }

        public IChatClient GroupExcept(
            string groupName,
            IReadOnlyList<string> excludedConnectionIds)
            => client;

        public IChatClient Groups(IReadOnlyList<string> groupNames)
            => client;

        public IChatClient OthersInGroup(string groupName)
            => client;

        public IChatClient User(string userId)
            => client;

        public IChatClient Users(IReadOnlyList<string> userIds)
            => client;
    }

    private sealed class StubHubCallerContext(
        CancellationToken connectionAborted,
        ClaimsPrincipal? user) : HubCallerContext
    {
        public override string ConnectionId => "connection-1";

        public override string? UserIdentifier => null;

        public override ClaimsPrincipal? User => user;

        public override IDictionary<object, object?> Items { get; }
            = new Dictionary<object, object?>();

        public override IFeatureCollection Features { get; }
            = new FeatureCollection();

        public override CancellationToken ConnectionAborted
            => connectionAborted;

        public override void Abort()
        {
        }
    }
}

