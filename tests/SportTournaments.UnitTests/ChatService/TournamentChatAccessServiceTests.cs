
using Grpc.Core;
using Microsoft.Extensions.Logging.Abstractions;
using SportTournaments.ChatService.Exceptions;
using SportTournaments.ChatService.Services;
using SportTournaments.ChatService.Services.Models;
using SportTournaments.Contracts.Tournaments.V1;
using Xunit;

namespace SportTournaments.UnitTests.ChatService;

public sealed class TournamentChatAccessServiceTests
{
    private static readonly Guid TournamentId =
        Guid.Parse("11111111-1111-1111-1111-111111111111");

    private const string Issuer = "http://localhost:8080/realms/sports-tournament";
    private const string Subject = "test-user-subject";
    private const string DisplayName = "Test User";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TournamentExistsAsyncReturnsExpectedResult(bool exists)
    {
        var client = CreateUnusedClient(
            existsHandler: (_, _) => CreateCall(
                new CheckTournamentExistsResponse { Exists = exists }));

        var service = CreateService(client);

        var result = await service.TournamentExistsAsync(
            TournamentId,
            CancellationToken.None);

        Assert.Equal(exists, result);
        Assert.Equal(1, client.CallCount);
    }

    [Fact]
    public async Task TournamentExistsAsyncThrowsWhenTournamentIdIsEmpty()
    {
        var client = CreateUnusedClient();
        var service = CreateService(client);

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.TournamentExistsAsync(
                Guid.Empty,
                CancellationToken.None));

        Assert.Equal(0, client.CallCount);
    }

    [Fact]
    public async Task TournamentExistsAsyncThrowsTournamentChatAccessExceptionWhenGrpcIsUnavailable()
    {
        var client = CreateUnusedClient(
            existsHandler: (_, _) => CreateFailedCall<CheckTournamentExistsResponse>(
                new RpcException(new Status(StatusCode.Unavailable, "Service unavailable"))));

        var service = CreateService(client);

        await Assert.ThrowsAsync<TournamentChatAccessException>(
            () => service.TournamentExistsAsync(
                TournamentId,
                CancellationToken.None));

        Assert.Equal(1, client.CallCount);
    }

    [Fact]
    public async Task TournamentExistsAsyncThrowsOperationCanceledExceptionWhenRequestIsCancelled()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        var client = CreateUnusedClient(
            existsHandler: (_, _) => CreateFailedCall<CheckTournamentExistsResponse>(
                new RpcException(new Status(StatusCode.Cancelled, "Cancelled"))));

        var service = CreateService(client);

        var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => service.TournamentExistsAsync(TournamentId, cts.Token));

        Assert.Equal(cts.Token, exception.CancellationToken);
        Assert.Equal(1, client.CallCount);
    }

    [Fact]
    public async Task CheckTournamentChatAccessAsyncMapsAllStatusesAndSendsExpectedRequest()
    {
        var cases = new[]
        {
            (
                Status: (CheckTournamentChatAccessStatus)1,
                Expected: TournamentChatAccessCheckStatus.UserNotFound,
                HasUser: false
            ),
            (
                Status: (CheckTournamentChatAccessStatus)2,
                Expected: TournamentChatAccessCheckStatus.TournamentNotFound,
                HasUser: true
            ),
            (
                Status: (CheckTournamentChatAccessStatus)3,
                Expected: TournamentChatAccessCheckStatus.AccessDenied,
                HasUser: true
            ),
            (
                Status: (CheckTournamentChatAccessStatus)4,
                Expected: TournamentChatAccessCheckStatus.AccessGranted,
                HasUser: true
            )
        };

        foreach (var testCase in cases)
        {
            var userId = Guid.NewGuid();

            var response = new CheckTournamentChatAccessResponse
            {
                Status = testCase.Status,
                UserId = testCase.HasUser ? userId.ToString() : string.Empty,
                DisplayName = testCase.HasUser ? DisplayName : string.Empty
            };

            CheckTournamentChatAccessRequest? capturedRequest = null;

            var client = CreateUnusedClient(
                chatAccessHandler: (request, _) =>
                {
                    capturedRequest = request;
                    return CreateCall(response);
                });

            var service = CreateService(client);

            var result = await service.CheckTournamentChatAccessAsync(
                TournamentId,
                Issuer,
                Subject,
                CancellationToken.None);

            Assert.Equal(testCase.Expected, result.Status);
            Assert.Equal(testCase.HasUser, result.User is not null);

            if (testCase.HasUser)
            {
                Assert.Equal(userId, result.User!.UserId);
                Assert.Equal(DisplayName, result.User.DisplayName);
            }

            Assert.NotNull(capturedRequest);
            Assert.Equal(TournamentId.ToString(), capturedRequest.TournamentId);
            Assert.Equal(Issuer, capturedRequest.Issuer);
            Assert.Equal(Subject, capturedRequest.Subject);

            Assert.Equal(1, client.ChatAccessCallCount);
            Assert.Equal(0, client.CallCount);
        }
    }

    [Fact]
    public async Task CheckTournamentChatAccessAsyncThrowsWhenTournamentIdIsEmpty()
    {
        var client = CreateUnusedClient();
        var service = CreateService(client);

        var exception = await Assert.ThrowsAsync<ArgumentException>(
            () => service.CheckTournamentChatAccessAsync(
                Guid.Empty,
                Issuer,
                Subject,
                CancellationToken.None));

        Assert.Equal("tournamentId", exception.ParamName);
        Assert.Equal(0, client.ChatAccessCallCount);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public async Task CheckTournamentChatAccessAsyncThrowsWhenIssuerIsEmpty(string issuer)
    {
        var client = CreateUnusedClient();
        var service = CreateService(client);

        var exception = await Assert.ThrowsAsync<ArgumentException>(
            () => service.CheckTournamentChatAccessAsync(
                TournamentId,
                issuer,
                Subject,
                CancellationToken.None));

        Assert.Equal("issuer", exception.ParamName);
        Assert.Equal(0, client.ChatAccessCallCount);
    }

    [Fact]
    public async Task CheckTournamentChatAccessAsyncThrowsWhenIssuerIsTooLong()
    {
        var client = CreateUnusedClient();
        var service = CreateService(client);

        var exception = await Assert.ThrowsAsync<ArgumentException>(
            () => service.CheckTournamentChatAccessAsync(
                TournamentId,
                new string('i', 501),
                Subject,
                CancellationToken.None));

        Assert.Equal("issuer", exception.ParamName);
        Assert.Equal(0, client.ChatAccessCallCount);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public async Task CheckTournamentChatAccessAsyncThrowsWhenSubjectIsEmpty(string subject)
    {
        var client = CreateUnusedClient();
        var service = CreateService(client);

        var exception = await Assert.ThrowsAsync<ArgumentException>(
            () => service.CheckTournamentChatAccessAsync(
                TournamentId,
                Issuer,
                subject,
                CancellationToken.None));

        Assert.Equal("subject", exception.ParamName);
        Assert.Equal(0, client.ChatAccessCallCount);
    }

    [Fact]
    public async Task CheckTournamentChatAccessAsyncThrowsWhenSubjectIsTooLong()
    {
        var client = CreateUnusedClient();
        var service = CreateService(client);

        var exception = await Assert.ThrowsAsync<ArgumentException>(
            () => service.CheckTournamentChatAccessAsync(
                TournamentId,
                Issuer,
                new string('s', 256),
                CancellationToken.None));

        Assert.Equal("subject", exception.ParamName);
        Assert.Equal(0, client.ChatAccessCallCount);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task CheckTournamentChatAccessAsyncThrowsWhenResponseContainsInvalidUserId(int status)
    {
        var response = new CheckTournamentChatAccessResponse
        {
            Status = (CheckTournamentChatAccessStatus)status,
            UserId = "not-a-guid",
            DisplayName = DisplayName
        };

        var client = CreateUnusedClient(
            chatAccessHandler: (_, _) => CreateCall(response));

        var service = CreateService(client);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CheckTournamentChatAccessAsync(
                TournamentId,
                Issuer,
                Subject,
                CancellationToken.None));

        Assert.Equal(1, client.ChatAccessCallCount);
    }

    [Fact]
    public async Task CheckTournamentChatAccessAsyncThrowsWhenResponseContainsEmptyDisplayName()
    {
        var response = new CheckTournamentChatAccessResponse
        {
            Status = (CheckTournamentChatAccessStatus)4,
            UserId = Guid.NewGuid().ToString(),
            DisplayName = string.Empty
        };

        var client = CreateUnusedClient(
            chatAccessHandler: (_, _) => CreateCall(response));

        var service = CreateService(client);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CheckTournamentChatAccessAsync(
                TournamentId,
                Issuer,
                Subject,
                CancellationToken.None));

        Assert.Equal(1, client.ChatAccessCallCount);
    }

    [Fact]
    public async Task CheckTournamentChatAccessAsyncThrowsWhenResponseContainsUnknownStatus()
    {
        var response = new CheckTournamentChatAccessResponse
        {
            Status = (CheckTournamentChatAccessStatus)999,
            UserId = Guid.NewGuid().ToString(),
            DisplayName = DisplayName
        };

        var client = CreateUnusedClient(
            chatAccessHandler: (_, _) => CreateCall(response));

        var service = CreateService(client);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CheckTournamentChatAccessAsync(
                TournamentId,
                Issuer,
                Subject,
                CancellationToken.None));

        Assert.Equal(1, client.ChatAccessCallCount);
    }

    [Fact]
    public async Task CheckTournamentChatAccessAsyncThrowsTournamentChatAccessExceptionWhenGrpcIsUnavailable()
    {
        var client = CreateUnusedClient(
            chatAccessHandler: (_, _) =>
                CreateFailedCall<CheckTournamentChatAccessResponse>(
                    new RpcException(new Status(StatusCode.Unavailable, "Service unavailable"))));

        var service = CreateService(client);

        await Assert.ThrowsAsync<TournamentChatAccessException>(
            () => service.CheckTournamentChatAccessAsync(
                TournamentId,
                Issuer,
                Subject,
                CancellationToken.None));

        Assert.Equal(1, client.ChatAccessCallCount);
    }

    [Fact]
    public async Task CheckTournamentChatAccessAsyncThrowsOperationCanceledExceptionWhenRequestIsCancelled()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        var client = CreateUnusedClient(
            chatAccessHandler: (_, _) =>
                CreateFailedCall<CheckTournamentChatAccessResponse>(
                    new RpcException(new Status(StatusCode.Cancelled, "Cancelled"))));

        var service = CreateService(client);

        var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => service.CheckTournamentChatAccessAsync(
                TournamentId,
                Issuer,
                Subject,
                cts.Token));

        Assert.Equal(cts.Token, exception.CancellationToken);
        Assert.Equal(1, client.ChatAccessCallCount);
    }

    private static TournamentChatAccessService CreateService(
        StubTournamentServiceClient client)
    {
        return new TournamentChatAccessService(
            client,
            NullLogger<TournamentChatAccessService>.Instance);
    }

    private static StubTournamentServiceClient CreateUnusedClient(
        Func<CheckTournamentExistsRequest, CancellationToken, AsyncUnaryCall<CheckTournamentExistsResponse>>? existsHandler = null,
        Func<CheckTournamentChatAccessRequest, CancellationToken, AsyncUnaryCall<CheckTournamentChatAccessResponse>>? chatAccessHandler = null)
    {
        return new StubTournamentServiceClient(
            existsHandler ?? ((_, _) => throw new InvalidOperationException(
                "Unexpected CheckTournamentExists call.")),
            chatAccessHandler ?? ((_, _) => throw new InvalidOperationException(
                "Unexpected CheckTournamentChatAccess call.")));
    }

    private static AsyncUnaryCall<TResponse> CreateCall<TResponse>(TResponse response)
    {
        return new AsyncUnaryCall<TResponse>(
            Task.FromResult(response),
            Task.FromResult(new Metadata()),
            () => Status.DefaultSuccess,
            () => new Metadata(),
            () => { });
    }

    private static AsyncUnaryCall<TResponse> CreateFailedCall<TResponse>(Exception exception)
    {
        return new AsyncUnaryCall<TResponse>(
            Task.FromException<TResponse>(exception),
            Task.FromResult(new Metadata()),
            () => Status.DefaultSuccess,
            () => new Metadata(),
            () => { });
    }

    private sealed class StubTournamentServiceClient : TournamentService.TournamentServiceClient
    {
        private readonly Func<
            CheckTournamentExistsRequest,
            CancellationToken,
            AsyncUnaryCall<CheckTournamentExistsResponse>> _existsHandler;

        private readonly Func<
            CheckTournamentChatAccessRequest,
            CancellationToken,
            AsyncUnaryCall<CheckTournamentChatAccessResponse>> _chatAccessHandler;

        public int CallCount { get; private set; }

        public int ChatAccessCallCount { get; private set; }

        public StubTournamentServiceClient(
            Func<CheckTournamentExistsRequest, CancellationToken, AsyncUnaryCall<CheckTournamentExistsResponse>> existsHandler,
            Func<CheckTournamentChatAccessRequest, CancellationToken, AsyncUnaryCall<CheckTournamentChatAccessResponse>> chatAccessHandler)
        {
            _existsHandler = existsHandler;
            _chatAccessHandler = chatAccessHandler;
        }

        public override AsyncUnaryCall<CheckTournamentExistsResponse> CheckTournamentExistsAsync(
            CheckTournamentExistsRequest request,
            Metadata? headers = null,
            DateTime? deadline = null,
            CancellationToken cancellationToken = default)
        {
            CallCount++;
            return _existsHandler(request, cancellationToken);
        }

        public override AsyncUnaryCall<CheckTournamentChatAccessResponse> CheckTournamentChatAccessAsync(
            CheckTournamentChatAccessRequest request,
            Metadata? headers = null,
            DateTime? deadline = null,
            CancellationToken cancellationToken = default)
        {
            ChatAccessCallCount++;
            return _chatAccessHandler(request, cancellationToken);
        }
    }
}
