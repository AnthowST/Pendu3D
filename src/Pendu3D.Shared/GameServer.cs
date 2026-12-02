using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Pendu3D.Shared;

/// <summary>
/// Serveur de jeu : tous les joueurs connectés devinent le même mot en même temps.
/// Lettre juste = +10 par occurrence, mot complété = +25, lettre fausse = -5.
/// Utilisé par le serveur console et par le bouton « Héberger » du client.
/// </summary>
public sealed class GameServer : IDisposable
{
    public const int DefaultPort = 5555;
    public const int MaxErrors = 6;
    const int MaxPlayers = 12;
    const int PointsPerLetter = 10, WordBonus = 25, WrongPenalty = 5, RoundDelaySeconds = 6;

    sealed class Player(Connection conn)
    {
        public Connection Conn { get; } = conn;
        public string Name { get; set; } = "";
        public int Score { get; set; }
    }

    readonly TcpListener listener;
    readonly CancellationTokenSource cts = new();
    readonly object gate = new();
    readonly List<Player> players = [];
    readonly HashSet<char> tried = [];
    readonly Random rnd = new();

    string word = "", category = "", status = GameStatus.Playing;
    int errors, round;

    public GameServer(int port = DefaultPort)
    {
        Port = port;
        listener = new TcpListener(IPAddress.Any, port);
    }

    public int Port { get; }
    public event Action<string>? Log;

    /// <summary>Démarre l'écoute. Lève SocketException si le port est déjà pris.</summary>
    public void Start()
    {
        listener.Start();
        lock (gate) NewRound();
        _ = AcceptLoopAsync();
        Log?.Invoke($"Serveur démarré sur le port {Port}");
    }

    async Task AcceptLoopAsync()
    {
        while (!cts.IsCancellationRequested)
        {
            TcpClient tcp;
            try { tcp = await listener.AcceptTcpClientAsync(cts.Token); }
            catch { break; }
            _ = HandleClientAsync(tcp);
        }
    }

    async Task HandleClientAsync(TcpClient tcp)
    {
        var conn = new Connection(tcp);
        Player? me = null;
        try
        {
            using var joinTimeout = CancellationTokenSource.CreateLinkedTokenSource(cts.Token);
            joinTimeout.CancelAfter(TimeSpan.FromSeconds(10));
            var hello = await conn.ReceiveAsync(joinTimeout.Token);
            if (hello?.Type != MsgType.Join) return;

            lock (gate)
            {
                if (players.Count < MaxPlayers)
                {
                    me = new Player(conn) { Name = UniqueName(hello.Name) };
                    players.Add(me);
                    conn.Send(new Msg { Type = MsgType.Welcome, Name = me.Name });
                    BroadcastLocked(Info($"{me.Name} a rejoint la partie", "join"));
                    BroadcastStateLocked();
                    Log?.Invoke($"{me.Name} a rejoint ({conn.RemoteEndPoint}) — {players.Count} joueur(s)");
                }
            }
            if (me is null)
            {
                conn.Send(new Msg { Type = MsgType.Error, Text = "La partie est pleine." });
                await conn.FlushAndCloseAsync();
                return;
            }

            while (await conn.ReceiveAsync(cts.Token) is { } msg)
                Handle(me, msg);
        }
        catch
        {
            // Client parti ou message invalide : on le déconnecte.
        }
        finally
        {
            if (me is not null)
            {
                lock (gate)
                {
                    players.Remove(me);
                    BroadcastLocked(Info($"{me.Name} a quitté la partie", "leave"));
                    BroadcastStateLocked();
                    Log?.Invoke($"{me.Name} est parti — {players.Count} joueur(s)");
                }
            }
            conn.Dispose();
        }
    }

    void Handle(Player p, Msg msg)
    {
        lock (gate)
        {
            switch (msg.Type)
            {
                case MsgType.Chat:
                    var text = new string((msg.Text ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
                    if (text.Length == 0) return;
                    if (text.Length > 200) text = text[..200];
                    BroadcastLocked(new Msg { Type = MsgType.Chat, Name = p.Name, Text = text });
                    break;

                case MsgType.Guess when status == GameStatus.Playing:
                    var letter = Normalize(msg.Text);
                    if (letter.Length != 1 || !tried.Add(letter[0])) return;
                    GuessLetter(p, letter[0]);
                    BroadcastStateLocked();
                    break;

                case MsgType.GuessWord when status == GameStatus.Playing:
                    var guess = Normalize(msg.Text);
                    if (guess.Length == 0) return;
                    GuessWord(p, guess);
                    BroadcastStateLocked();
                    break;
            }
        }
    }

    void GuessLetter(Player p, char c)
    {
        int count = word.Count(x => x == c);
        if (count > 0)
        {
            int pts = count * PointsPerLetter;
            p.Score += pts;
            BroadcastLocked(Info($"{p.Name} a trouvé {c}{(count > 1 ? $" (×{count})" : "")}  +{pts}", "good"));
            if (word.All(tried.Contains)) Win(p);
        }
        else
        {
            errors++;
            p.Score = Math.Max(0, p.Score - WrongPenalty);
            BroadcastLocked(Info($"{p.Name} : pas de {c}  −{WrongPenalty}", "bad"));
            if (errors >= MaxErrors) Lose();
        }
    }

    void GuessWord(Player p, string guess)
    {
        if (guess == word)
        {
            int hidden = word.Distinct().Count(c => !tried.Contains(c));
            foreach (var c in word) tried.Add(c);
            p.Score += hidden * PointsPerLetter;
            BroadcastLocked(Info($"{p.Name} a deviné le mot entier !  +{hidden * PointsPerLetter}", "good"));
            Win(p);
        }
        else
        {
            errors = Math.Min(MaxErrors, errors + 1);
            p.Score = Math.Max(0, p.Score - 2 * WrongPenalty);
            BroadcastLocked(Info($"{p.Name} propose « {guess} » : raté  −{2 * WrongPenalty}", "bad"));
            if (errors >= MaxErrors) Lose();
        }
    }

    void Win(Player p)
    {
        status = GameStatus.Won;
        p.Score += WordBonus;
        BroadcastLocked(Info($"Bravo ! Le mot était {word}. Bonus +{WordBonus} pour {p.Name}", "win"));
        Log?.Invoke($"Manche {round} gagnée par {p.Name} ({word})");
        ScheduleNextRound();
    }

    void Lose()
    {
        status = GameStatus.Lost;
        BroadcastLocked(Info($"Pendu ! Le mot était {word}", "lose"));
        Log?.Invoke($"Manche {round} perdue ({word})");
        ScheduleNextRound();
    }

    void ScheduleNextRound()
    {
        int r = round;
        _ = Task.Delay(TimeSpan.FromSeconds(RoundDelaySeconds), cts.Token).ContinueWith(t =>
        {
            if (t.IsCanceled) return;
            lock (gate)
            {
                if (round != r) return;
                NewRound();
                BroadcastLocked(Info($"Manche {round} — thème : {category}", "round"));
                BroadcastStateLocked();
            }
        });
    }

    void NewRound()
    {
        (category, word) = Words.Pick(rnd, word);
        tried.Clear();
        errors = 0;
        status = GameStatus.Playing;
        round++;
    }

    // ---------- Envois (toujours sous le verrou, pour garder l'ordre des messages) ----------

    void BroadcastLocked(Msg msg)
    {
        foreach (var p in players) p.Conn.Send(msg);
    }

    void BroadcastStateLocked()
    {
        bool ended = status != GameStatus.Playing;
        BroadcastLocked(new Msg
        {
            Type = MsgType.State,
            Masked = new string(word.Select(c => tried.Contains(c) ? c : '_').ToArray()),
            Correct = new string(tried.Where(word.Contains).Order().ToArray()),
            Wrong = new string(tried.Where(c => !word.Contains(c)).Order().ToArray()),
            Errors = errors,
            MaxErrors = MaxErrors,
            Status = status,
            Word = ended ? word : null,
            Category = category,
            Round = round,
            NextRoundIn = ended ? RoundDelaySeconds : 0,
            Players = players.OrderByDescending(p => p.Score).ThenBy(p => p.Name)
                             .Select(p => new PlayerInfo { Name = p.Name, Score = p.Score }).ToList(),
        });
    }

    static Msg Info(string text, string kind) => new() { Type = MsgType.Info, Text = text, Kind = kind };

    string UniqueName(string? requested)
    {
        var name = new string((requested ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (name.Length > 16) name = name[..16];
        if (name.Length == 0) name = "Joueur";
        var candidate = name;
        for (int i = 2; players.Any(p => p.Name.Equals(candidate, StringComparison.OrdinalIgnoreCase)); i++)
            candidate = $"{name}{i}";
        return candidate;
    }

    /// <summary>Majuscules sans accents, lettres A-Z uniquement (« é » devient « E »).</summary>
    static string Normalize(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        var sb = new StringBuilder();
        foreach (var ch in s.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            var u = char.ToUpperInvariant(ch);
            if (u is >= 'A' and <= 'Z') sb.Append(u);
        }
        return sb.ToString();
    }

    public void Dispose()
    {
        cts.Cancel();
        listener.Stop();
        lock (gate)
        {
            foreach (var p in players) p.Conn.Dispose();
            players.Clear();
        }
    }
}
