using System.Text;
using SaturdaySummaryEngine.Models;

namespace SaturdaySummaryEngine.Services;

public sealed record MasterFileEntry(string ModelName, string CsvPath);

public sealed class RunSummary
{
    public int ModelsProcessed { get; set; }
    public int BeltsProcessed { get; set; }
    public int JigsConfigured { get; set; }
    public int JigsOnline { get; set; }
    public int JigsOffline { get; set; }
    public int FilesMerged { get; set; }
    public int FilesSkipped { get; set; }
    public int DataRowsWritten { get; set; }
    public int OutputFilesCreated { get; set; }
    public List<MasterFileEntry> MasterFiles { get; } = [];
}

/// <summary>
/// Consolidates monthly inspection CSVs from configured NAS folders into
/// per-belt and daily model-master CSV/TXT summaries using streaming I/O
/// and atomic (.tmp -> move) writes.
/// </summary>
public sealed class SummaryEngine
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private readonly AppConfig _config;
    private readonly RunLogger _logger;
    private readonly string _headerLine;

    public SummaryEngine(AppConfig config, RunLogger logger)
    {
        _config = config;
        _logger = logger;
        _headerLine = string.Join(",", config.HeaderColumns);
    }

    public RunSummary Run(DateTime runTime)
    {
        var summary = new RunSummary();
        var monthPrefix = runTime.ToString("yyyyMM");
        var dateStamp = runTime.ToString("yyyyMMdd");

        _logger.Info($"Starting summary run | Date={dateStamp} | MonthFilter={monthPrefix}*.csv | Exclude=*{_config.ExcludeSuffix}");
        _logger.Info($"NAS Root    : {Path.GetFullPath(_config.NasRoot)}");
        _logger.Info($"Output Root : {Path.GetFullPath(_config.OutputRoot)}");

        foreach (var model in _config.Models)
        {
            summary.ModelsProcessed++;
            var modelOutputDir = Path.Combine(_config.OutputRoot, model.Name, model.ProcessFolder);
            Directory.CreateDirectory(modelOutputDir);

            var todayBeltCsvs = new List<string>();

            foreach (var belt in model.Belts)
            {
                summary.BeltsProcessed++;
                var beltCsvPath = ProcessBelt(model, belt, modelOutputDir, monthPrefix, dateStamp, summary);
                todayBeltCsvs.Add(beltCsvPath);
            }

            // Merge ONLY today's generated per-belt files into the daily model master
            var masterCsvPath = BuildModelMaster(model, modelOutputDir, dateStamp, todayBeltCsvs, summary);
            summary.MasterFiles.Add(new MasterFileEntry(model.Name, masterCsvPath));
        }

        _logger.Done(
            $"Run complete | Models={summary.ModelsProcessed} | Belts={summary.BeltsProcessed} | " +
            $"JIGs={summary.JigsOnline}/{summary.JigsConfigured} online | " +
            $"Merged={summary.FilesMerged} | Skipped={summary.FilesSkipped} | " +
            $"Rows={summary.DataRowsWritten} | Outputs={summary.OutputFilesCreated} files");

        return summary;
    }

    private string ProcessBelt(
        ModelConfig model,
        BeltConfig belt,
        string modelOutputDir,
        string monthPrefix,
        string dateStamp,
        RunSummary summary)
    {
        var beltOutputDir = Path.Combine(modelOutputDir, belt.BeltName);
        Directory.CreateDirectory(beltOutputDir);

        var baseName = $"{model.OutputPrefix}_{belt.BeltName}_{dateStamp}";
        var finalCsv = Path.Combine(beltOutputDir, $"{baseName}.csv");
        var tempCsv = $"{finalCsv}.tmp";
        var finalTxt = Path.Combine(beltOutputDir, $"{baseName}.txt");

        var beltRows = 0;

        // Write to a temporary file first so a crash/disconnect never leaves a partial CSV behind
        using (var writer = new StreamWriter(tempCsv, append: false, encoding: Utf8NoBom))
        {
            writer.WriteLine(_headerLine);

            foreach (var jigNo in belt.Jigs)
            {
                summary.JigsConfigured++;
                var jigFolder = Path.Combine(_config.NasRoot, belt.BeltName, model.ProcessFolder, $"JIG{jigNo}", model.ProgramCode);

                if (!Directory.Exists(jigFolder))
                {
                    summary.JigsOffline++;
                    _logger.Warn($"Missing/offline JIG folder (continuing): {model.Name}/{belt.BeltName}/JIG{jigNo}");
                    continue;
                }

                summary.JigsOnline++;

                IEnumerable<string> matchingFiles;
                try
                {
                    matchingFiles = Directory.EnumerateFiles(jigFolder, $"{monthPrefix}*.csv", SearchOption.AllDirectories)
                                             .OrderBy(p => p, StringComparer.OrdinalIgnoreCase);
                }
                catch (Exception ex)
                {
                    _logger.Warn($"Cannot enumerate {model.Name}/{belt.BeltName}/JIG{jigNo}: {ex.Message}");
                    continue;
                }

                foreach (var csvFile in matchingFiles)
                {
                    var fileName = Path.GetFileName(csvFile);

                    // Skip test files BEFORE opening or reading them
                    if (!string.IsNullOrEmpty(_config.ExcludeSuffix) &&
                        fileName.EndsWith(_config.ExcludeSuffix, StringComparison.OrdinalIgnoreCase))
                    {
                        summary.FilesSkipped++;
                        _logger.Skip($"Excluded test file: {belt.BeltName}/JIG{jigNo}/{fileName}");
                        continue;
                    }

                    try
                    {
                        var fileRows = 0;
                        foreach (var line in File.ReadLines(csvFile).Skip(1))
                        {
                            if (string.IsNullOrWhiteSpace(line))
                                continue;

                            writer.WriteLine(line.TrimEnd('\r', '\n'));
                            fileRows++;
                        }

                        beltRows += fileRows;
                        summary.DataRowsWritten += fileRows;
                        summary.FilesMerged++;
                    }
                    catch (Exception ex)
                    {
                        _logger.Warn($"Failed reading {belt.BeltName}/JIG{jigNo}/{fileName}: {ex.Message}");
                    }
                }
            }
        }

        // Atomic swap: .tmp -> .csv, then overwrite-safe .txt copy (never appends duplicates)
        File.Move(tempCsv, finalCsv, overwrite: true);
        File.Copy(finalCsv, finalTxt, overwrite: true);
        summary.OutputFilesCreated += 2;

        _logger.Ok($"{model.Name} / {belt.BeltName,-6} -> {baseName}.csv + .txt ({beltRows} rows)");
        return finalCsv;
    }

    private string BuildModelMaster(
        ModelConfig model,
        string modelOutputDir,
        string dateStamp,
        IReadOnlyList<string> todayBeltCsvs,
        RunSummary summary)
    {
        var baseName = $"{model.OutputPrefix}_ALL_{dateStamp}";
        var finalCsv = Path.Combine(modelOutputDir, $"{baseName}.csv");
        var tempCsv = $"{finalCsv}.tmp";
        var finalTxt = Path.Combine(modelOutputDir, $"{baseName}.txt");

        var masterRows = 0;

        using (var writer = new StreamWriter(tempCsv, append: false, encoding: Utf8NoBom))
        {
            writer.WriteLine(_headerLine);

            foreach (var beltCsv in todayBeltCsvs)
            {
                if (!File.Exists(beltCsv))
                    continue;

                foreach (var line in File.ReadLines(beltCsv).Skip(1))
                {
                    if (string.IsNullOrWhiteSpace(line))
                        continue;

                    writer.WriteLine(line.TrimEnd('\r', '\n'));
                    masterRows++;
                }
            }
        }

        File.Move(tempCsv, finalCsv, overwrite: true);
        File.Copy(finalCsv, finalTxt, overwrite: true);
        summary.OutputFilesCreated += 2;

        _logger.Ok($"{model.Name} MASTER -> {baseName}.csv + .txt ({masterRows} total rows from {todayBeltCsvs.Count} belt(s))");
        return finalCsv;
    }
}
