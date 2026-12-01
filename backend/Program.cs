using System.Text.Json;
using Microsoft.AspNetCore.Http.Features;
using RocketRP;

public static class Program
{
    const string ApiUrl = "http://localhost:5080";
    const string FrontendUrl = "http://localhost:5090";

    [STAThread]
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory,
            WebRootPath = Path.Combine(AppContext.BaseDirectory, "wwwroot")
        });
        builder.WebHost.UseUrls(ApiUrl);
        builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 512L * 1024 * 1024);
        builder.Services.Configure<FormOptions>(options => options.MultipartBodyLengthLimit = 512L * 1024 * 1024);
        builder.Services.AddCors(options =>
        {
            options.AddDefaultPolicy(policy =>
            {
                policy.WithOrigins(FrontendUrl, "https://localhost:7216")
                    .AllowAnyHeader()
                    .AllowAnyMethod();
            });
        });

        ReplayFetcher.LoadSavedFolder();
        ReplayDatabase.Initialize();
        var app = builder.Build();
        app.UseCors();
        if (AppPaths.HasBundledUi)
        {
            var types = new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider();
            types.Mappings[".dat"] = "application/octet-stream";
            types.Mappings[".wasm"] = "application/wasm";
            app.UseDefaultFiles();
            app.UseStaticFiles(new StaticFileOptions { ContentTypeProvider = types });
        }
        MapApi(app);
        if (AppPaths.HasBundledUi)
            app.MapFallbackToFile("index.html");
        app.StartAsync().GetAwaiter().GetResult();

        var frontend = AppPaths.HasBundledUi ? null : FrontendHost.EnsureStarted();
        ApplicationConfiguration.Initialize();
        Application.Run(new CoachWindow());

        ReplayFetcher.Stop();
        frontend?.Dispose();
        app.StopAsync().GetAwaiter().GetResult();
        app.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    static void MapApi(WebApplication app)
    {
        app.MapGet("/api/replays", () => ReplayDatabase.List());

        app.MapGet("/api/groups/{id:long}/stats", (long id) => ReplayDatabase.GroupStats(id));

        app.MapPost("/api/analysis", (AnalysisRequest body) =>
        {
            var ids = body.ReplayIds?.Where(id => id > 0).Distinct().ToList() ?? [];
            if (body.FolderId is long folder && folder > 0)
                ids = ReplayDatabase.IdsInFolder(folder);
            if (ids.Count == 0)
                return Results.BadRequest(new { message = "Pick at least one replay." });
            if (ids.Count > 100)
                return Results.BadRequest(new { message = "Analyze up to 100 replays at a time." });
            return Results.Ok(ReplayAnalysis.Build(ids));
        });

        app.MapGet("/api/settings", () => AppSettingsStore.Load());
        app.MapPut("/api/settings", (AppSettings body) => Results.Ok(AppSettingsStore.Save(body)));
        app.MapGet("/api/features/catalog", () => FeatureRank.Catalog());

        app.MapPost("/api/features", (FeatureRequest body) =>
        {
            var ids = body.ReplayIds?.Where(id => id > 0).Distinct().ToList() ?? [];
            if (ids.Count == 0)
                return Results.BadRequest(new { message = "Pick at least one replay." });
            if (ids.Count > 100)
                return Results.BadRequest(new { message = "Analyze up to 100 replays at a time." });
            var settings = AppSettingsStore.Load();
            IReadOnlyList<string>? keys = body.FeatureKeys;
            if ((keys is null || keys.Count == 0) && body.UseActiveEquation != false)
                keys = AppSettingsStore.ActiveFeatureKeys(settings);
            var report = FeatureRank.Build(ids, body.Target, body.Player, out var error, keys);
            return error is null ? Results.Ok(report) : Results.BadRequest(new { message = error });
        });

        app.MapPost("/api/tendencies/train", (TrainTendencyRequest body) =>
        {
            var ids = body.ReplayIds?.Where(id => id > 0).Distinct().ToList() ?? [];
            if (ids.Count == 0)
                return Results.BadRequest(new { message = "Pick at least one replay." });
            if (ids.Count > 100)
                return Results.BadRequest(new { message = "Analyze up to 100 replays at a time." });
            var model = FeatureRank.TrainTendencies(ids, body.Player, body.Target, body.FeatureKeys, out var error);
            return error is null ? Results.Ok(model) : Results.BadRequest(new { message = error });
        });

        app.MapDelete("/api/tendencies", () =>
        {
            AppSettingsStore.Patch(settings => settings.Tendency = null);
            return Results.Ok(AppSettingsStore.Load());
        });

        app.MapPost("/api/coach", async (HttpContext context, CoachRequest body, CancellationToken cancel) =>
        {
            var ids = body.ReplayIds?.Where(id => id > 0).Distinct().ToList() ?? [];
            if (ids.Count == 0)
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                await context.Response.WriteAsJsonAsync(new { message = "Pick at least one replay." }, cancel);
                return;
            }

            if (ids.Count > 100)
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                await context.Response.WriteAsJsonAsync(new { message = "Analyze up to 100 replays at a time." }, cancel);
                return;
            }

            context.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
            context.Response.ContentType = "application/x-ndjson; charset=utf-8";
            context.Response.Headers.CacheControl = "no-cache";
            await context.Response.StartAsync(cancel);
            var json = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            await foreach (var evt in ReplayCoach.Watch(ids, body.Player, cancel))
            {
                await context.Response.WriteAsync(JsonSerializer.Serialize(evt, json) + "\n", cancel);
                await context.Response.Body.FlushAsync(cancel);
            }
        });

        app.MapPost("/api/folders", (FolderNameRequest body) =>
            ReplayDatabase.TryCreateFolder(body.Name, out var error, out var folder)
                ? Results.Ok(folder)
                : Results.BadRequest(new { message = error }));

        app.MapPost("/api/folders/delete", (ReplayIdRequest body) =>
        {
            if (body.Id is not long id)
                return Results.BadRequest(new { message = "Folder not found." });

            return ReplayDatabase.TryDeleteFolder(id, out var error)
                ? Results.NoContent()
                : Results.BadRequest(new { message = error });
        });

        app.MapPost("/api/replays/move", (ReplayMoveRequest body) =>
        {
            if (body.Id is not long id)
                return Results.BadRequest(new { message = "Replay not found." });

            return ReplayDatabase.TryMove(id, body.FolderId, out var error)
                ? Results.NoContent()
                : Results.BadRequest(new { message = error });
        });

        app.MapGet("/api/activity", (long? after) => ReplayFetcher.NoticesAfter(after ?? 0));

        app.MapPost("/api/replays/upload", async (HttpRequest request) =>
        {
            try
            {
                if (!request.HasFormContentType)
                    return Results.BadRequest(new { message = "Choose one or more .replay files." });

                var form = await request.ReadFormAsync();
                var saved = new List<StoredReplay>();
                var skipped = new List<string>();
                var rejected = new List<string>();
                foreach (var file in form.Files)
                {
                    await using var stream = file.OpenReadStream();
                    using var memory = new MemoryStream();
                    await stream.CopyToAsync(memory);
                    var outcome = ReplayDatabase.Save(memory.ToArray(), file.FileName, DateTime.Now, keepFileName: false);
                    if (outcome.Kind == SaveKind.Saved && outcome.Replay is not null)
                        saved.Add(outcome.Replay);
                    else if (outcome.Kind == SaveKind.Duplicate)
                        skipped.Add(outcome.Replay?.Name ?? file.FileName);
                    else
                        rejected.Add(outcome.Error ?? file.FileName);
                }

                return Results.Ok(new UploadResponse(saved, skipped, rejected));
            }
            catch (Exception ex)
            {
                return Results.Problem(ex.Message);
            }
        }).DisableAntiforgery();

        app.MapPost("/api/replays/delete", (ReplayIdRequest body) =>
            body.Id is long id && ReplayDatabase.TryDelete(id) ? Results.NoContent() : Results.NotFound());

        app.MapPost("/api/replays/rename", (ReplayRenameRequest body) =>
        {
            if (body.Id is not long id)
                return Results.BadRequest(new { message = "Replay not found." });

            return ReplayDatabase.TryRename(id, body.Name, out var error)
                ? Results.NoContent()
                : Results.BadRequest(new { message = error });
        });

        app.MapGet("/api/watcher", () => new
        {
            running = ReplayFetcher.IsRunning,
            folder = ReplayFetcher.ReplayFolder
        });

        app.MapPost("/api/watcher/start", () =>
        {
            ReplayFetcher.Start();
            return Results.Ok(new
            {
                running = ReplayFetcher.IsRunning,
                folder = ReplayFetcher.ReplayFolder
            });
        });

        app.MapPost("/api/watcher/stop", () =>
        {
            ReplayFetcher.Stop();
            return Results.Ok(new
            {
                running = ReplayFetcher.IsRunning,
                folder = ReplayFetcher.ReplayFolder
            });
        });

        app.MapPost("/api/watcher/browse", () =>
        {
            var picked = FolderPicker.Pick(ReplayFetcher.ReplayFolder);
            if (!string.IsNullOrWhiteSpace(picked))
            {
                var restart = ReplayFetcher.IsRunning;
                if (restart)
                    ReplayFetcher.Stop();

                ReplayFetcher.SetFolder(picked);
                if (restart)
                    ReplayFetcher.Start();
            }

            return Results.Ok(new
            {
                running = ReplayFetcher.IsRunning,
                folder = ReplayFetcher.ReplayFolder
            });
        });

        app.MapPost("/api/replays/parse", (ReplayIdRequest body) =>
        {
            if (body.Id is not long id || !ReplayDatabase.TryRead(id, out var data))
                return Results.NotFound();

            var temp = Path.Combine(Path.GetTempPath(), "bailscale-" + Guid.NewGuid().ToString("N") + ".replay");
            try
            {
                File.WriteAllBytes(temp, data);
                var replay = Replay.Deserialize(temp, true, false);
                var overview = ReplayDatabase.Overview(replay);
                return Results.Ok(new ParsedMatch(
                    overview.Name,
                    overview.BlueScore,
                    overview.OrangeScore,
                    overview.Playlist,
                    overview.Map,
                    overview.DurationSeconds,
                    PlayerStats.Collect(replay)));
            }
            catch (Exception ex)
            {
                return Results.Problem(ex.Message);
            }
            finally
            {
                try
                {
                    if (File.Exists(temp))
                        File.Delete(temp);
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
        });
    }

}

public sealed record ReplayIdRequest(long? Id);
public sealed record ReplayRenameRequest(long? Id, string? Name);
public sealed record ReplayMoveRequest(long? Id, long? FolderId);
public sealed record FolderNameRequest(string? Name);
public sealed record ParsedMatch(
    string Name,
    int BlueScore,
    int OrangeScore,
    string Playlist,
    string Map,
    double DurationSeconds,
    List<PlayerObject> Players);
public sealed record UploadResponse(IReadOnlyList<StoredReplay> Saved, IReadOnlyList<string> Skipped, IReadOnlyList<string> Rejected);
