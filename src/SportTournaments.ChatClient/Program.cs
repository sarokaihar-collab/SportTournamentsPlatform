using Microsoft.AspNetCore.SignalR.Client;

const string hubUrl = "https://localhost:7060/hubs/chat";

var tournamentId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");

await using var connection = new HubConnectionBuilder().WithUrl(hubUrl).Build();

connection.On<ChatMessageDto>("ReceiveMessage", message =>
{
    Console.WriteLine();
    Console.WriteLine($"[{message.SentAtUtc:HH:mm:ss}] " + $"{message.SenderDisplayName}: {message.Text}");
    Console.Write("> ");
});

try
{
    await connection.StartAsync();

    Console.WriteLine($"Connected. ConnectionId: {connection.ConnectionId}");

    await connection.InvokeAsync("JoinTournament", tournamentId);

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

        await connection.InvokeAsync("SendMessage", tournamentId, text);
    }
}
catch (Exception exception)
{
    Console.WriteLine($"SignalR error: {exception.Message}");
}

public sealed record ChatMessageDto(string Id, Guid TournamentId, Guid SenderUserId, string SenderDisplayName, string Text, DateTime SentAtUtc);