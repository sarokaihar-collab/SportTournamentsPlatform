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

namespace SportTournaments.UnitTests.ChatService;

public sealed class ChatHubTests
{
    private static readonly Guid _tournamentId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");

    private const string _issuer = "http://localhost:8080/realms/sports-tournament";

    private const string _subject = "test-keycloak-subject";

    private static readonly ResolvedChatUser _resolvedUser = new(Guid.Parse("22222222-3333-4444-5555-666666666666"), "Test User");

    // JoinTournament

    [Fact]
    public async Task JoinTournamentThrowsHubExceptionWhenIdIsEmpty()
    {
        var fixture = CreateFixture();

        var exception = await Assert.ThrowsAsync<HubException>(() => fixture.Hub.JoinTournament(Guid.Empty));

        Assert.Equal("Tournament ID cannot be empty.", exception.Message);
        Assert.Equal(0, fixture.Access.CallCount);
        Assert.Equal(0, fixture.Groups.AddCallCount);
    }

    [Fact]
    public async Task JoinTournamentThrowsHubExceptionWhenTournamentDoesNotExist()
    {
        var fixture = CreateFixture((_, _) => Task.FromResult(false));

        var exception = await Assert.ThrowsAsync<HubException>(() => fixture.Hub.JoinTournament(_tournamentId));

        Assert.Equal("Tournament was not found.", exception.Message);
        Assert.Equal(1, fixture.Access.CallCount);
        Assert.Equal(0, fixture.Groups.AddCallCount);
    }

    [Fact]
    public async Task JoinTournamentThrowsHubExceptionWhenMainApiIsUnavailable()
    {
        var accessException = new TournamentChatAccessException("Main API unavailable.", new InvalidOperationException("Connection failed."));

        var fixture = CreateFixture((_, _) => Task.FromException<bool>(accessException));

        var exception = await Assert.ThrowsAsync<HubException>(() => fixture.Hub.JoinTournament(_tournamentId));

        Assert.Equal("Tournament verification is temporarily unavailable. Please try again.", exception.Message);
        Assert.Equal(1, fixture.Access.CallCount);
        Assert.Equal(0, fixture.Groups.AddCallCount);
    }

    [Fact]
    public async Task JoinTournamentAddsConnectionToTournamentGroupWhenTournamentExists()
    {
        var fixture = CreateFixture();

        await fixture.Hub.JoinTournament(_tournamentId);

        Assert.Equal(1, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(_issuer, fixture.Access.LastIssuer);
        Assert.Equal(_subject, fixture.Access.LastSubject);
        Assert.Equal(1, fixture.Access.CallCount);
        Assert.Equal(_tournamentId, fixture.Access.LastTournamentId);
        Assert.Equal(1, fixture.Groups.AddCallCount);
        Assert.Equal("connection-1", fixture.Groups.LastConnectionId);
        Assert.Equal($"tournament:{_tournamentId:N}", fixture.Groups.LastGroupName);
        Assert.Equal(0, fixture.Groups.RemoveCallCount);
    }

    [Fact]
    public async Task JoinTournamentPropagatesCancellationWhenConnectionIsAborted()
    {
        using var cancellationTokenSource = new CancellationTokenSource();

        await cancellationTokenSource.CancelAsync();

        var cancellationToken = cancellationTokenSource.Token;

        var fixture = CreateFixture(
            (_, token) =>
            {
                Assert.Equal(cancellationToken, token);
                return Task.FromException<bool>(new OperationCanceledException(token));
            },
            cancellationToken);

        var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fixture.Hub.JoinTournament(_tournamentId));

        Assert.Equal(cancellationToken, exception.CancellationToken);
        Assert.Equal(0, fixture.Groups.AddCallCount);
    }

    // LeaveTournament

    [Fact]
    public async Task LeaveTournamentThrowsHubExceptionWhenIdIsEmpty()
    {
        var fixture = CreateFixture();

        var exception = await Assert.ThrowsAsync<HubException>(() => fixture.Hub.LeaveTournament(Guid.Empty));

        Assert.Equal("Tournament ID cannot be empty.", exception.Message);
        Assert.Equal(0, fixture.Groups.RemoveCallCount);
    }

    [Fact]
    public async Task LeaveTournamentRemovesConnectionFromTournamentGroup()
    {
        var fixture = CreateFixture((_, _) => Task.FromResult(false));

        await fixture.Hub.LeaveTournament(_tournamentId);

        Assert.Equal(1, fixture.Groups.RemoveCallCount);
        Assert.Equal("connection-1", fixture.Groups.LastConnectionId);
        Assert.Equal($"tournament:{_tournamentId:N}", fixture.Groups.LastGroupName);

        // Leaving does not require checking whether the tournament exists.
        Assert.Equal(0, fixture.Access.CallCount);
    }

    // SendMessage: validation

    [Fact]
    public async Task SendMessageThrowsHubExceptionWhenTournamentIdIsEmpty()
    {
        var fixture = CreateFixture();

        var exception = await Assert.ThrowsAsync<HubException>(() => fixture.Hub.SendMessage(Guid.Empty, "Hello"));

        Assert.Equal("Tournament ID cannot be empty.", exception.Message);
        Assert.Equal(0, fixture.Access.CallCount);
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

        var exception = await Assert.ThrowsAsync<HubException>(() => fixture.Hub.SendMessage(_tournamentId, text!));

        Assert.Equal("Message cannot be empty.", exception.Message);
        Assert.Equal(0, fixture.Access.CallCount);
        Assert.Equal(0, fixture.Writer.AddCallCount);
        Assert.Equal(0, fixture.Client.ReceivedMessageCallCount);
    }

    [Fact]
    public async Task SendMessageThrowsHubExceptionWhenTextExceedsMaximumLength()
    {
        var fixture = CreateFixture();

        var text = new string('a', 2001);

        var exception = await Assert.ThrowsAsync<HubException>(() => fixture.Hub.SendMessage(_tournamentId, text));

        Assert.Equal("Message cannot exceed 2000 characters.", exception.Message);
        Assert.Equal(0, fixture.Access.CallCount);
        Assert.Equal(0, fixture.Writer.AddCallCount);
        Assert.Equal(0, fixture.Client.ReceivedMessageCallCount);
    }

    // SendMessage: tournament access

    [Fact]
    public async Task SendMessageDoesNotPersistWhenTournamentDoesNotExist()
    {
        var fixture = CreateFixture((_, _) => Task.FromResult(false));

        var exception = await Assert.ThrowsAsync<HubException>(() => fixture.Hub.SendMessage(_tournamentId, "Hello"));

        Assert.Equal("Tournament was not found.", exception.Message);
        Assert.Equal(1, fixture.Access.CallCount);
        Assert.Equal(0, fixture.Writer.AddCallCount);
        Assert.Empty(fixture.Writer.Messages);
        Assert.Equal(0, fixture.Client.ReceivedMessageCallCount);
    }

    [Fact]
    public async Task SendMessageDoesNotPersistWhenMainApiIsUnavailable()
    {
        var accessException = new TournamentChatAccessException("Main API unavailable.", new InvalidOperationException("Connection failed."));

        var fixture = CreateFixture((_, _) => Task.FromException<bool>(accessException));

        var exception = await Assert.ThrowsAsync<HubException>(() => fixture.Hub.SendMessage(_tournamentId, "Hello"));

        Assert.Equal("Tournament verification is temporarily unavailable. Please try again.", exception.Message);
        Assert.Empty(fixture.Writer.Messages);
        Assert.Equal(0, fixture.Client.ReceivedMessageCallCount);
    }

    // SendMessage: successful operation

    [Fact]
    public async Task SendMessagePersistsAndBroadcastsMessageWhenTournamentExists()
    {
        var fixture = CreateFixture();

        await fixture.Hub.SendMessage(_tournamentId, "  Hello tournament chat!  ");

        var savedMessage = Assert.Single(fixture.Writer.Messages);

        Assert.Equal(1, fixture.Access.CallCount);
        Assert.Equal(_tournamentId, fixture.Access.LastTournamentId);
        Assert.Equal(1, fixture.Writer.AddCallCount);
        Assert.NotEqual(ObjectId.Empty, savedMessage.Id);
        Assert.Equal(_tournamentId, savedMessage.TournamentId);
        Assert.Equal(_resolvedUser.UserId, savedMessage.SenderUserId);
        Assert.Equal(_resolvedUser.DisplayName, savedMessage.SenderDisplayName);
        Assert.Equal(1, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(_issuer, fixture.Access.LastIssuer);
        Assert.Equal(_subject, fixture.Access.LastSubject);
        Assert.Equal("Hello tournament chat!", savedMessage.Text);
        Assert.Equal(DateTimeKind.Utc, savedMessage.SentAtUtc.Kind);
        Assert.Equal(1, fixture.Client.ReceivedMessageCallCount);
        Assert.NotNull(fixture.Client.LastMessage);
        Assert.Equal($"tournament:{_tournamentId:N}", fixture.Clients.LastGroupName);
    }

    [Fact]
    public async Task SendMessageAcceptsTextAtMaximumLength()
    {
        var fixture = CreateFixture();

        var text = new string('a', 2000);

        await fixture.Hub.SendMessage(_tournamentId, text);

        var savedMessage = Assert.Single(fixture.Writer.Messages);

        Assert.Equal(text, savedMessage.Text);
        Assert.Equal(1, fixture.Client.ReceivedMessageCallCount);
    }

    [Fact]
    public async Task SendMessageDoesNotBroadcastWhenPersistenceFails()
    {
        var fixture = CreateFixture();

        var expectedException = new InvalidOperationException("MongoDB insert failed.");

        fixture.Writer.ExceptionToThrow = expectedException;

        var actualException = await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Hub.SendMessage(_tournamentId, "Hello"));

        Assert.Same(expectedException, actualException);
        Assert.Equal(1, fixture.Access.CallCount);
        Assert.Equal(1, fixture.Writer.AddCallCount);
        Assert.Empty(fixture.Writer.Messages);
        Assert.Equal(0, fixture.Client.ReceivedMessageCallCount);
    }

    [Theory]
    [InlineData("iss")]
    [InlineData("sub")]
    public async Task JoinTournamentThrowsHubExceptionWhenIdentityClaimIsMissing(
    string missingClaim)
    {
        var claims = missingClaim switch
        {
            "iss" => new[] { new Claim("sub", _subject) },
            "sub" => new[] { new Claim("iss", _issuer) },
            _ => throw new ArgumentOutOfRangeException(nameof(missingClaim))
        };

        var fixture = CreateFixture(user: CreatePrincipal(claims));

        var exception = await Assert.ThrowsAsync<HubException>(() => fixture.Hub.JoinTournament(_tournamentId));

        Assert.Equal("Authenticated user identity is incomplete.", exception.Message);
        Assert.Equal(0, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(0, fixture.Access.CallCount);
        Assert.Equal(0, fixture.Groups.AddCallCount);
    }

    [Fact]
    public async Task JoinTournamentThrowsHubExceptionWhenLocalUserIsNotFound()
    {
        var fixture = CreateFixture(identityHandler: (_, _, _) => Task.FromResult<ResolvedChatUser?>(null));

        var exception = await Assert.ThrowsAsync<HubException>(() => fixture.Hub.JoinTournament(_tournamentId));

        Assert.Equal("Your account is not registered in the platform.", exception.Message);
        Assert.Equal(1, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(0, fixture.Access.CallCount);
        Assert.Equal(0, fixture.Groups.AddCallCount);
    }

    [Fact]
    public async Task JoinTournamentThrowsHubExceptionWhenIdentityResolutionFails()
    {
        var accessException = new TournamentChatAccessException("Main API unavailable.", new InvalidOperationException("Connection failed."));

        var fixture = CreateFixture(identityHandler: (_, _, _) => Task.FromException<ResolvedChatUser?>(accessException));

        var exception = await Assert.ThrowsAsync<HubException>(() => fixture.Hub.JoinTournament(_tournamentId));

        Assert.Equal("User identity verification is temporarily unavailable. Please try again.", exception.Message);
        Assert.Equal(1, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(0, fixture.Access.CallCount);
        Assert.Equal(0, fixture.Groups.AddCallCount);
    }

    [Fact]
    public async Task SendMessageReusesResolvedUserFromCurrentConnection()
    {
        var fixture = CreateFixture();

        await fixture.Hub.JoinTournament(_tournamentId);

        await fixture.Hub.SendMessage(_tournamentId, "Hello");

        Assert.Equal(1, fixture.Access.ResolveUserIdentityCallCount);
        Assert.Equal(2, fixture.Access.CallCount);

        var savedMessage = Assert.Single(fixture.Writer.Messages);

        Assert.Equal(_resolvedUser.UserId, savedMessage.SenderUserId);
        Assert.Equal(_resolvedUser.DisplayName, savedMessage.SenderDisplayName);
        Assert.Equal(1, fixture.Client.ReceivedMessageCallCount);
    }

    // Test fixture

    private static ChatHubTestFixture CreateFixture(Func<Guid, CancellationToken, Task<bool>>? accessHandler = null, CancellationToken connectionAborted = default, Func<string, string, CancellationToken, Task<ResolvedChatUser?>>? identityHandler = null, ClaimsPrincipal? user = null)
    {
        var writer = new StubChatMessageWriter();

        var access = new StubTournamentChatAccessService(accessHandler ?? ((_, _) => Task.FromResult(true)), identityHandler ?? ((_, _, _) => Task.FromResult<ResolvedChatUser?>(_resolvedUser)));

        var groups = new StubGroupManager();
        var client = new StubChatClient();
        var clients = new StubHubCallerClients(client);

        var hub = new ChatHub(writer, access)
        {
            Context = new StubHubCallerContext(connectionAborted, user ?? CreateAuthenticatedPrincipal()),
            Groups = groups,
            Clients = clients
        };

        return new ChatHubTestFixture(hub, writer, access, groups, client, clients);
    }

    private static ClaimsPrincipal CreateAuthenticatedPrincipal()
    {
        var identity = new ClaimsIdentity([new Claim("iss", _issuer), new Claim("sub", _subject)], authenticationType: "Bearer");
        return new ClaimsPrincipal(identity);
    }

    private static ClaimsPrincipal CreatePrincipal(params Claim[] claims)
    {
        var identity = new ClaimsIdentity(claims, authenticationType: "Bearer");
        return new ClaimsPrincipal(identity);
    }

    private sealed record ChatHubTestFixture(ChatHub Hub, StubChatMessageWriter Writer, StubTournamentChatAccessService Access, StubGroupManager Groups, StubChatClient Client, StubHubCallerClients Clients);

    private sealed class StubChatMessageWriter : IChatMessageWriter
    {
        public List<ChatMessageDocument> Messages { get; } = [];

        public int AddCallCount { get; private set; }

        public Exception? ExceptionToThrow { get; set; }

        public Task AddAsync(ChatMessageDocument message, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            AddCallCount++;

            if (ExceptionToThrow is not null)
            {
                return Task.FromException(ExceptionToThrow);
            }

            // MongoDB assigns an ObjectId when inserting a document.
            if (message.Id == ObjectId.Empty)
            {
                message.Id = ObjectId.GenerateNewId();
            }

            Messages.Add(message);

            return Task.CompletedTask;
        }
    }

    private sealed class StubTournamentChatAccessService(Func<Guid, CancellationToken, Task<bool>> tournamentHandler, Func<string, string, CancellationToken, Task<ResolvedChatUser?>> identityHandler) : ITournamentChatAccessService
    {
        public int CallCount { get; private set; }

        public Guid LastTournamentId { get; private set; }

        public CancellationToken LastCancellationToken { get; private set; }

        public int ResolveUserIdentityCallCount { get; private set; }

        public string? LastIssuer { get; private set; }

        public string? LastSubject { get; private set; }

        public Task<bool> TournamentExistsAsync(Guid tournamentId, CancellationToken cancellationToken)
        {
            CallCount++;
            LastTournamentId = tournamentId;
            LastCancellationToken = cancellationToken;

            return tournamentHandler(tournamentId, cancellationToken);
        }

        public Task<ResolvedChatUser?> ResolveUserIdentityAsync(string issuer, string subject, CancellationToken cancellationToken)
        {
            ResolveUserIdentityCallCount++;

            LastIssuer = issuer;
            LastSubject = subject;
            LastCancellationToken = cancellationToken;

            return identityHandler(issuer, subject, cancellationToken);
        }
    }

    private sealed class StubGroupManager : IGroupManager
    {
        public int AddCallCount { get; private set; }

        public int RemoveCallCount { get; private set; }

        public string? LastConnectionId { get; private set; }

        public string? LastGroupName { get; private set; }

        public Task AddToGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            AddCallCount++;
            LastConnectionId = connectionId;
            LastGroupName = groupName;

            return Task.CompletedTask;
        }

        public Task RemoveFromGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default)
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

    private sealed class StubHubCallerClients(IChatClient client) : IHubCallerClients<IChatClient>
    {
        public string? LastGroupName { get; private set; }

        public IChatClient All => client;

        public IChatClient Caller => client;

        public IChatClient Others => client;

        public IChatClient AllExcept(IReadOnlyList<string> excludedConnectionIds) => client;

        public IChatClient Client(string connectionId) => client;

        public IChatClient Clients(IReadOnlyList<string> connectionIds) => client;

        public IChatClient Group(string groupName)
        {
            LastGroupName = groupName;
            return client;
        }

        public IChatClient GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => client;

        public IChatClient Groups(IReadOnlyList<string> groupNames) => client;

        public IChatClient OthersInGroup(string groupName) => client;

        public IChatClient User(string userId) => client;

        public IChatClient Users(IReadOnlyList<string> userIds) => client;
    }

    private sealed class StubHubCallerContext(CancellationToken connectionAborted, ClaimsPrincipal? user) : HubCallerContext
    {
        public override string ConnectionId => "connection-1";

        public override string? UserIdentifier => null;

        public override ClaimsPrincipal? User => user;

        public override IDictionary<object, object?> Items { get; } = new Dictionary<object, object?>();

        public override IFeatureCollection Features { get; } = new FeatureCollection();

        public override CancellationToken ConnectionAborted => connectionAborted;

        public override void Abort()
        {
        }
    }
}
