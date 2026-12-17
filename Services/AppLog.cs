using System.IO;

namespace CamCast.Services;

/// <summary>Writes log lines to the UI and to %APPDATA%\CamCast\camcast.log.</summary>
internal static class AppLog
{
    private static readonly object Gate = new();

    public static event Action<string>? LineAdded;

    /// <summary>
    /// Puffer der letzten Zeilen: Allows the UI to catch up on lines that were
    /// written before the first window subscribed (e.g. the startup line).
    /// </summary>
    private static readonly List<string> Recent = new();
    private const int RecentCapacity = 500;

    public static IReadOnlyList<string> RecentLines
    {
        get { lock (Gate) return Recent.ToList(); }
    }

    public static string LogFile { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "CamCast",
        "camcast.log");

    /// <summary>
    /// Versionsnummer der laufenden App (aus &lt;Version&gt; in der csproj,
    /// z. B. "1.0.0"). Wird beim Start ins Protokoll geschrieben, damit sich
    /// Logeinträge einer bestimmten Build-Zuordnen lassen.
    /// </summary>
    public static string AppVersion { get; } =
        typeof(AppLog).Assembly.GetName().Version?.ToString(3) ?? "unbekannt";

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);
    public static void Error(string message) => Write("FEHLER", message);

    private static void Write(string level, string message)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}";

        lock (Gate)
        {
            Recent.Add(line);
            if (Recent.Count > RecentCapacity)
                Recent.RemoveAt(0);
        }

        try { LineAdded?.Invoke(line); } catch { /* ignore */ }

        try
        {
            lock (Gate)
            {
                System.IO.Directory.CreateDirectory(Path.GetDirectoryName(LogFile)!);

                var info = new FileInfo(LogFile);
                if (info.Exists && info.Length > 2_000_000)
                    File.Delete(LogFile);

                File.AppendAllText(LogFile, line + Environment.NewLine);
            }
        }
        catch
        {
            // logging must never break the app
        }
    }
}
