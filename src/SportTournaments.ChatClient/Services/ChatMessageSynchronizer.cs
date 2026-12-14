using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using global::SportTournaments.ChatClient.Contracts;

namespace SportTournaments.ChatClient.Services;

public sealed class ChatMessageSynchronizer : IDisposable
{
    private const int _maxPageSize = 100;
    private const int _maxRememberedMessageIds = 10_000;

    private static readonly TimeSpan[] _retryDelays =
    [
        TimeSpan.FromSeconds(2),
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(10),
        TimeSpan.FromSeconds(30)
    ];

    private readonly HttpClient _httpClient;
    private readonly Guid _tournamentId;
    private readonly int _pageSize;
    private readonly Action<ChatMessageDto> _displayMessage;

    private readonly object _stateLock = new();

    private readonly HashSet<string> _receivedMessageIds =
        new(StringComparer.Ordinal);

    private readonly Queue<string> _receivedMessageIdOrder = new();

    private readonly SemaphoreSlim _synchronizationLock = new(1, 1);

    // Cursor of the last message successfully read through HTTP.
    private ChatMessagesCursorDto? _lastSynchronizedCursor;

    public ChatMessageSynchronizer(HttpClient httpClient, Guid tournamentId, int pageSize, Action<ChatMessageDto> displayMessage)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(displayMessage);

        if (tournamentId == Guid.Empty)
        {
            throw new ArgumentException("Tournament ID cannot be empty.", nameof(tournamentId));
        }

        if (pageSize is < 1 or > _maxPageSize)
        {
            throw new ArgumentOutOfRangeException(nameof(pageSize), $"Page size must be between 1 and {_maxPageSize}.");
        }

        _httpClient = httpClient;
        _tournamentId = tournamentId;
        _pageSize = pageSize;
        _displayMessage = displayMessage;
    }

    public void HandleReceivedMessage(ChatMessageDto message)
    {
        ArgumentNullException.ThrowIfNull(message);

        lock (_stateLock)
        {
            if (!_receivedMessageIds.Add(message.Id))
            {
                return;
            }

            _receivedMessageIdOrder.Enqueue(message.Id);

            if (_receivedMessageIdOrder.Count > _maxRememberedMessageIds)
            {
                var oldestId = _receivedMessageIdOrder.Dequeue();
                _receivedMessageIds.Remove(oldestId);
            }
        }

        _displayMessage(message);
    }

    public async Task SynchronizeAsync(CancellationToken cancellationToken = default)
    {
        await _synchronizationLock.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            var cursor = _lastSynchronizedCursor;

            Console.WriteLine("Synchronizing missed messages...");

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var page = await GetPageWithRetryAsync(cursor, cancellationToken).ConfigureAwait(false);

                if (page.Items is null)
                {
                    throw new InvalidOperationException("Chat API returned an invalid page: Items is null.");
                }

                foreach (var message in page.Items)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    HandleReceivedMessage(message);
                }

                if (page.NextCursor is not null && page.Items.Count == 0)
                {
                    throw new InvalidOperationException("Chat API returned a cursor without any messages.");
                }

                if (page.Items.Count > 0)
                {
                    var newestMessage = page.Items[page.Items.Count - 1];
                    var pageCursor = CreateCursor(newestMessage);

                    if (!IsAfter(pageCursor, cursor))
                    {
                        throw new InvalidOperationException("Chat API returned a cursor that does not advance.");
                    }

                    if (page.NextCursor is not null &&
                        !AreEqual(pageCursor, page.NextCursor))
                    {
                        throw new InvalidOperationException("Chat API returned an inconsistent next cursor.");
                    }

                    cursor = pageCursor;
                    _lastSynchronizedCursor = cursor;
                }

                if (page.NextCursor is null)
                {
                    break;
                }
            }

            Console.WriteLine("Message synchronization completed.");
        }
        finally
        {
            _synchronizationLock.Release();
        }
    }

    private async Task<ChatMessagesPageDto> GetPageWithRetryAsync(ChatMessagesCursorDto? cursor, CancellationToken cancellationToken)
    {
        var requestUri = BuildRequestUri(cursor);
        var retryAttempt = 0;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var page = await _httpClient.GetFromJsonAsync<ChatMessagesPageDto>(requestUri, cancellationToken).ConfigureAwait(false);

                return page ?? throw new InvalidOperationException("Chat API returned an empty response.");
            }
            catch (HttpRequestException exception) when (IsTransient(exception.StatusCode))
            {
                await WaitBeforeRetryAsync(retryAttempt++, exception.Message, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // HttpClient timeout, not application shutdown.
                await WaitBeforeRetryAsync(retryAttempt++, "HTTP request timed out.", cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private string BuildRequestUri(ChatMessagesCursorDto? cursor)
    {
        var requestUri =
            $"/api/tournaments/{_tournamentId:D}/messages/after" +
            $"?limit={_pageSize}";

        if (cursor is null)
        {
            return requestUri;
        }

        var timestamp = Uri.EscapeDataString(cursor.SentAtUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));

        var id = Uri.EscapeDataString(cursor.Id);

        return requestUri + $"&afterSentAtUtc={timestamp}" + $"&afterId={id}";
    }

    private static bool IsTransient(HttpStatusCode? statusCode)
    {
        if (statusCode is null)
        {
            // Network-level errors without an HTTP status code.
            return true;
        }

        var statusCodeValue = (int)statusCode.Value;

        return statusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests || statusCodeValue >= 500;
    }

    private static async Task WaitBeforeRetryAsync(int retryAttempt, string error, CancellationToken cancellationToken)
    {
        var delay = _retryDelays[Math.Min(retryAttempt, _retryDelays.Length - 1)];

        Console.WriteLine($"Chat history request failed: {error}");

        Console.WriteLine( $"Retrying HTTP request in {delay.TotalSeconds} seconds...");

        await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
    }

    private static ChatMessagesCursorDto CreateCursor(ChatMessageDto message)
    {
        return new ChatMessagesCursorDto(message.SentAtUtc, message.Id);
    }
    private static bool IsAfter(ChatMessagesCursorDto candidate, ChatMessagesCursorDto? cursor)
    {
        if (cursor is null)
        {
            return true;
        }

        var timestampComparison = candidate.SentAtUtc.CompareTo(cursor.SentAtUtc);

        return timestampComparison > 0 || (timestampComparison == 0 && string.CompareOrdinal(candidate.Id, cursor.Id) > 0);
    }

    private static bool AreEqual(ChatMessagesCursorDto first, ChatMessagesCursorDto second)
    {
        return first.SentAtUtc == second.SentAtUtc && string.Equals(first.Id, second.Id, StringComparison.Ordinal);
    }

    public void Dispose()
    {
        _synchronizationLock.Dispose();
    }
}
