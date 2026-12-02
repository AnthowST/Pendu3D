using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;

namespace Pendu3D.Shared;

/// <summary>Types de messages échangés (une ligne JSON par message).</summary>
public static class MsgType
{
    // Client -> serveur
    public const string Join = "join";           // Name
    public const string Guess = "guess";         // Text = lettre
    public const string GuessWord = "guessword"; // Text = mot
    public const string Chat = "chat";           // Text

    // Serveur -> client
    public const string Welcome = "welcome";     // Name = pseudo attribué
    public const string State = "state";         // état complet de la partie
    public const string Info = "info";           // Text + Kind (good, bad, win, lose, join, leave, round)
    public const string Error = "error";         // Text
}

public static class GameStatus
{
    public const string Playing = "playing";
    public const string Won = "won";
    public const string Lost = "lost";
}

public sealed class PlayerInfo
{
    public string Name { get; set; } = "";
    public int Score { get; set; }
}

public sealed class Msg
{
    public string Type { get; set; } = "";
    public string? Name { get; set; }
    public string? Text { get; set; }
    public string? Kind { get; set; }

    // État de la partie
    public string? Masked { get; set; }   // ex. "_A__E"
    public string? Correct { get; set; }  // lettres justes déjà proposées
    public string? Wrong { get; set; }    // lettres fausses déjà proposées
    public int Errors { get; set; }
    public int MaxErrors { get; set; }
    public string? Status { get; set; }
    public string? Word { get; set; }     // seulement en fin de manche
    public string? Category { get; set; }
    public int Round { get; set; }
    public int NextRoundIn { get; set; }
    public List<PlayerInfo>? Players { get; set; }
}

/// <summary>Connexion TCP : messages JSON séparés par des retours à la ligne, envois en file d'attente.</summary>
public sealed class Connection : IDisposable
{
    static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
    };
    const int MaxLineLength = 16 * 1024;

    readonly TcpClient tcp;
    readonly StreamReader reader;
    readonly StreamWriter writer;
    readonly Channel<Msg> outbox = Channel.CreateUnbounded<Msg>(new UnboundedChannelOptions { SingleReader = true });
    readonly Task sendLoop;
    int disposed;

    public Connection(TcpClient tcp)
    {
        this.tcp = tcp;
        tcp.NoDelay = true;
        var stream = tcp.GetStream();
        var utf8 = new UTF8Encoding(false);
        reader = new StreamReader(stream, utf8);
        writer = new StreamWriter(stream, utf8) { NewLine = "\n", AutoFlush = true };
        RemoteEndPoint = tcp.Client.RemoteEndPoint?.ToString() ?? "?";
        sendLoop = Task.Run(SendLoopAsync);
    }

    public string RemoteEndPoint { get; }

    public static async Task<Connection> ConnectAsync(string host, int port, CancellationToken ct = default)
    {
        var tcp = new TcpClient();
        try
        {
            await tcp.ConnectAsync(host, port, ct);
            return new Connection(tcp);
        }
        catch
        {
            tcp.Dispose();
            throw;
        }
    }

    /// <summary>Met le message en file d'envoi (ne bloque jamais).</summary>
    public void Send(Msg msg) => outbox.Writer.TryWrite(msg);

    async Task SendLoopAsync()
    {
        try
        {
            await foreach (var msg in outbox.Reader.ReadAllAsync())
                await writer.WriteLineAsync(JsonSerializer.Serialize(msg, Json));
        }
        catch
        {
            Dispose();
        }
    }

    /// <summary>Attend le prochain message ; null quand l'autre côté ferme la connexion.</summary>
    public async Task<Msg?> ReceiveAsync(CancellationToken ct = default)
    {
        while (true)
        {
            var line = await reader.ReadLineAsync(ct);
            if (line is null) return null;
            if (line.Length > MaxLineLength) throw new InvalidDataException("Message trop long.");
            if (line.Length == 0) continue;
            return JsonSerializer.Deserialize<Msg>(line, Json);
        }
    }

    /// <summary>Envoie ce qui reste dans la file, puis ferme.</summary>
    public async Task FlushAndCloseAsync()
    {
        outbox.Writer.TryComplete();
        await Task.WhenAny(sendLoop, Task.Delay(1000));
        Dispose();
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) == 1) return;
        outbox.Writer.TryComplete();
        tcp.Dispose();
    }
}

public static class NetUtil
{
    /// <summary>Adresses IPv4 de ce PC sur le réseau local (pour que les amis puissent se connecter).</summary>
    public static IReadOnlyList<string> LocalAddresses()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && !a.Address.ToString().StartsWith("169.254."))
                .Select(a => a.Address.ToString())
                .Distinct()
                .ToList();
        }
        catch
        {
            return [];
        }
    }
}
