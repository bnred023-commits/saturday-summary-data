using System.Data;
using Microsoft.Data.SqlClient;
using SaturdaySummaryEngine.Models;

namespace SaturdaySummaryEngine.Services;

/// <summary>
/// Imports consolidated daily master CSVs into SQL Server (MSSQL) using an
/// idempotent NOT EXISTS check on (LogDate, LogTime, UnitID) so re-runs never
/// create duplicate records.
/// </summary>
public sealed class DatabaseImporter
{
    private readonly SqlConfig _sqlConfig;
    private readonly RunLogger _logger;

    public DatabaseImporter(SqlConfig sqlConfig, RunLogger logger)
    {
        _sqlConfig = sqlConfig;
        _logger = logger;
    }

    public async Task ImportAsync(IReadOnlyList<MasterFileEntry> masterFiles, CancellationToken cancellationToken = default)
    {
        if (!_sqlConfig.Enabled)
        {
            _logger.Db("SQL Server import is disabled in config (demo mode) — skipping DB upsert.");
            return;
        }

        if (string.IsNullOrWhiteSpace(_sqlConfig.ConnectionString))
        {
            _logger.Warn("SQL Server import is enabled, but ConnectionString is empty — skipping.");
            return;
        }

        // Validate table name to keep dynamic SQL identifier safe
        if (!System.Text.RegularExpressions.Regex.IsMatch(_sqlConfig.TableName, @"^[A-Za-z_][A-Za-z0-9_]*$"))
        {
            throw new InvalidOperationException($"Invalid SQL table name in config: {_sqlConfig.TableName}");
        }

        var upsertSql = $@"
IF NOT EXISTS (
    SELECT 1
    FROM [dbo].[{_sqlConfig.TableName}]
    WHERE LogDate = @LogDate
      AND LogTime = @LogTime
      AND UnitID  = @UnitID
)
BEGIN
    INSERT INTO [dbo].[{_sqlConfig.TableName}]
        (LogDate, LogTime, ModelCode, Belt, JigNo, UnitID, StationID, TestStatus, MetricA, MetricB, Result)
    VALUES
        (@LogDate, @LogTime, @ModelCode, @Belt, @JigNo, @UnitID, @StationID, @TestStatus, @MetricA, @MetricB, @Result);
END";

        await using var conn = new SqlConnection(_sqlConfig.ConnectionString);
        await conn.OpenAsync(cancellationToken);

        foreach (var entry in masterFiles)
        {
            if (!File.Exists(entry.CsvPath))
                continue;

            var inserted = 0;
            var duplicatesSkipped = 0;

            await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(cancellationToken);
            try
            {
                await using var cmd = new SqlCommand(upsertSql, conn, tx);
                cmd.Parameters.Add("@LogDate", SqlDbType.VarChar, 16);
                cmd.Parameters.Add("@LogTime", SqlDbType.VarChar, 16);
                cmd.Parameters.Add("@ModelCode", SqlDbType.VarChar, 32);
                cmd.Parameters.Add("@Belt", SqlDbType.VarChar, 16);
                cmd.Parameters.Add("@JigNo", SqlDbType.VarChar, 16);
                cmd.Parameters.Add("@UnitID", SqlDbType.VarChar, 64);
                cmd.Parameters.Add("@StationID", SqlDbType.VarChar, 32);
                cmd.Parameters.Add("@TestStatus", SqlDbType.VarChar, 16);
                cmd.Parameters.Add("@MetricA", SqlDbType.VarChar, 32);
                cmd.Parameters.Add("@MetricB", SqlDbType.VarChar, 32);
                cmd.Parameters.Add("@Result", SqlDbType.VarChar, 16);

                foreach (var line in File.ReadLines(entry.CsvPath).Skip(1))
                {
                    if (string.IsNullOrWhiteSpace(line))
                        continue;

                    var cols = line.Split(',');
                    if (cols.Length < 11)
                        continue;

                    cmd.Parameters["@LogDate"].Value = cols[0].Trim();
                    cmd.Parameters["@LogTime"].Value = cols[1].Trim();
                    cmd.Parameters["@ModelCode"].Value = cols[2].Trim();
                    cmd.Parameters["@Belt"].Value = cols[3].Trim();
                    cmd.Parameters["@JigNo"].Value = cols[4].Trim();
                    cmd.Parameters["@UnitID"].Value = cols[5].Trim();
                    cmd.Parameters["@StationID"].Value = cols[6].Trim();
                    cmd.Parameters["@TestStatus"].Value = cols[7].Trim();
                    cmd.Parameters["@MetricA"].Value = cols[8].Trim();
                    cmd.Parameters["@MetricB"].Value = cols[9].Trim();
                    cmd.Parameters["@Result"].Value = cols[10].Trim();

                    var affected = await cmd.ExecuteNonQueryAsync(cancellationToken);
                    if (affected > 0) inserted++;
                    else duplicatesSkipped++;
                }

                await tx.CommitAsync(cancellationToken);
                _logger.Db($"{entry.ModelName} -> Inserted={inserted}, DuplicatesSkipped={duplicatesSkipped}");
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync(cancellationToken);
                _logger.Warn($"SQL import rolled back for {entry.ModelName}: {ex.Message}");
            }
        }
    }
}
