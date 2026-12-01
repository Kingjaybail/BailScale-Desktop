using System.Diagnostics;

public static class FrontendHost
{
    static Process? process;
    static bool startedByUs;

    public static IDisposable? EnsureStarted()
    {
        StopExisting();

        var directory = FindFrontendDirectory();
        if (directory is null)
            return null;

        process = Process.Start(new ProcessStartInfo
        {
            FileName = "dotnet",
            Arguments = "run --launch-profile http",
            WorkingDirectory = directory,
            UseShellExecute = false,
            CreateNoWindow = true,
        });
        startedByUs = process is not null;
        return startedByUs ? new Stopper() : null;
    }

    public static bool WaitUntilReady()
    {
        var deadline = DateTime.UtcNow.AddMinutes(2);
        while (DateTime.UtcNow < deadline)
        {
            if (IsReady())
                return true;

            Thread.Sleep(500);
        }

        return false;
    }

    static void StopExisting()
    {
        using var stopper = Process.Start(new ProcessStartInfo
        {
            FileName = "powershell",
            Arguments = "-NoProfile -Command \"Get-CimInstance Win32_Process -Filter \\\"Name='dotnet.exe'\\\" | Where-Object { $_.CommandLine -like '*RLCoach.Frontend*' -or $_.CommandLine -like '*RLCoach\\frontend*' -or $_.CommandLine -like '*RLCoach/frontend*' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }\"",
            UseShellExecute = false,
            CreateNoWindow = true,
        });
        stopper?.WaitForExit();
    }

    static bool IsReady()
    {
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
            using var response = client.GetAsync("http://localhost:5090/").GetAwaiter().GetResult();
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    static string? FindFrontendDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "frontend");
            if (File.Exists(Path.Combine(candidate, "RLCoach.Frontend.csproj")))
                return candidate;

            dir = dir.Parent;
        }

        return null;
    }

    sealed class Stopper : IDisposable
    {
        public void Dispose()
        {
            if (!startedByUs || process is null || process.HasExited)
                return;

            process.Kill(entireProcessTree: true);
        }
    }
}
