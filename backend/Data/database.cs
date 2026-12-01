using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using RocketRP;
using RocketRP.Actors.TAGame;

static class AppPaths
{
    public static string DataDirectory { get; } = ResolveData();

    public static bool HasBundledUi =>
        File.Exists(Path.Combine(AppContext.BaseDirectory, "wwwroot", "index.html"));

    static string ResolveData()
    {
        var beside = Path.Combine(AppContext.BaseDirectory, "Data");
        if (File.Exists(Path.Combine(beside, "bailscale.db")))
            return beside;

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (int i = 0; i < 8 && dir is not null; i++)
        {
            if (File.Exists(Path.Combine(dir.FullName, "backend.csproj")))
                return Path.Combine(dir.FullName, "Data");
            dir = dir.Parent;
        }

        return beside;
    }
}

public static class ReplayDatabase
{
    const long MaxBytes = 64L * 1024 * 1024;

    static readonly object Gate = new();
    static readonly Regex GeneratedName = new("^[0-9A-Fa-f]{32}\\.replay$", RegexOptions.CultureInvariant);
    static readonly JsonSerializerOptions SummaryJson = new(JsonSerializerDefaults.Web);

    static string DataDirectory => AppPaths.DataDirectory;

    static string DbPath => Path.Combine(DataDirectory, "bailscale.db");

    static string StoredDirectory => Path.Combine(DataDirectory, "stored_files");

    public static void Initialize()
    {
        lock (Gate)
        {
            Directory.CreateDirectory(DataDirectory);
            using var db = Open();
            using var setup = db.CreateCommand();
            setup.CommandText = """
                CREATE TABLE IF NOT EXISTS Replays (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Name TEXT NOT NULL,
                    SourceName TEXT NOT NULL,
                    SavedAt TEXT NOT NULL,
                    Length INTEGER NOT NULL,
                    Sha256 TEXT NOT NULL UNIQUE,
                    Data BLOB NOT NULL
                );
                CREATE TABLE IF NOT EXISTS AppState (
                    Key TEXT PRIMARY KEY,
                    Value TEXT NOT NULL
                );
                """;
            setup.ExecuteNonQuery();
            EnsureGroups(db);

            if (State(db, "imported_stored_files") == "1" || !Directory.Exists(StoredDirectory))
            {
                SetState(db, "imported_stored_files", "1");
                BackfillSummaries(db);
                return;
            }

            var failed = false;
            foreach (var file in Directory.EnumerateFiles(StoredDirectory, "*.replay", SearchOption.AllDirectories))
            {
                try
                {
                    SaveCore(File.ReadAllBytes(file), Path.GetFileName(file), File.GetLastWriteTime(file), keepFileName: true);
                }
                catch (Exception ex)
                {
                    failed = true;
                    Console.WriteLine($"Could not import {Path.GetFileName(file)}: {ex.Message}");
                }
            }

            if (!failed)
                SetState(db, "imported_stored_files", "1");

            BackfillSummaries(db);
        }
    }

    public static ReplayLibrary List()
    {
        lock (Gate)
        {
            using var db = Open();
            return new ReplayLibrary(ReadFolders(db), ReadReplays(db));
        }
    }

    public static SaveOutcome SaveFile(string path)
    {
        byte[]? bytes = null;
        for (var attempt = 0; attempt < 10; attempt++)
        {
            try
            {
                using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var memory = new MemoryStream();
                input.CopyTo(memory);
                bytes = memory.ToArray();
                break;
            }
            catch (IOException)
            {
                Thread.Sleep(200);
            }
            catch (UnauthorizedAccessException)
            {
                Thread.Sleep(200);
            }
        }

        if (bytes is null)
            return SaveOutcome.Fail("Could not read " + Path.GetFileName(path));

        return Save(bytes, Path.GetFileName(path), File.GetLastWriteTime(path), keepFileName: false);
    }

    public static SaveOutcome Save(byte[] bytes, string sourceFileName, DateTime savedAt, bool keepFileName)
    {
        lock (Gate)
            return SaveCore(bytes, sourceFileName, savedAt, keepFileName);
    }

    public static bool TryRename(long id, string? requested, out string error)
    {
        var name = CleanName(requested);
        if (name.Length == 0)
        {
            error = "Enter a name.";
            return false;
        }

        lock (Gate)
        {
            using var db = Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = "UPDATE Replays SET Name = $name WHERE Id = $id";
            cmd.Parameters.AddWithValue("$name", name);
            cmd.Parameters.AddWithValue("$id", id);
            if (cmd.ExecuteNonQuery() == 0)
            {
                error = "Replay not found.";
                return false;
            }
        }

        error = "";
        return true;
    }

    public static bool TryDelete(long id)
    {
        lock (Gate)
        {
            using var db = Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = "DELETE FROM Replays WHERE Id = $id";
            cmd.Parameters.AddWithValue("$id", id);
            return cmd.ExecuteNonQuery() > 0;
        }
    }

    public static List<long> IdsInFolder(long folderId)
    {
        lock (Gate)
        {
            using var db = Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = "SELECT Id FROM Replays WHERE FolderId = $id ORDER BY SavedAt, Id";
            cmd.Parameters.AddWithValue("$id", folderId);
            using var reader = cmd.ExecuteReader();
            var ids = new List<long>();
            while (reader.Read())
                ids.Add(reader.GetInt64(0));
            return ids;
        }
    }

    public static bool TryRead(long id, out byte[] data)
    {
        lock (Gate)
        {
            using var db = Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = "SELECT Data FROM Replays WHERE Id = $id";
            cmd.Parameters.AddWithValue("$id", id);
            var value = cmd.ExecuteScalar();
            if (value is byte[] bytes)
            {
                data = bytes;
                return true;
            }

            data = [];
            return false;
        }
    }

    static SaveOutcome SaveCore(byte[] bytes, string sourceFileName, DateTime savedAt, bool keepFileName)
    {
        var source = Path.GetFileName(sourceFileName);
        if (!source.EndsWith(".replay", StringComparison.OrdinalIgnoreCase))
            return SaveOutcome.Fail(source + " is not a .replay file");

        if (bytes.Length == 0)
            return SaveOutcome.Fail(source + " is empty");

        if (bytes.Length > MaxBytes)
            return SaveOutcome.Fail(source + " is too large");

        var hash = Convert.ToHexString(SHA256.HashData(bytes));
        using var db = Open();
        using (var existing = db.CreateCommand())
        {
            existing.CommandText = "SELECT Id, Name, SavedAt, Length, FolderId, Summary FROM Replays WHERE Sha256 = $hash";
            existing.Parameters.AddWithValue("$hash", hash);
            using var reader = existing.ExecuteReader();
            if (reader.Read())
                return new SaveOutcome(SaveKind.Duplicate, ReadReplay(reader), null);
        }

        var fromFile = CleanName(Path.GetFileNameWithoutExtension(source));
        var header = ReadHeader(bytes);
        var name = keepFileName && fromFile.Length > 0 && !GeneratedName.IsMatch(source)
            ? fromFile
            : header.Title.Length > 0
                ? header.Title
                : fromFile.Length > 0 ? fromFile : "replay";

        using var insert = db.CreateCommand();
        insert.CommandText = """
            INSERT INTO Replays (Name, SourceName, SavedAt, Length, Sha256, Data, Summary)
            VALUES ($name, $source, $saved, $length, $hash, $data, $summary);
            """;
        insert.Parameters.AddWithValue("$name", name);
        insert.Parameters.AddWithValue("$source", source);
        insert.Parameters.AddWithValue("$saved", savedAt.ToString("o"));
        insert.Parameters.AddWithValue("$length", bytes.LongLength);
        insert.Parameters.AddWithValue("$hash", hash);
        insert.Parameters.AddWithValue("$summary", JsonSerializer.Serialize(header.Summary, SummaryJson));
        var data = insert.CreateParameter();
        data.ParameterName = "$data";
        data.SqliteType = SqliteType.Blob;
        data.Value = bytes;
        insert.Parameters.Add(data);
        insert.ExecuteNonQuery();

        using var idCmd = db.CreateCommand();
        idCmd.CommandText = "SELECT last_insert_rowid()";
        var id = (long)idCmd.ExecuteScalar()!;
        return new SaveOutcome(SaveKind.Saved, ToReplay(id, name, savedAt, bytes.LongLength, null, header.Summary), null);
    }

    public static bool TryCreateFolder(string? requested, out string error, out ReplayFolder? folder)
    {
        var name = CleanName(requested);
        if (name.Length == 0)
        {
            error = "Enter a folder name.";
            folder = null;
            return false;
        }

        lock (Gate)
        {
            using var db = Open();
            using var existing = db.CreateCommand();
            existing.CommandText = "SELECT Id FROM Folders WHERE Name = $name COLLATE NOCASE";
            existing.Parameters.AddWithValue("$name", name);
            if (existing.ExecuteScalar() is long or int)
            {
                error = "That folder already exists.";
                folder = null;
                return false;
            }

            using var insert = db.CreateCommand();
            insert.CommandText = "INSERT INTO Folders (Name) VALUES ($name)";
            insert.Parameters.AddWithValue("$name", name);
            insert.ExecuteNonQuery();
            using var idCmd = db.CreateCommand();
            idCmd.CommandText = "SELECT last_insert_rowid()";
            var id = (long)idCmd.ExecuteScalar()!;
            folder = new ReplayFolder(id, name);
        }

        error = "";
        return true;
    }

    public static bool TryDeleteFolder(long id, out string error)
    {
        lock (Gate)
        {
            using var db = Open();
            using var used = db.CreateCommand();
            used.CommandText = "SELECT COUNT(*) FROM Replays WHERE FolderId = $id";
            used.Parameters.AddWithValue("$id", id);
            if (Convert.ToInt64(used.ExecuteScalar()) > 0)
            {
                error = "Move the replays out of this folder first.";
                return false;
            }

            using var delete = db.CreateCommand();
            delete.CommandText = "DELETE FROM Folders WHERE Id = $id";
            delete.Parameters.AddWithValue("$id", id);
            if (delete.ExecuteNonQuery() == 0)
            {
                error = "Folder not found.";
                return false;
            }
        }

        error = "";
        return true;
    }

    public static bool TryMove(long replayId, long? folderId, out string error)
    {
        lock (Gate)
        {
            using var db = Open();
            if (folderId is long group)
            {
                using var folder = db.CreateCommand();
                folder.CommandText = "SELECT COUNT(*) FROM Folders WHERE Id = $id";
                folder.Parameters.AddWithValue("$id", group);
                if (Convert.ToInt64(folder.ExecuteScalar()) == 0)
                {
                    error = "Folder not found.";
                    return false;
                }
            }

            using var cmd = db.CreateCommand();
            cmd.CommandText = "UPDATE Replays SET FolderId = $folder WHERE Id = $id";
            cmd.Parameters.AddWithValue("$folder", folderId is null ? DBNull.Value : folderId);
            cmd.Parameters.AddWithValue("$id", replayId);
            if (cmd.ExecuteNonQuery() == 0)
            {
                error = "Replay not found.";
                return false;
            }
        }

        error = "";
        return true;
    }

    public static MatchOverview Overview(Replay replay)
    {
        var header = ReadHeader(replay);
        return new MatchOverview(
            header.Title,
            header.Summary.BlueScore ?? 0,
            header.Summary.OrangeScore ?? 0,
            header.Summary.Playlist,
            header.Summary.Map,
            header.Summary.DurationSeconds ?? 0);
    }

    static void EnsureGroups(SqliteConnection db)
    {
        using (var folders = db.CreateCommand())
        {
            folders.CommandText = """
                CREATE TABLE IF NOT EXISTS Folders (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Name TEXT NOT NULL UNIQUE
                );
                """;
            folders.ExecuteNonQuery();
        }

        if (HasColumn(db, "Replays", "FolderId") && HasColumn(db, "Replays", "Summary"))
            return;

        if (!HasColumn(db, "Replays", "FolderId"))
        {
            using var folder = db.CreateCommand();
            folder.CommandText = "ALTER TABLE Replays ADD COLUMN FolderId INTEGER";
            folder.ExecuteNonQuery();
        }

        if (!HasColumn(db, "Replays", "Summary"))
        {
            using var summary = db.CreateCommand();
            summary.CommandText = "ALTER TABLE Replays ADD COLUMN Summary TEXT";
            summary.ExecuteNonQuery();
        }
    }

    static bool HasColumn(SqliteConnection db, string table, string column)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = $"SELECT 1 FROM pragma_table_info('{table}') WHERE name = $name";
        cmd.Parameters.AddWithValue("$name", column);
        return cmd.ExecuteScalar() is not null;
    }

    static void BackfillSummaries(SqliteConnection db)
    {
        var rows = new List<(long Id, byte[] Data)>();
        using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = "SELECT Id, Data FROM Replays WHERE Summary IS NULL";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                rows.Add((reader.GetInt64(0), (byte[])reader.GetValue(1)));
        }

        foreach (var row in rows)
        {
            var header = ReadHeader(row.Data);
            using var update = db.CreateCommand();
            update.CommandText = "UPDATE Replays SET Summary = $summary WHERE Id = $id";
            update.Parameters.AddWithValue("$summary", JsonSerializer.Serialize(header.Summary, SummaryJson));
            update.Parameters.AddWithValue("$id", row.Id);
            update.ExecuteNonQuery();
        }
    }

    static List<ReplayFolder> ReadFolders(SqliteConnection db)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT Id, Name FROM Folders ORDER BY Name COLLATE NOCASE";
        using var reader = cmd.ExecuteReader();
        var folders = new List<ReplayFolder>();
        while (reader.Read())
            folders.Add(new ReplayFolder(reader.GetInt64(0), reader.GetString(1)));
        return folders;
    }

    public static List<GroupGameStat> GroupStats(long folderId)
    {
        var rows = new List<(long Id, string Name, DateTime Saved, byte[] Data)>();
        lock (Gate)
        {
            using var db = Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = "SELECT Id, Name, SavedAt, Data FROM Replays WHERE FolderId = $id ORDER BY SavedAt, Id";
            cmd.Parameters.AddWithValue("$id", folderId);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var saved = DateTime.Parse(reader.GetString(2), null, System.Globalization.DateTimeStyles.RoundtripKind);
                rows.Add((reader.GetInt64(0), reader.GetString(1), saved, (byte[])reader["Data"]));
            }
        }

        var games = new List<GroupGameStat>(rows.Count);
        foreach (var row in rows)
            games.Add(ReadGame(row.Id, row.Name, row.Saved, row.Data));
        return games;
    }

    static GroupGameStat ReadGame(long id, string name, DateTime saved, byte[] bytes)
    {
        var temp = Path.Combine(Path.GetTempPath(), "bailscale-" + Guid.NewGuid().ToString("N") + ".replay");
        try
        {
            File.WriteAllBytes(temp, bytes);
            Replay replay;
            List<PlayerObject> collected = [];
            try
            {
                replay = Replay.Deserialize(temp, true, false);
                collected = PlayerStats.Collect(replay);
            }
            catch (Exception ex)
            {
                Console.WriteLine("Full parse failed, using the replay header: " + ex.Message);
                DeleteQuiet(temp);
                File.WriteAllBytes(temp, bytes);
                replay = Replay.Deserialize(temp, false, false);
            }

            if (replay.Properties is not Replay_Soccar_TA soccar)
                return new GroupGameStat(id, name, "", saved, 0, 0, []);

            var players = new List<GroupPlayerStat>();
            if (collected.Count > 0)
            {
                foreach (var player in collected)
                {
                    if (string.IsNullOrWhiteSpace(player.Name))
                        continue;
                    var mapped = MapPlayer(player, soccar);
                    if (Played(mapped))
                        players.Add(mapped);
                }
            }
            else if (soccar.PlayerStats is not null)
            {
                foreach (var box in soccar.PlayerStats)
                {
                    if (string.IsNullOrWhiteSpace(box.Name))
                        continue;
                    var mapped = new GroupPlayerStat
                    {
                        Name = box.Name,
                        Team = box.Team,
                        Score = box.Score,
                        Goals = box.Goals,
                        Assists = box.Assists,
                        Saves = box.Saves,
                        Shots = box.Shots
                    };
                    if (Played(mapped))
                        players.Add(mapped);
                }
            }

            return new GroupGameStat(
                id,
                name,
                FormatMap(Label(soccar.MapName)),
                saved,
                soccar.Team0Score,
                soccar.Team1Score,
                players.ToArray());
        }
        catch (Exception ex)
        {
            Console.WriteLine("Could not read group stats: " + ex.Message);
            return new GroupGameStat(id, name, "", saved, 0, 0, []);
        }
        finally
        {
            DeleteQuiet(temp);
        }
    }

    static GroupPlayerStat MapPlayer(PlayerObject player, Replay_Soccar_TA soccar)
    {
        var stat = new GroupPlayerStat
        {
            Name = player.Name,
            Team = player.Team < 0 ? 0 : player.Team,
            Goals = player.Offense.Goals,
            Assists = player.Offense.Assists,
            Saves = player.Offense.Saves,
            PassesGiven = player.Offense.PassesGiven,
            PassesReceived = player.Offense.PassesReceived,
            TimeOnBallSeconds = player.BallControl.TimeOnBallSeconds,
            BallTouches = player.BallControl.BallTouches,
            SelfTouches = player.BallControl.SelfTouches,
            FiftyFifties = player.Challenges.FiftyFifties,
            Interceptions = player.Challenges.Interceptions,
            DemosInflicted = player.Challenges.DemosInflicted,
            DemosReceived = player.Disruptions.DemosReceived,
            BoostAverage = player.Boost.Average,
            BoostHighSeconds = player.Boost.HighSeconds,
            SmallPads = player.BoostStealing.SmallPickupsOffense,
            LargePads = player.BoostStealing.LargePickupsOffense,
            BoostLostGround = player.BoostMisuse.LostOnGround,
            BoostLostSupersonic = player.BoostMisuse.LostWhileSupersonic,
            BoostLowSeconds = player.BoostMisuse.LowSeconds,
            OutOfBoostSeconds = player.BoostMisuse.OutOfBoostSeconds,
            BehindBallSeconds = player.Positioning.BehindBallSeconds,
            InFrontSeconds = player.BadPlay.InFrontOfBallSeconds,
            BallDistance = player.PositioningMistakes.BallDistance,
            TooFarSeconds = player.PositioningMistakes.TooFarSeconds,
            FurthestSeconds = player.PositioningMistakes.FurthestFromBallSeconds,
            InsideOpponentGoalSeconds = player.PositioningMistakes.InsideOpponentGoalSeconds,
            PossessionLosses = player.BadPlay.PossessionLosses,
            Distance = player.Movement.DistanceTraveled,
            SupersonicSeconds = player.Speed.SupersonicSeconds,
            BoostSpeedSeconds = player.Speed.BoostSpeedSeconds,
            AverageSpeed = player.Speed.AverageSpeed,
            SlowSeconds = player.Inefficiency.SpeedStopSeconds
        };

        if (soccar.PlayerStats is null)
            return stat;

        foreach (var box in soccar.PlayerStats)
        {
            if (!string.Equals(box.Name, player.Name, StringComparison.Ordinal))
                continue;
            stat.Team = box.Team;
            stat.Score = box.Score;
            stat.Goals = box.Goals;
            stat.Assists = box.Assists;
            stat.Saves = box.Saves;
            stat.Shots = box.Shots;
            break;
        }

        return stat;
    }

    static bool Played(GroupPlayerStat stat) =>
        stat.Score != 0 || stat.Shots != 0 || stat.Goals != 0 || stat.Assists != 0 || stat.Saves != 0
        || stat.DemosInflicted != 0 || stat.DemosReceived != 0
        || stat.Distance > 100 || stat.SupersonicSeconds > 0 || stat.BoostSpeedSeconds > 0
        || stat.SmallPads != 0 || stat.LargePads != 0 || stat.BehindBallSeconds > 0;

    static List<StoredReplay> ReadReplays(SqliteConnection db)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT Id, Name, SavedAt, Length, FolderId, Summary FROM Replays ORDER BY SavedAt DESC, Id DESC";
        using var reader = cmd.ExecuteReader();
        var replays = new List<StoredReplay>();
        while (reader.Read())
            replays.Add(ReadReplay(reader));
        return replays;
    }

    static HeaderInfo ReadHeader(byte[] bytes)
    {
        var temp = Path.Combine(Path.GetTempPath(), "bailscale-" + Guid.NewGuid().ToString("N") + ".replay");
        try
        {
            File.WriteAllBytes(temp, bytes);
            var replay = Replay.Deserialize(temp, false, false);
            return ReadHeader(replay);
        }
        catch (Exception ex)
        {
            Console.WriteLine("Could not read replay header: " + ex.Message);
            return new HeaderInfo("", ReplaySummary.Empty);
        }
        finally
        {
            DeleteQuiet(temp);
        }
    }

    static HeaderInfo ReadHeader(Replay replay)
    {
        var title = CleanName((replay.Properties as Replay_TA)?.ReplayName);
        if (replay.Properties is not Replay_Soccar_TA soccar)
            return new HeaderInfo(title, ReplaySummary.Empty);

        var blue = new List<string>();
        var orange = new List<string>();
        if (soccar.PlayerStats is not null)
        {
            foreach (var player in soccar.PlayerStats)
            {
                if (string.IsNullOrWhiteSpace(player.Name))
                    continue;
                if (player.Team == 0)
                    blue.Add(player.Name);
                else
                    orange.Add(player.Name);
            }
        }

        var playlist = soccar.TeamSize > 0 ? $"{soccar.TeamSize}v{soccar.TeamSize}" : "";
        var mode = Label(soccar.MatchType);
        if (mode.Length > 0 && !mode.Equals("Soccar", StringComparison.OrdinalIgnoreCase))
            playlist = playlist.Length == 0 ? mode : playlist + " · " + mode;

        var summary = new ReplaySummary(
            soccar.Team0Score,
            soccar.Team1Score,
            playlist,
            FormatMap(Label(soccar.MapName)),
            soccar.TotalSecondsPlayed,
            blue.ToArray(),
            orange.ToArray());
        return new HeaderInfo(title, summary);
    }

    static string Label(object? value)
    {
        if (value is null)
            return "";

        var text = value.ToString() ?? "";
        if (text.Length == 0 || text.Contains("RocketRP.", StringComparison.Ordinal))
        {
            var property = value.GetType().GetProperty("Value");
            text = property?.GetValue(value) as string ?? "";
        }

        return text.Trim();
    }

    static string FormatMap(string raw)
    {
        if (raw.Length == 0)
            return "";

        var name = raw.EndsWith("_P", StringComparison.Ordinal) ? raw[..^2] : raw;
        return name.Replace('_', ' ').Trim();
    }

    static StoredReplay ToReplay(long id, string name, DateTime savedAt, long length, long? folderId, ReplaySummary summary)
    {
        return new StoredReplay(
            id,
            name,
            savedAt,
            length,
            folderId,
            summary.BlueScore,
            summary.OrangeScore,
            summary.Playlist,
            summary.Map,
            summary.DurationSeconds,
            summary.BluePlayers,
            summary.OrangePlayers);
    }

    static void DeleteQuiet(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
            return;
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
            return;
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    static string CleanName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "";

        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(value.Trim().Select(ch => Array.IndexOf(invalid, ch) >= 0 ? ' ' : ch).ToArray());
        while (cleaned.Contains("  ", StringComparison.Ordinal))
            cleaned = cleaned.Replace("  ", " ", StringComparison.Ordinal);

        cleaned = cleaned.Trim().TrimEnd('.');
        if (cleaned.EndsWith(".replay", StringComparison.OrdinalIgnoreCase))
            cleaned = cleaned[..^".replay".Length].Trim().TrimEnd('.');

        if (cleaned.Length > 80)
            cleaned = cleaned[..80].Trim().TrimEnd('.');

        return cleaned is "." or ".." ? "" : cleaned;
    }

    static StoredReplay ReadReplay(SqliteDataReader reader)
    {
        var saved = DateTime.Parse(reader.GetString(2), null, System.Globalization.DateTimeStyles.RoundtripKind);
        long? folder = reader.IsDBNull(4) ? null : reader.GetInt64(4);
        var summary = reader.IsDBNull(5)
            ? ReplaySummary.Empty
            : JsonSerializer.Deserialize<ReplaySummary>(reader.GetString(5), SummaryJson) ?? ReplaySummary.Empty;
        return ToReplay(reader.GetInt64(0), reader.GetString(1), saved, reader.GetInt64(3), folder, summary);
    }

    static SqliteConnection Open()
    {
        var connection = new SqliteConnection($"Data Source={DbPath}");
        connection.Open();
        using var pragma = connection.CreateCommand();
        pragma.CommandText = "PRAGMA journal_mode=WAL; PRAGMA busy_timeout=5000;";
        pragma.ExecuteNonQuery();
        return connection;
    }

    static string? State(SqliteConnection db, string key)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT Value FROM AppState WHERE Key = $key";
        cmd.Parameters.AddWithValue("$key", key);
        return cmd.ExecuteScalar() as string;
    }

    static void SetState(SqliteConnection db, string key, string value)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            INSERT INTO AppState (Key, Value) VALUES ($key, $value)
            ON CONFLICT(Key) DO UPDATE SET Value = excluded.Value
            """;
        cmd.Parameters.AddWithValue("$key", key);
        cmd.Parameters.AddWithValue("$value", value);
        cmd.ExecuteNonQuery();
    }
}

public enum SaveKind
{
    Saved,
    Duplicate,
    Rejected
}

public sealed record SaveOutcome(SaveKind Kind, StoredReplay? Replay, string? Error)
{
    public static SaveOutcome Fail(string error) => new(SaveKind.Rejected, null, error);
}

public sealed record ReplayLibrary(IReadOnlyList<ReplayFolder> Folders, IReadOnlyList<StoredReplay> Replays);

public sealed record ReplayFolder(long Id, string Name);

public sealed record StoredReplay(
    long Id,
    string Name,
    DateTime SavedAt,
    long Length,
    long? FolderId,
    int? BlueScore,
    int? OrangeScore,
    string Playlist,
    string Map,
    double? DurationSeconds,
    string[] BluePlayers,
    string[] OrangePlayers);

public sealed record ReplaySummary(
    int? BlueScore,
    int? OrangeScore,
    string Playlist,
    string Map,
    double? DurationSeconds,
    string[] BluePlayers,
    string[] OrangePlayers)
{
    public static ReplaySummary Empty { get; } = new(null, null, "", "", null, [], []);
}

public readonly record struct HeaderInfo(string Title, ReplaySummary Summary);

public sealed class GroupPlayerStat
{
    public string Name { get; set; } = "";
    public int Team { get; set; }
    public int Score { get; set; }
    public int Goals { get; set; }
    public int Assists { get; set; }
    public int Saves { get; set; }
    public int Shots { get; set; }
    public int PassesGiven { get; set; }
    public int PassesReceived { get; set; }
    public double TimeOnBallSeconds { get; set; }
    public int BallTouches { get; set; }
    public int SelfTouches { get; set; }
    public int FiftyFifties { get; set; }
    public int Interceptions { get; set; }
    public int DemosInflicted { get; set; }
    public int DemosReceived { get; set; }
    public double BoostAverage { get; set; }
    public double BoostHighSeconds { get; set; }
    public int SmallPads { get; set; }
    public int LargePads { get; set; }
    public double BoostLostGround { get; set; }
    public double BoostLostSupersonic { get; set; }
    public double BoostLowSeconds { get; set; }
    public double OutOfBoostSeconds { get; set; }
    public double BehindBallSeconds { get; set; }
    public double InFrontSeconds { get; set; }
    public double BallDistance { get; set; }
    public double TooFarSeconds { get; set; }
    public double FurthestSeconds { get; set; }
    public double InsideOpponentGoalSeconds { get; set; }
    public int PossessionLosses { get; set; }
    public double Distance { get; set; }
    public double SupersonicSeconds { get; set; }
    public double BoostSpeedSeconds { get; set; }
    public double AverageSpeed { get; set; }
    public double SlowSeconds { get; set; }
}

public sealed record GroupGameStat(
    long Id,
    string Name,
    string Map,
    DateTime SavedAt,
    int BlueScore,
    int OrangeScore,
    GroupPlayerStat[] Players);

public sealed record MatchOverview(
    string Name,
    int BlueScore,
    int OrangeScore,
    string Playlist,
    string Map,
    double DurationSeconds);
