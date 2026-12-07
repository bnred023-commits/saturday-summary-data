using System.Globalization;
using System.Text.Json;
using SaturdaySummaryEngine.Models;
using SaturdaySummaryEngine.Services;

// 1. Load config.json (production) or fall back to config.example.json (local demo)
var configPath = File.Exists("config.json") ? "config.json" : "config.example.json";
if (!File.Exists(configPath))
{
    Console.Error.WriteLine("Error: Neither config.json nor config.example.json was found.");
    return 1;
}

var configJson = await File.ReadAllTextAsync(configPath);
var config = JsonSerializer.Deserialize<AppConfig>(configJson, new JsonSerializerOptions
{
    PropertyNameCaseInsensitive = true
}) ?? throw new InvalidOperationException($"Failed to parse {configPath}.");

// 2. Resolve Thailand timezone (works on both Windows and Linux/macOS)
var timeZone = ResolveTimeZone(config.TimeZoneId);
var runTime = ParseOptionalDateArg(args) ?? TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, timeZone);

// 3. Run file consolidation engine + optional idempotent SQL Server import
using var logger = new RunLogger(config.LogPath, timeZone);
logger.Info($"Loaded config: {configPath}");

var engine = new SummaryEngine(config, logger);
var result = engine.Run(runTime);

var importer = new DatabaseImporter(config.Sql, logger);
await importer.ImportAsync(result.MasterFiles);

logger.Info($"Persistent log saved to: {logger.LogPath}");
return 0;

static TimeZoneInfo ResolveTimeZone(string timeZoneId)
{
    try
    {
        return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
    }
    catch (TimeZoneNotFoundException)
    {
        return TimeZoneInfo.FindSystemTimeZoneById("SE Asia Standard Time");
    }
}

static DateTime? ParseOptionalDateArg(string[] args)
{
    for (var i = 0; i < args.Length - 1; i++)
    {
        if (args[i].Equals("--date", StringComparison.OrdinalIgnoreCase) &&
            DateTime.TryParseExact(args[i + 1], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return parsed;
        }
    }

    return null;
}
