public static class ReplayFetcher
{
    // Set this to the folder where Rocket League writes .replay files.
    public static string ReplayFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        "My Games", "Rocket League", "TAGame", "Demos");

    static readonly object LogLock = new();
    static readonly HashSet<string> Seen = new(StringComparer.OrdinalIgnoreCase);
    static readonly List<FileSystemWatcher> Watchers = [];
    static readonly List<ReplayNotice> Notices = [];
    static long NoticeId;

    public static bool IsRunning
    {
        get
        {
            lock (LogLock)
                return Watchers.Count > 0;
        }
    }

    static string DataDirectory => AppPaths.DataDirectory;

    static string LogDirectory => Path.Combine(DataDirectory, "Logs");

    static string LogPath => Path.Combine(LogDirectory, "replays.log");

    public static void LoadSavedFolder()
    {
        var file = Path.Combine(DataDirectory, "replay_folder.txt");
        if (!File.Exists(file))
            return;

        var saved = File.ReadAllText(file).Trim().Trim('"');
        if (saved.Length > 0)
            ReplayFolder = saved;
    }

    public static void SetFolder(string folder)
    {
        ReplayFolder = folder.Trim().Trim('"');
        Directory.CreateDirectory(DataDirectory);
        File.WriteAllText(Path.Combine(DataDirectory, "replay_folder.txt"), ReplayFolder);
    }

    public static bool Start()
    {
        lock (LogLock)
        {
            if (Watchers.Count > 0)
                return true;

            Directory.CreateDirectory(LogDirectory);

            var folder = ReplayFolder.Trim().Trim('"');
            if (!Directory.Exists(folder))
            {
                var message = $"Replay folder not found: {folder}";
                File.AppendAllText(LogPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} | {message}{Environment.NewLine}");
                Console.WriteLine(message);
                return false;
            }

            Watch(folder);
            Console.WriteLine($"Watching {folder}");
            Console.WriteLine($"Logging new replays to {LogPath}");
            return true;
        }
    }

    public static void Stop()
    {
        lock (LogLock)
        {
            foreach (var watcher in Watchers)
            {
                watcher.EnableRaisingEvents = false;
                watcher.Dispose();
            }

            Watchers.Clear();
            Seen.Clear();
        }
    }

    public static IReadOnlyList<ReplayNotice> NoticesAfter(long after)
    {
        lock (LogLock)
            return Notices.Where(notice => notice.Id > after).ToList();
    }

    static void Watch(string folder)
    {
        var watcher = new FileSystemWatcher(folder, "*.replay")
        {
            NotifyFilter = NotifyFilters.FileName,
            IncludeSubdirectories = false,
            EnableRaisingEvents = true,
        };

        watcher.Created += (_, e) => OnReplay(e.FullPath);
        watcher.Renamed += (_, e) => OnReplay(e.FullPath);
        Watchers.Add(watcher);
    }

    static void OnReplay(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return;

        if (!path.EndsWith(".replay", StringComparison.OrdinalIgnoreCase))
            return;

        var full = Path.GetFullPath(path);
        lock (LogLock)
        {
            if (Seen.Contains(full))
                return;

            if (!WaitUntilStable(full))
                return;

            var outcome = ReplayDatabase.SaveFile(full);
            if (outcome.Kind == SaveKind.Rejected || outcome.Replay is null)
            {
                Console.WriteLine(outcome.Error ?? $"Failed to store {Path.GetFileName(full)}");
                return;
            }

            Seen.Add(full);
            var line = $"{File.GetLastWriteTime(full):yyyy-MM-dd HH:mm:ss} | {Path.GetFileName(full)}";
            File.AppendAllText(LogPath, line + Environment.NewLine);
            Console.WriteLine(line);
            Console.WriteLine($"Stored {outcome.Replay.Name} in the database");
            if (outcome.Kind == SaveKind.Saved)
                AddNotice(outcome.Replay.Name, outcome.Replay.Id);
        }
    }

    static void AddNotice(string name, long replayId)
    {
        Notices.Add(new ReplayNotice(++NoticeId, name, replayId, DateTime.Now));
        if (Notices.Count > 40)
            Notices.RemoveAt(0);
    }

    static bool WaitUntilStable(string path)
    {
        long previous = -1;
        var matches = 0;
        for (var attempt = 0; attempt < 150; attempt++)
        {
            try
            {
                if (!File.Exists(path))
                {
                    Thread.Sleep(200);
                    continue;
                }

                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                if (stream.Length > 0 && stream.Length == previous)
                {
                    matches++;
                    if (matches >= 2)
                        return true;
                }
                else
                {
                    matches = 0;
                    previous = stream.Length;
                }
            }
            catch (IOException)
            {
                matches = 0;
            }
            catch (UnauthorizedAccessException)
            {
                matches = 0;
            }

            Thread.Sleep(200);
        }

        return false;
    }
}

public sealed record ReplayNotice(long Id, string Name, long ReplayId, DateTime At);
