using System.Net.Http.Headers;
using Microsoft.AspNetCore.SignalR.Client;
using SportTournaments.ChatClient.Contracts;
using SportTournaments.ChatClient.Services;

const string hubUrl = "https://localhost:7060/hubs/chat";
const int syncPageSize = 50;

var tournamentId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");

using var shutdownCts = new CancellationTokenSource();

var isManualDisconnect = false;

Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    shutdownCts.Cancel();
};

var accessToken = Environment.GetEnvironmentVariable("SPORTS_TOURNAMENT_ACCESS_TOKEN");
if (string.IsNullOrWhiteSpace(accessToken))
{
    throw new InvalidOperationException("SPORTS_TOURNAMENT_ACCESS_TOKEN is not configured.");
}

using var httpClient = new HttpClient
{
    BaseAddress = new Uri("https://localhost:7060")
};

httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

using var messageSynchronizer = new ChatMessageSynchronizer(httpClient, tournamentId, syncPageSize, DisplayMessage);

await using var connection = new HubConnectionBuilder()
    .WithUrl(hubUrl, options =>
    {
        options.AccessTokenProvider = () => Task.FromResult<string?>(accessToken);
    })
    .WithAutomaticReconnect()
    .Build();

connection.On<ChatMessageDto>("ReceiveMessage", messageSynchronizer.HandleReceivedMessage);

connection.Reconnecting += error =>
{
    Console.WriteLine();
    Console.WriteLine("SignalR connection lost. Reconnecting...");

    if (error is not null)
    {
        Console.WriteLine(error.Message);
    }

    return Task.CompletedTask;
};

connection.Reconnected += async connectionId =>
{
    Console.WriteLine();
    Console.WriteLine($"SignalR reconnected. ConnectionId: {connectionId}");

    try
    {
        await connection.InvokeAsync("JoinTournament", tournamentId, shutdownCts.Token).ConfigureAwait(false);

        Console.WriteLine($"Successfully rejoined tournament: {tournamentId}");

        await messageSynchronizer.SynchronizeAsync(shutdownCts.Token).ConfigureAwait(false);
    }
    catch (OperationCanceledException) when (shutdownCts.IsCancellationRequested)
    {
        // Application is shutting down.
    }
    catch (Exception exception)
    {
        Console.WriteLine($"Failed to restore chat: {exception.Message}");
    }
};

connection.Closed += async error =>
{
    Console.WriteLine();
    Console.WriteLine($"SignalR connection closed: {error?.Message ?? "No error details"}");

    if (shutdownCts.IsCancellationRequested || isManualDisconnect)
    {
        return;
    }

    Console.WriteLine("Starting manual reconnection...");

    try
    {
        await ConnectAndJoinWithRetryAsync(connection, messageSynchronizer, tournamentId, shutdownCts.Token).ConfigureAwait(false);
    }
    catch (OperationCanceledException) when (shutdownCts.IsCancellationRequested)
    {
        // Application is shutting down.
    }
    catch (Exception exception)
    {
        Console.WriteLine($"Failed to restore chat: {exception.Message}");
    }
};

try
{
    await ConnectAndJoinWithRetryAsync(connection, messageSynchronizer, tournamentId,shutdownCts.Token).ConfigureAwait(false);

    Console.WriteLine("Enter message or /exit to quit.");
    Console.WriteLine("Commands: /disconnect, /reconnect, /sync");

    while (true)
    {
        Console.Write("> ");

        var text = await Console.In.ReadLineAsync(shutdownCts.Token).ConfigureAwait(false);

        if (text is null || text.Equals("/exit", StringComparison.OrdinalIgnoreCase))
        {
            break;
        }

        if (text.Equals("/disconnect", StringComparison.OrdinalIgnoreCase))
        {
            if (connection.State == HubConnectionState.Disconnected)
            {
                Console.WriteLine("Already disconnected.");
                continue;
            }

            isManualDisconnect = true;

            await connection.StopAsync(shutdownCts.Token).ConfigureAwait(false);

            Console.WriteLine("SignalR disconnected manually.");
            continue;
        }

        if (text.Equals("/reconnect", StringComparison.OrdinalIgnoreCase))
        {
            if (connection.State != HubConnectionState.Disconnected)
            {
                Console.WriteLine("Connection is not disconnected.");
                continue;
            }

            isManualDisconnect = false;

            await ConnectAndJoinWithRetryAsync(connection, messageSynchronizer, tournamentId, shutdownCts.Token).ConfigureAwait(false);

            continue;
        }

        if (text.Equals("/sync", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                await messageSynchronizer.SynchronizeAsync(shutdownCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (shutdownCts.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                Console.WriteLine($"Message synchronization failed: {exception.Message}");
            }

            continue;
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            continue;
        }

        if (connection.State != HubConnectionState.Connected)
        {
            Console.WriteLine($"Message not sent. Current connection state: {connection.State}");
            continue;
        }

        try
        {
            await connection.InvokeAsync("SendMessage", tournamentId, text, shutdownCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (shutdownCts.IsCancellationRequested)
        {
            break;
        }
        catch (Exception exception)
        {
            Console.WriteLine($"Message could not be sent: {exception.Message}");
        }
    }
}
catch (OperationCanceledException) when (shutdownCts.IsCancellationRequested)
{
    Console.WriteLine("Shutting down...");
}
catch (Exception exception)
{
    Console.WriteLine($"SignalR error: {exception.Message}");
}
finally
{
    shutdownCts.Cancel();
}

static void DisplayMessage(ChatMessageDto message)
{
    Console.WriteLine();
    Console.WriteLine($"[{message.SentAtUtc:HH:mm:ss}] " +  $"{message.SenderDisplayName}: {message.Text}");
    Console.Write("> ");
}


static async Task ConnectAndJoinWithRetryAsync(HubConnection connection, ChatMessageSynchronizer synchronizer, Guid tournamentId, CancellationToken cancellationToken)
{
    var retryDelays = new[]
    {
        TimeSpan.FromSeconds(2),
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(10),
        TimeSpan.FromSeconds(30)
    };

    var attempt = 0;

    // 1. Establish SignalR connection.
    while (!cancellationToken.IsCancellationRequested)
    {
        try
        {
            if (connection.State == HubConnectionState.Disconnected)
            {
                Console.WriteLine("Connecting to SignalR...");

                await connection.StartAsync(cancellationToken).ConfigureAwait(false);
            }

            if (connection.State != HubConnectionState.Connected)
            {
                throw new InvalidOperationException($"Unexpected connection state: {connection.State}");
            }

            break;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return;
        }
        catch (Exception exception)
        {
            var delay = retryDelays[Math.Min(attempt, retryDelays.Length - 1)];

            attempt++;

            Console.WriteLine($"Connection attempt failed: {exception.Message}");
            Console.WriteLine($"Retrying in {delay.TotalSeconds} seconds...");

            await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
        }
    }

    if (cancellationToken.IsCancellationRequested)
    {
        return;
    }

    // 2. Join tournament group.
    await connection.InvokeAsync("JoinTournament", tournamentId, cancellationToken).ConfigureAwait(false);

    Console.WriteLine("Connected successfully.");
    Console.WriteLine($"Joined tournament: {tournamentId}");

    // 3. Synchronize message history.
    try
    {
        await synchronizer.SynchronizeAsync(cancellationToken).ConfigureAwait(false);
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
    {
        return;
    }
    catch (Exception exception)
    {
        Console.WriteLine($"Message synchronization failed: {exception.Message}");
        Console.WriteLine("You can retry synchronization using /sync.");
    }
}
