using Microsoft.AspNetCore.SignalR.Client;

const string hubUrl = "https://localhost:7060/hubs/chat";

var tournamentId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");

using var shutdownCts = new CancellationTokenSource();

Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;    
};

await using var connection = new HubConnectionBuilder()
    .WithUrl(hubUrl)
    .WithAutomaticReconnect()
    .Build();

connection.On<ChatMessageDto>("ReceiveMessage", message =>
{
    Console.WriteLine();
    Console.WriteLine(
        $"[{message.SentAtUtc:HH:mm:ss}] " +
        $"{message.SenderDisplayName}: {message.Text}");

    Console.Write("> ");
});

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
        await connection.InvokeAsync("JoinTournament", tournamentId).ConfigureAwait(false);

        Console.WriteLine($"Successfully rejoined tournament: {tournamentId}");
    }
    catch (Exception exception)
    {
        Console.WriteLine($"Failed to rejoin tournament: {exception.Message}");
    }
};

connection.Closed += async error =>
{
    Console.WriteLine();
    Console.WriteLine($"SignalR connection closed: {error?.Message ?? "No error details"}");

    if (shutdownCts.IsCancellationRequested)
    {
        return;
    }

    Console.WriteLine("Starting manual reconnection...");

    await ConnectAndJoinWithRetryAsync(connection, tournamentId, shutdownCts.Token).ConfigureAwait(false);
};

try
{
    await ConnectAndJoinWithRetryAsync(connection, tournamentId, shutdownCts.Token).ConfigureAwait(false);

    Console.WriteLine($"Joined tournament: {tournamentId}");
    Console.WriteLine("Enter message or /exit to quit.");

    while (true)
    {
        Console.Write("> ");

        var text = Console.ReadLine();

        if (text is null || text.Equals("/exit", StringComparison.OrdinalIgnoreCase))
        {
            break;
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            continue;
        }

        await connection.InvokeAsync("SendMessage", tournamentId, text).ConfigureAwait(false);
    }
}
catch (Exception exception)
{
    Console.WriteLine($"SignalR error: {exception.Message}");
}

static async Task ConnectAndJoinWithRetryAsync(HubConnection connection, Guid tournamentId, CancellationToken cancellationToken)
{
    var retryDelays = new[]
    {
        TimeSpan.FromSeconds(2),
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(10),
        TimeSpan.FromSeconds(30)
    };

    var attempt = 0;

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

            await connection.InvokeAsync("JoinTournament", tournamentId, cancellationToken).ConfigureAwait(false);

            Console.WriteLine("Connected successfully.");
            Console.WriteLine($"Joined tournament: {tournamentId}");

            return;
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

            try
            {
                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
        }
    }
}

public sealed record ChatMessageDto(string Id, Guid TournamentId, Guid SenderUserId, string SenderDisplayName, string Text, DateTime SentAtUtc);

