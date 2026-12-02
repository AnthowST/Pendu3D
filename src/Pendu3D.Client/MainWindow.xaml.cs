using System.Net.Sockets;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Pendu3D.Shared;

namespace Pendu3D.Client;

public partial class MainWindow : Window
{
    readonly Scene3D scene;
    readonly Settings settings = Settings.Load();
    readonly Dictionary<char, Button> keys = [];

    Connection? conn;
    GameServer? hosted;
    CancellationTokenSource? netCts;
    Msg? state;
    string myName = "";
    DateTime? nextRoundAt;
    Point? dragFrom;

    Brush B(string key) => (Brush)FindResource(key);

    public MainWindow()
    {
        InitializeComponent();
        scene = new Scene3D(Viewport);
        BuildKeyboard();

        NameBox.Text = settings.Name;
        HostBox.Text = settings.Host;
        PortBox.Text = settings.Port.ToString();

        CompositionTarget.Rendering += OnFrame;
        Loaded += OnLoaded;
        Closed += (_, _) => Disconnect(null);
    }

    /// <summary>Raccourcis en ligne de commande : --name Bob --join 192.168.1.20:5555, ou --host.</summary>
    async void OnLoaded(object? sender, RoutedEventArgs e)
    {
        var args = Environment.GetCommandLineArgs();
        string? Arg(string k) { int i = Array.IndexOf(args, k); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }

        if (Arg("--name") is { } n) NameBox.Text = n;
        if (Arg("--join") is { } j)
        {
            var hp = j.Split(':');
            HostBox.Text = hp[0];
            if (hp.Length > 1) PortBox.Text = hp[1];
            await JoinAsync();
        }
        else if (args.Contains("--host"))
        {
            await HostAsync();
        }
        else
        {
            NameBox.Focus();
            NameBox.SelectAll();
        }
    }

    // ===================== Connexion =====================

    async void Join_Click(object sender, RoutedEventArgs e) => await JoinAsync();
    async void Host_Click(object sender, RoutedEventArgs e) => await HostAsync();

    async void ConnectField_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) await JoinAsync();
    }

    int? ReadPort()
    {
        if (int.TryParse(PortBox.Text.Trim(), out var p) && p is > 0 and < 65536) return p;
        ConnectError.Text = "Le port doit être un nombre entre 1 et 65535.";
        return null;
    }

    async Task JoinAsync()
    {
        if (ReadPort() is not { } port) return;
        var host = HostBox.Text.Trim();
        if (host.Length == 0) { ConnectError.Text = "Indique l'adresse du serveur."; return; }
        await ConnectAsync(host, port);
    }

    async Task HostAsync()
    {
        if (ReadPort() is not { } port) return;
        try
        {
            hosted = new GameServer(port);
            hosted.Start();
        }
        catch (SocketException)
        {
            hosted?.Dispose();
            hosted = null;
            ConnectError.Text = $"Le port {port} est déjà utilisé. Un serveur tourne peut-être déjà : essaie « Rejoindre ».";
            return;
        }
        await ConnectAsync("127.0.0.1", port);
        if (conn is null) { hosted?.Dispose(); hosted = null; }
    }

    async Task ConnectAsync(string host, int port)
    {
        var name = NameBox.Text.Trim();
        if (name.Length == 0) { ConnectError.Text = "Choisis un pseudo."; NameBox.Focus(); return; }

        SetBusy(true);
        ConnectError.Text = "";
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var c = await Connection.ConnectAsync(host, port, timeout.Token);
            c.Send(new Msg { Type = MsgType.Join, Name = name });
            var reply = await c.ReceiveAsync(timeout.Token);
            if (reply?.Type != MsgType.Welcome)
            {
                c.Dispose();
                ConnectError.Text = reply?.Text ?? "Le serveur a refusé la connexion.";
                return;
            }

            conn = c;
            myName = reply.Name ?? name;
            settings.Name = name;
            if (hosted is null) { settings.Host = host; }
            settings.Port = port;
            settings.Save();

            ShowGame(host, port);
            netCts = new CancellationTokenSource();
            _ = ReceiveLoopAsync(c, netCts.Token);
        }
        catch (OperationCanceledException)
        {
            ConnectError.Text = $"Pas de réponse de {host}:{port}.";
        }
        catch (SocketException)
        {
            ConnectError.Text = $"Impossible de joindre {host}:{port}. Le serveur est-il lancé ?";
        }
        catch (Exception ex)
        {
            ConnectError.Text = ex.Message;
        }
        finally
        {
            SetBusy(false);
        }
    }

    void SetBusy(bool busy)
    {
        JoinButton.IsEnabled = HostButton.IsEnabled = !busy;
        JoinButton.Content = busy ? "Connexion…" : "Rejoindre la partie";
    }

    async Task ReceiveLoopAsync(Connection c, CancellationToken ct)
    {
        string? reason = null;
        try
        {
            while (await c.ReceiveAsync(ct) is { } msg) Apply(msg);
            reason = "Le serveur a fermé la partie.";
        }
        catch (OperationCanceledException) { }
        catch (Exception) { reason = "Connexion perdue avec le serveur."; }

        if (conn == c) Disconnect(reason);
    }

    void Disconnect(string? reason)
    {
        netCts?.Cancel();
        netCts = null;
        conn?.Dispose();
        conn = null;
        hosted?.Dispose();
        hosted = null;
        state = null;
        nextRoundAt = null;

        ChatPanel.Children.Clear();
        scene.SetState(0, GameStatus.Playing);
        GameView.Visibility = Visibility.Collapsed;
        ConnectView.Visibility = Visibility.Visible;
        ConnectError.Text = reason ?? "";
    }

    void Leave_Click(object sender, RoutedEventArgs e) => Disconnect(null);

    void ShowGame(string host, int port)
    {
        ConnectView.Visibility = Visibility.Collapsed;
        GameView.Visibility = Visibility.Visible;

        if (hosted is not null)
        {
            var ips = NetUtil.LocalAddresses();
            ServerInfo.Text = ips.Count > 0
                ? $"Tu héberges la partie. Tes amis rejoignent avec :\n{string.Join("\n", ips.Select(ip => $"{ip}  (port {port})"))}"
                : $"Tu héberges la partie sur le port {port}.";
        }
        else
        {
            ServerInfo.Text = $"Connecté à {host}:{port}";
        }

        AddInfo($"Bienvenue {myName} ! Tape une lettre pour jouer.", "round");
        ViewHost.Focus();
    }

    // ===================== Messages du serveur =====================

    void Apply(Msg msg)
    {
        switch (msg.Type)
        {
            case MsgType.State: ApplyState(msg); break;
            case MsgType.Chat: AddChat(msg.Name ?? "?", msg.Text ?? ""); break;
            case MsgType.Info: AddInfo(msg.Text ?? "", msg.Kind ?? ""); break;
            case MsgType.Error: AddInfo(msg.Text ?? "", "bad"); break;
        }
    }

    void ApplyState(Msg s)
    {
        state = s;
        bool playing = s.Status == GameStatus.Playing;
        string correct = s.Correct ?? "", wrong = s.Wrong ?? "";

        RoundText.Text = $"Manche {s.Round}";
        CategoryRun.Text = s.Category ?? "";
        int left = Math.Max(0, s.MaxErrors - s.Errors);
        LivesText.Text = string.Concat(Enumerable.Repeat("♥ ", left)) + string.Concat(Enumerable.Repeat("♡ ", s.Errors));

        RenderWord(s);
        RenderPlayers(s.Players ?? []);

        foreach (var (c, b) in keys)
        {
            bool ok = correct.Contains(c), ko = wrong.Contains(c);
            b.Background = ok ? new SolidColorBrush(Color.FromRgb(35, 130, 88))
                         : ko ? new SolidColorBrush(Color.FromRgb(70, 32, 44))
                         : B("RaisedBrush");
            b.Foreground = ko ? new SolidColorBrush(Color.FromRgb(255, 140, 140)) : Brushes.White;
            b.IsHitTestVisible = playing && !ok && !ko;
            b.Opacity = ko ? 0.6 : playing || ok ? 1 : 0.5;
        }
        WordGuessBox.IsEnabled = WordGuessButton.IsEnabled = playing;
        if (playing) WordGuessBox.Clear();

        if (playing)
        {
            Banner.Visibility = Visibility.Collapsed;
            nextRoundAt = null;
        }
        else
        {
            bool won = s.Status == GameStatus.Won;
            Banner.Visibility = Visibility.Visible;
            Banner.Background = new SolidColorBrush(won ? Color.FromArgb(235, 28, 135, 88) : Color.FromArgb(235, 190, 55, 70));
            BannerTitle.Text = won ? "Mot trouvé !" : "Pendu !";
            nextRoundAt ??= DateTime.Now.AddSeconds(s.NextRoundIn);
        }

        scene.SetState(s.Errors, s.Status ?? GameStatus.Playing);
    }

    void RenderWord(Msg s)
    {
        WordPanel.Children.Clear();
        var masked = s.Masked ?? "";
        for (int i = 0; i < masked.Length; i++)
        {
            char shown = masked[i];
            bool missed = shown == '_' && s.Word is { } w && i < w.Length;
            if (missed) shown = s.Word![i];
            var color = missed ? B("BadBrush") : s.Status == GameStatus.Won ? B("GoodBrush") : B("TextBrush");

            WordPanel.Children.Add(new Border
            {
                Width = 48,
                Height = 60,
                Margin = new Thickness(4),
                CornerRadius = new CornerRadius(10),
                Background = B("CardBrush"),
                BorderBrush = shown == '_' ? B("CardBorderBrush") : color,
                BorderThickness = new Thickness(0, 0, 0, 3),
                Child = new TextBlock
                {
                    Text = shown == '_' ? "" : shown.ToString(),
                    FontSize = 30,
                    FontWeight = FontWeights.Bold,
                    Foreground = color,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            });
        }
    }

    void RenderPlayers(List<PlayerInfo> players)
    {
        PlayersTitle.Text = $"JOUEURS ({players.Count})";
        PlayersPanel.Children.Clear();
        int rank = 0;
        foreach (var p in players)
        {
            rank++;
            bool me = p.Name == myName;
            bool leader = rank == 1 && p.Score > 0;

            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var rankText = new TextBlock
            {
                Text = leader ? "★" : rank.ToString(),
                FontFamily = new FontFamily("Segoe UI Symbol"),
                Foreground = leader ? B("GoldBrush") : B("MutedBrush"),
                FontWeight = FontWeights.Bold,
            };
            var nameText = new TextBlock
            {
                Text = me ? $"{p.Name} (toi)" : p.Name,
                FontWeight = me ? FontWeights.Bold : FontWeights.Normal,
                Foreground = me ? B("AccentBrush") : B("TextBrush"),
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            var scoreText = new TextBlock { Text = $"{p.Score} pts", Foreground = B("GoldBrush"), FontWeight = FontWeights.SemiBold };
            Grid.SetColumn(nameText, 1);
            Grid.SetColumn(scoreText, 2);
            row.Children.Add(rankText);
            row.Children.Add(nameText);
            row.Children.Add(scoreText);

            PlayersPanel.Children.Add(new Border
            {
                Child = row,
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 2, 0, 2),
                CornerRadius = new CornerRadius(8),
                Background = me ? B("RaisedBrush") : Brushes.Transparent,
            });
        }
    }

    // ===================== Discussion / journal =====================

    void AddChat(string name, string text)
    {
        var tb = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 3) };
        tb.Inlines.Add(new Run(name + "  ") { FontWeight = FontWeights.Bold, Foreground = name == myName ? B("AccentBrush") : B("GoldBrush") });
        tb.Inlines.Add(new Run(text));
        AddLine(tb);
    }

    void AddInfo(string text, string kind)
    {
        var color = kind switch
        {
            "good" => B("GoodBrush"),
            "bad" or "lose" => B("BadBrush"),
            "win" => B("GoldBrush"),
            _ => B("MutedBrush"),
        };
        AddLine(new TextBlock
        {
            Text = text,
            Foreground = color,
            FontSize = 12.5,
            FontStyle = kind is "join" or "leave" or "round" ? FontStyles.Italic : FontStyles.Normal,
            FontWeight = kind is "win" or "lose" ? FontWeights.SemiBold : FontWeights.Normal,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 3, 0, 3),
        });
    }

    void AddLine(UIElement line)
    {
        ChatPanel.Children.Add(line);
        while (ChatPanel.Children.Count > 200) ChatPanel.Children.RemoveAt(0);
        ChatScroll.ScrollToEnd();
    }

    void SendChat()
    {
        var text = ChatBox.Text.Trim();
        if (text.Length == 0 || conn is null) return;
        conn.Send(new Msg { Type = MsgType.Chat, Text = text });
        ChatBox.Clear();
    }

    void SendChat_Click(object sender, RoutedEventArgs e) => SendChat();

    void ChatBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) SendChat();
        else if (e.Key == Key.Escape) ViewHost.Focus();
    }

    // ===================== Jouer =====================

    void BuildKeyboard()
    {
        for (char c = 'A'; c <= 'Z'; c++)
        {
            char letter = c;
            var b = new Button { Content = letter.ToString(), Style = (Style)FindResource("KeyBtn") };
            b.Click += (_, _) => Guess(letter);
            keys[letter] = b;
            KeyboardPanel.Children.Add(b);
        }
    }

    void Guess(char c)
    {
        if (conn is null || state?.Status != GameStatus.Playing) return;
        if ((state.Correct ?? "").Contains(c) || (state.Wrong ?? "").Contains(c)) return;
        conn.Send(new Msg { Type = MsgType.Guess, Text = c.ToString() });
    }

    void SendWordGuess()
    {
        var w = WordGuessBox.Text.Trim();
        if (w.Length == 0 || conn is null || state?.Status != GameStatus.Playing) return;
        conn.Send(new Msg { Type = MsgType.GuessWord, Text = w });
        WordGuessBox.Clear();
        ViewHost.Focus();
    }

    void WordGuess_Click(object sender, RoutedEventArgs e) => SendWordGuess();

    void WordGuessBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) SendWordGuess();
        else if (e.Key == Key.Escape) ViewHost.Focus();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || conn is null || e.OriginalSource is TextBox) return;
        if (e.Key >= Key.A && e.Key <= Key.Z)
        {
            Guess((char)('A' + (e.Key - Key.A)));
            e.Handled = true;
        }
    }

    // ===================== Vue 3D =====================

    void OnFrame(object? sender, EventArgs e)
    {
        var t = ((RenderingEventArgs)e).RenderingTime.TotalSeconds;
        if (Viewport.ActualHeight > 0) scene.Aspect = Viewport.ActualWidth / Viewport.ActualHeight;
        scene.Update(t, dragFrom is not null);

        if (nextRoundAt is { } at && state is not null)
        {
            int secs = Math.Max(0, (int)Math.Ceiling((at - DateTime.Now).TotalSeconds));
            var prefix = state.Status == GameStatus.Lost ? $"Le mot était {state.Word} • " : "";
            BannerSub.Text = $"{prefix}Nouvelle manche dans {secs} s";
        }
    }

    void View_MouseDown(object sender, MouseButtonEventArgs e)
    {
        ViewHost.Focus();
        dragFrom = e.GetPosition(ViewHost);
        ViewHost.CaptureMouse();
    }

    void View_MouseMove(object sender, MouseEventArgs e)
    {
        if (dragFrom is not { } from) return;
        var p = e.GetPosition(ViewHost);
        scene.Yaw -= (p.X - from.X) * 0.01;
        scene.Pitch = Math.Clamp(scene.Pitch + (p.Y - from.Y) * 0.006, -0.1, 1.2);
        dragFrom = p;
    }

    void View_MouseUp(object sender, MouseButtonEventArgs e)
    {
        dragFrom = null;
        ViewHost.ReleaseMouseCapture();
    }

    void View_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        scene.Distance = Math.Clamp(scene.Distance - e.Delta / 240.0, 6, 18);
    }
}
