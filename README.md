# Saturday Summary Engine

A lightweight C# (.NET) console tool built to automate factory inspection log collection across **2 product models, 10 conveyor belts, and 58 inspection computers (JIGs)** on a local NAS — generating **24 daily CSV/TXT summary files** and optionally upserting records into **SQL Server (MSSQL)**.

> **Interactive visual story:** Read the full before-and-after walkthrough on my portfolio:  
> [Goodbye, Saturday Routine — Factory Stories](https://bnred023-commits.github.io/katie_/stories/goodbye-saturday-routine)

*(Note: All model names, folder paths, column headers, and sample CSV data in this repository are anonymized for public sharing.)*

---

## Why I Built This

Previously, collecting inspection logs meant walking the factory floor with a USB flash drive — plugging into 58 computers one by one and merging CSVs manually for ~4 hours every working Saturday (~8 hours/month).

This tool runs automatically via **Windows Task Scheduler at 07:00 a.m.** (in the quiet gap between the 05:20 night shift and 08:00 morning shift) and replaces the entire manual routine.

---

## Key Engineering Highlights

- **Config-Driven Topology (`config.example.json`):** Models, belts, JIG lists, NAS paths, and exclusion rules live outside the compiled binary — adding a new station requires zero code changes.
- **Pre-Read Filtering:** Scans `yyyyMM*.csv` and skips `*_test.csv` diagnostic files *before* opening them.
- **Low-Memory Streaming I/O:** Uses `StreamWriter` + `File.ReadLines().Skip(1)` instead of loading entire files into RAM or appending line-by-line.
- **Resilient Scanning + Persistent Logs:** Checks `Directory.Exists()` and isolates per-JIG/per-file errors with `try/catch` while recording every run to `logs/run_log.txt`.
- **Atomic Writes & Clean Daily Masters:** Writes to `.tmp` first then swaps via `File.Move(..., overwrite: true)`, generates overwrite-safe `.txt` mirrors, and merges **only today's** per-belt files into each model's master summary.
- **Idempotent SQL Server Import (`Services/DatabaseImporter.cs`):** Uses parameterized `NOT EXISTS` inserts on `(LogDate, LogTime, UnitID)` backed by a unique index (`sql/schema.sql`), so re-running never creates duplicate rows.

---

## System Flow

```mermaid
flowchart LR
    T["Windows Task Scheduler<br/>07:00 a.m. (Between Shifts)"] --> CFG["Load config.json<br/>2 Models · 10 Belts · 58 PCs"]
    CFG --> SCAN["Scan NAS Folders<br/>YYYYMM*.csv"]
    SCAN --> FILT{"Ends with<br/>_test.csv?"}
    FILT -- "Yes" --> SKIP["Skip Before Read<br/>[SKIP] logged"]
    FILT -- "No" --> STREAM["Stream Read/Write<br/>Skip Header & Blank Lines"]
    STREAM --> ATOM["Atomic Write (.tmp -> Move)<br/>24 CSV + TXT Outputs"]
    ATOM --> LOG["Persistent Log<br/>Center/logs/run_log.txt"]
    ATOM --> DB["SQL Server (MSSQL)<br/>Idempotent NOT EXISTS Upsert"]
```

---

## Project Structure

```text
saturday-summary-data/
├─ Models/
│  └─ AppConfig.cs           # Strongly typed config schema
├─ Services/
│  ├─ RunLogger.cs           # Dual Console + run_log.txt logger (Asia/Bangkok time)
│  ├─ SummaryEngine.cs       # Streaming CSV consolidator + atomic .tmp -> move
│  └─ DatabaseImporter.cs    # Optional idempotent MSSQL importer
├─ sql/
│  └─ schema.sql             # InspectionLogs table + deduplication unique index
├─ sample-data/              # Synthetic NAS folder tree for instant local demo
├─ config.example.json       # Demo configuration (SQL disabled by default)
└─ Program.cs                # Entry point + CLI --date support
```

---

## Quick Start (Local Demo)

Requires [.NET 8 SDK](https://dotnet.microsoft.com/download) or newer.

```bash
# Run against the bundled sample-data/ for 2026-01-10
dotnet run -- --date 20260110
```

### Sample Console Output

```text
[07:00:00] [INFO] Loaded config: config.example.json
[07:00:00] [INFO] Starting summary run | Date=20260110 | MonthFilter=202601*.csv | Exclude=*_test.csv
[07:00:00] [SKIP] Excluded test file: BELT4/JIG1/20260110_test.csv
[07:00:00] [WARN] Missing/offline JIG folder (continuing): ModelAlpha/BELT4/JIG3
[07:00:00] [OK  ] ModelAlpha / BELT4  -> summary_QC_BELT4_20260110.csv + .txt (5 rows)
[07:00:00] [OK  ] ModelAlpha / BELT6  -> summary_QC_BELT6_20260110.csv + .txt (2 rows)
[07:00:00] [OK  ] ModelAlpha MASTER -> summary_QC_ALL_20260110.csv + .txt (7 total rows from 9 belt(s))
[07:00:00] [OK  ] ModelBeta / BELT3  -> summary_QC_BELT3_20260110.csv + .txt (4 rows)
[07:00:00] [OK  ] ModelBeta MASTER -> summary_QC_ALL_20260110.csv + .txt (4 total rows from 1 belt(s))
[07:00:00] [DONE] Run complete | Models=2 | Belts=10 | JIGs=5/58 online | Merged=5 | Skipped=1 | Rows=11 | Outputs=24 files
[07:00:00] [DB  ] SQL Server import is disabled in config (demo mode) — skipping DB upsert.
```

Running the demo will:
1. Scan the configured 2 models / 10 belts / 58 JIG topology against `./sample-data/nas`.
2. Skip `BELT4/JIG1/20260110_test.csv` before reading.
3. Log missing/offline JIG folders cleanly without crashing.
4. Generate **24 output files** (`ModelAlpha`: 9 belts + 1 master × `.csv/.txt` = 20 files; `ModelBeta`: 1 belt + 1 master × `.csv/.txt` = 4 files) under `./output/Center/`.
5. Write a full execution trace to `./output/Center/logs/run_log.txt`.

### Enabling SQL Server (Production)

1. Run `sql/schema.sql` against your SQL Server database.
2. Copy `config.example.json` to `config.json` (git-ignored).
3. Update `NasRoot`, `OutputRoot`, set `"Sql.Enabled": true`, and provide your connection string.
4. Schedule `SaturdaySummaryEngine.exe` daily at `07:00` via Windows Task Scheduler.

---

## License

Released under the [MIT License](LICENSE).

## Author

Built by **Katesudarad Saikate (Katie)** — [Portfolio](https://bnred023-commits.github.io/katie_/)
