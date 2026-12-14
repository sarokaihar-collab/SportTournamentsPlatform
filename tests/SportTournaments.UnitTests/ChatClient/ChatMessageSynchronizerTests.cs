using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using SportTournaments.ChatClient.Contracts;
using SportTournaments.ChatClient.Services;
using SportTournaments.Domain.Tournaments;

namespace SportTournaments.UnitTests.ChatClient;

public sealed class ChatMessageSynchronizerTests
{
    private static readonly Guid _tournamentId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");

    private static readonly Guid _senderId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static readonly DateTime _baseTimestamp =new(2026, 12, 14, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task FirstRunLoadsEntireHistoryUsingMultiplePages()
    {
        // Arrange
        var message1 = CreateMessage("000000000000000000000001", 1);
        var message2 = CreateMessage("000000000000000000000002", 2);
        var message3 = CreateMessage("000000000000000000000003", 3);

        var requestedUris = new List<Uri>();

        var handler = new StubHttpMessageHandler((request, _) =>
        {
            requestedUris.Add(request.RequestUri!);

            if (requestedUris.Count == 1)
            {
                return Task.FromResult(JsonResponse(new ChatMessagesPageDto([message1, message2], CreateCursor(message2))));
            }

            return Task.FromResult(JsonResponse(new ChatMessagesPageDto([message3], null)));
        });

        using var httpClient = CreateHttpClient(handler);

        var receivedMessages = new List<ChatMessageDto>();

        using var synchronizer = new ChatMessageSynchronizer(httpClient, _tournamentId, 2, receivedMessages.Add);

        // Act
        await synchronizer.SynchronizeAsync();

        // Assert
        Assert.Equal([message1.Id, message2.Id, message3.Id], receivedMessages.Select(message => message.Id));
        Assert.Equal(2, requestedUris.Count);
        Assert.DoesNotContain("afterId", requestedUris[0].Query);
        Assert.Contains($"afterId={message2.Id}", requestedUris[1].Query);
    }

    [Fact]
    public async Task SubsequentSyncUsesLastSuccessfullySynchronizedCursor()
    {
        // Arrange
        var message = CreateMessage("000000000000000000000001", 1);

        var requestedUris = new List<Uri>();

        var handler = new StubHttpMessageHandler((request, _) =>
        {
            requestedUris.Add(request.RequestUri!);

            if (requestedUris.Count == 1)
            {
                return Task.FromResult(JsonResponse(new ChatMessagesPageDto([message], null)));
            }

            return Task.FromResult(JsonResponse(new ChatMessagesPageDto([], null)));
        });

        using var httpClient = CreateHttpClient(handler);

        using var synchronizer = new ChatMessageSynchronizer(httpClient, _tournamentId, 50, _ => { });

        // Act
        await synchronizer.SynchronizeAsync();
        await synchronizer.SynchronizeAsync();

        // Assert
        Assert.Equal(2, requestedUris.Count);

        Assert.Contains($"afterId={message.Id}", requestedUris[1].Query);
    }

    [Fact]
    public async Task HandleReceivedMessageDoesNotDisplayDuplicateMessages()
    {
        // Arrange
        var message = CreateMessage("000000000000000000000001", 1);

        using var httpClient = CreateHttpClient(new StubHttpMessageHandler((_, _) => Task.FromResult(JsonResponse(new ChatMessagesPageDto([], null)))));

        var receivedMessages = new List<ChatMessageDto>();

        using var synchronizer = new ChatMessageSynchronizer(httpClient, _tournamentId, 50, receivedMessages.Add);

        // Act
        synchronizer.HandleReceivedMessage(message);
        synchronizer.HandleReceivedMessage(message);

        // Assert
        Assert.Single(receivedMessages);
        Assert.Equal(message.Id, receivedMessages[0].Id);
    }

    [Fact]
    public async Task SynchronizeAsyncSerializesConcurrentCalls()
    {
        // Arrange
        var message = CreateMessage("000000000000000000000001", 1);

        var firstRequestStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var releaseFirstRequest = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var secondRequestStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var requestedUris = new ConcurrentQueue<Uri>();

        var requestCount = 0;

        var handler = new StubHttpMessageHandler(async (request, token) =>
        {
            requestedUris.Enqueue(request.RequestUri!);

            var currentRequest = Interlocked.Increment(ref requestCount);

            if (currentRequest == 1)
            {
                firstRequestStarted.TrySetResult(true);

                await releaseFirstRequest.Task.WaitAsync(token);

                return JsonResponse(new ChatMessagesPageDto([message], null));
            }

            _ = secondRequestStarted.TrySetResult(true);

            return JsonResponse(new ChatMessagesPageDto([], null));
        });

        using var httpClient = CreateHttpClient(handler);

        using var synchronizer = new ChatMessageSynchronizer(httpClient, _tournamentId, 50, _ => { });

        // Act
        var firstSync = synchronizer.SynchronizeAsync();

        await firstRequestStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var secondSync = synchronizer.SynchronizeAsync();

        await Task.Delay(100);

        var secondRequestStartedBeforeRelease = secondRequestStarted.Task.IsCompleted;

        releaseFirstRequest.TrySetResult(true);

        await Task.WhenAll(firstSync, secondSync);

        // Assert
        Assert.False(secondRequestStartedBeforeRelease);

        Assert.Equal(2, requestCount);

        var uris = requestedUris.ToArray();

        Assert.Contains($"afterId={message.Id}", uris[1].Query);
    }

    [Fact]
    public async Task SynchronizeAsyncRetriesOnTransientHttpError()
    {
        // Arrange
        var requestCount = 0;

        var handler = new StubHttpMessageHandler((_, _) =>
        {
            if (Interlocked.Increment(ref requestCount) == 1)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            }

            return Task.FromResult(JsonResponse(new ChatMessagesPageDto([], null)));
        });

        using var httpClient = CreateHttpClient(handler);

        using var synchronizer = new ChatMessageSynchronizer(httpClient, _tournamentId, 50, _ => { });

        // Act
        await synchronizer.SynchronizeAsync();

        // Assert
        Assert.Equal(2, requestCount);
    }

    [Fact]
    public async Task SynchronizeAsyncStopsWhenCancelled()
    {
        // Arrange
        var requestStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var handler = new StubHttpMessageHandler(async (_, token) =>
        {
            requestStarted.TrySetResult(true);

            await Task.Delay(Timeout.InfiniteTimeSpan, token);

            return JsonResponse(new ChatMessagesPageDto([], null));
        });

        using var httpClient = CreateHttpClient(handler);

        using var synchronizer = new ChatMessageSynchronizer(httpClient, _tournamentId, 50, _ => { });

        using var cancellationTokenSource = new CancellationTokenSource();

        // Act
        var synchronizationTask = synchronizer.SynchronizeAsync(cancellationTokenSource.Token);

        await requestStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        cancellationTokenSource.Cancel();

        // Assert
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await synchronizationTask);
    }

    [Fact]
    public async Task SynchronizeAsyncDeduplicatesMessageReceivedThroughSignalR()
    {
        // Arrange
        var message = CreateMessage("000000000000000000000001", 1);

        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(JsonResponse(new ChatMessagesPageDto([message], null))));

        using var httpClient = CreateHttpClient(handler);

        var receivedMessages = new List<ChatMessageDto>();

        using var synchronizer = new ChatMessageSynchronizer(httpClient, _tournamentId, 50, receivedMessages.Add);

        // Act
        synchronizer.HandleReceivedMessage(message);

        await synchronizer.SynchronizeAsync();

        // Assert
        Assert.Single(receivedMessages);
    }

    [Fact]
    public async Task SynchronizeAsyncDoesNotRetryPermanentHttpErrors()
    {
        // Arrange
        var requestCount = 0;

        var handler = new StubHttpMessageHandler((_, _) =>
        {
            Interlocked.Increment(ref requestCount);

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest));
        });

        using var httpClient = CreateHttpClient(handler);

        using var synchronizer = new ChatMessageSynchronizer(httpClient, _tournamentId, 50, _ => { });

        // Act
        await Assert.ThrowsAsync<HttpRequestException>(() => synchronizer.SynchronizeAsync());

        // Assert
        Assert.Equal(1, requestCount);
    }

    [Fact]
    public async Task SynchronizeAsync_RejectsInconsistentNextCursor()
    {
        // Arrange
        var message1 = CreateMessage("000000000000000000000001", 1);

        var message2 = CreateMessage("000000000000000000000002", 2);

        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(JsonResponse(new ChatMessagesPageDto([message1], CreateCursor(message2)))));

        using var httpClient = CreateHttpClient(handler);

        using var synchronizer = new ChatMessageSynchronizer(httpClient, _tournamentId, 50, _ => { });

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(() => synchronizer.SynchronizeAsync());
    }

    private static ChatMessageDto CreateMessage(string id, int secondsOffset)
    {
        return new ChatMessageDto(id, _tournamentId, _senderId, "Test User", $"Message {secondsOffset}", _baseTimestamp.AddSeconds(secondsOffset));
    }

    private static ChatMessagesCursorDto CreateCursor(ChatMessageDto message)
    {
        return new ChatMessagesCursorDto(message.SentAtUtc, message.Id);
    }

    private static HttpClient CreateHttpClient(HttpMessageHandler handler)
    {
        return new HttpClient(handler)
        {
            BaseAddress = new Uri("https://chat-test.local")
        };
    }

    private static HttpResponseMessage JsonResponse(ChatMessagesPageDto page)
    {
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(page, options: JsonSerializerOptions.Web)
        };
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> sendAsync)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return sendAsync(request, cancellationToken);
        }
    }
}
