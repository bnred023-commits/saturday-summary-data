using System.Text;

namespace SaturdaySummaryEngine.Services;

/// <summary>
/// Writes structured status messages to both Console and a persistent run_log.txt file.
/// </summary>
public sealed class RunLogger : IDisposable
{
    private readonly StreamWriter _writer;
    private readonly TimeZoneInfo _timeZone;
    private readonly object _lock = new();

    public string LogPath { get; }

    public RunLogger(string logPath, TimeZoneInfo timeZone)
    {
        LogPath = Path.GetFullPath(logPath);
        _timeZone = timeZone;

        var dir = Path.GetDirectoryName(LogPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        _writer = new StreamWriter(LogPath, append: true, encoding: new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
        {
            AutoFlush = true
        };
    }

    public void Info(string message) => Write("INFO", message, ConsoleColor.Gray);
    public void Ok(string message) => Write("OK", message, ConsoleColor.Green);
    public void Skip(string message) => Write("SKIP", message, ConsoleColor.Yellow);
    public void Warn(string message) => Write("WARN", message, ConsoleColor.DarkYellow);
    public void Db(string message) => Write("DB", message, ConsoleColor.Cyan);
    public void Done(string message) => Write("DONE", message, ConsoleColor.Green);

    private void Write(string level, string message, ConsoleColor color)
    {
        var now = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, _timeZone);
        var fileLine = $"[{now:yyyy-MM-dd HH:mm:ss}] [{level,-4}] {message}";
        var consoleLine = $"[{now:HH:mm:ss}] [{level,-4}] {message}";

        lock (_lock)
        {
            _writer.WriteLine(fileLine);

            var prevColor = Console.ForegroundColor;
            Console.ForegroundColor = color;
            Console.WriteLine(consoleLine);
            Console.ForegroundColor = prevColor;
        }
    }

    public void Dispose()
    {
        _writer.Dispose();
    }
}
