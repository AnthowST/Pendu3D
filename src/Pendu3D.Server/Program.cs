using Pendu3D.Shared;

// Serveur dédié : dotnet run --project src/Pendu3D.Server [port]
Console.OutputEncoding = System.Text.Encoding.UTF8;
int port = args.Length > 0 && int.TryParse(args[0], out var p) ? p : GameServer.DefaultPort;

using var server = new GameServer(port);
server.Log += m => Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] {m}");

try
{
    server.Start();
}
catch (System.Net.Sockets.SocketException ex)
{
    Console.WriteLine($"Impossible d'écouter sur le port {port} : {ex.Message}");
    return 1;
}

Console.WriteLine("Les joueurs peuvent se connecter avec :");
Console.WriteLine($"  127.0.0.1:{port}   (sur ce PC)");
foreach (var ip in NetUtil.LocalAddresses())
    Console.WriteLine($"  {ip}:{port}");
Console.WriteLine("Ctrl+C pour arrêter.");

var stop = new TaskCompletionSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.TrySetResult(); };
await stop.Task;
Console.WriteLine("Arrêt du serveur.");
return 0;
