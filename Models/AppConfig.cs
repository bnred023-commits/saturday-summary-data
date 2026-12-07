using System.Text.Json.Serialization;

namespace SaturdaySummaryEngine.Models;

public sealed class AppConfig
{
    public string NasRoot { get; set; } = "./sample-data/nas";
    public string OutputRoot { get; set; } = "./output/Center";
    public string LogPath { get; set; } = "./output/Center/logs/run_log.txt";
    public string TimeZoneId { get; set; } = "Asia/Bangkok";
    public string ExcludeSuffix { get; set; } = "_test.csv";
    public List<string> HeaderColumns { get; set; } = [];
    public List<ModelConfig> Models { get; set; } = [];
    public SqlConfig Sql { get; set; } = new();
}

public sealed class ModelConfig
{
    public string Name { get; set; } = string.Empty;
    public string ProcessFolder { get; set; } = "Final_QC";
    public string OutputPrefix { get; set; } = "summary_QC";
    public string ProgramCode { get; set; } = "PROG-A01";
    public List<BeltConfig> Belts { get; set; } = [];
}

public sealed class BeltConfig
{
    public string BeltName { get; set; } = string.Empty;
    public List<int> Jigs { get; set; } = [];

    [JsonIgnore]
    public int JigCount => Jigs.Count;
}

public sealed class SqlConfig
{
    public bool Enabled { get; set; } = false;
    public string ConnectionString { get; set; } = string.Empty;
    public string TableName { get; set; } = "InspectionLogs";
}
