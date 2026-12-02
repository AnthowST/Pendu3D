using System.IO;
using System.Text.Json;

namespace Pendu3D.Client;

/// <summary>Derniers pseudo / serveur utilisés, gardés dans %AppData%\Pendu3D.</summary>
sealed class Settings
{
    public string Name { get; set; } = Environment.UserName;
    public string Host { get; set; } = "127.0.0.1";
    public int Port { get; set; } = Shared.GameServer.DefaultPort;

    static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Pendu3D", "settings.json");

    public static Settings Load()
    {
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new(); }
        catch { return new(); }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
        }
        catch
        {
            // Pas grave si on ne peut pas sauvegarder.
        }
    }
}
