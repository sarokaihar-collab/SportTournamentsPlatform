using Grpc.Core;
using Microsoft.Extensions.Logging.Abstractions;
using SportTournaments.ChatService.Exceptions;
using SportTournaments.ChatService.Services;
using SportTournaments.Contracts.Tournaments.V1;

namespace SportTournaments.UnitTests.ChatService;

public sealed class TournamentChatAccessServiceTests
{
    private static readonly Guid _tournamentId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TournamentExistsAsyncReturnsExpectedResult(bool exists)
    {
        // Arrange
        CheckTournamentExistsRequest? capturedRequest = null;

        var client = new StubTournamentServiceClient((request, _) =>
        {
            capturedRequest = request;
            return CreateCall(new CheckTournamentExistsResponse
            {
                Exists = exists
            });
        });

        var service = new TournamentChatAccessService(client, null);

        // Act
        var result = await service.TournamentExistsAsync(_tournamentId, CancellationToken.None);

        // Assert
        Assert.Equal(exists, result);
        Assert.NotNull(capturedRequest);
        Assert.Equal(_tournamentId.ToString("D"), capturedRequest.TournamentId);
        Assert.Equal(1, client.CallCount);
    }

    [Fact]
    public async Task TournamentExistsAsyncThrowsArgumentExceptionWhenIdIsEmpty()
    {
        // Arrange
        var client = new StubTournamentServiceClient((_, _) => throw new InvalidOperationException("gRPC must not be called."));

        var service = new TournamentChatAccessService(client, null);

        // Act
        var exception = await Assert.ThrowsAsync<ArgumentException>(() => service.TournamentExistsAsync(Guid.Empty, CancellationToken.None));

        // Assert
        Assert.Equal("tournamentId", exception.ParamName);
        Assert.Equal(0, client.CallCount);
    }

    [Fact]
    public async Task TournamentExistsAsyncThrowsAccessExceptionWhenGrpcUnavailable()
    {
        // Arrange
        var grpcException = new RpcException(new Status(StatusCode.Unavailable, "Main API unavailable."));

        var client = new StubTournamentServiceClient((_, _) => throw grpcException);

        var service = new TournamentChatAccessService(client, NullLogger<TournamentChatAccessService>.Instance);

        // Act
        var exception = await Assert.ThrowsAsync<TournamentChatAccessException>(() => service.TournamentExistsAsync(_tournamentId, CancellationToken.None));

        // Assert
        Assert.Same(grpcException, exception.InnerException);
        Assert.Equal(1, client.CallCount);
    }

    [Fact]
    public async Task TournamentExistsAsyncThrowsOperationCanceledExceptionWhenRequestIsCancelled()
    {
        // Arrange
        using var cancellationTokenSource = new CancellationTokenSource();

        await cancellationTokenSource.CancelAsync();

        var client = new StubTournamentServiceClient((_, cancellationToken) =>
        {
            Assert.True(cancellationToken.IsCancellationRequested);
            throw new RpcException( new Status(StatusCode.Cancelled, "Request cancelled."));
        });

        var service = new TournamentChatAccessService(client, null);

        // Act
        var exception = await Assert.ThrowsAsync<OperationCanceledException>(() => service.TournamentExistsAsync(_tournamentId, cancellationTokenSource.Token));

        // Assert
        Assert.Equal(cancellationTokenSource.Token, exception.CancellationToken);

        Assert.Equal(1, client.CallCount);
    }

    private static AsyncUnaryCall<CheckTournamentExistsResponse> CreateCall(CheckTournamentExistsResponse response)
    {
        return new AsyncUnaryCall<CheckTournamentExistsResponse>(Task.FromResult(response), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { });
    }

    private sealed class StubTournamentServiceClient : TournamentService.TournamentServiceClient
    {
        private readonly Func<CheckTournamentExistsRequest, CancellationToken, AsyncUnaryCall<CheckTournamentExistsResponse>> _handler;

        public int CallCount { get; private set; }

        public StubTournamentServiceClient(Func<CheckTournamentExistsRequest, CancellationToken, AsyncUnaryCall<CheckTournamentExistsResponse>> handler)
        {
            _handler = handler;
        }

        public override AsyncUnaryCall<CheckTournamentExistsResponse>
            CheckTournamentExistsAsync(CheckTournamentExistsRequest request, Metadata headers = null, DateTime? deadline = null, CancellationToken cancellationToken = default)
        {
            CallCount++;

            return _handler(request, cancellationToken);
        }
    }
}
