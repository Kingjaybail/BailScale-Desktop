using System.Text.Json;
using System.Text.Json.Serialization;

public sealed class AppSettings
{
    public bool CoachMode { get; set; }
    public string Baseline { get; set; } = "lobby";
    public int NotePairs { get; set; } = 3;
    public bool RequireBalancedNotes { get; set; } = true;
    public string ActiveEquationId { get; set; } = "";
    public string LastModeFilter { get; set; } = "";
    public List<FeatureEquation> Equations { get; set; } = [];
    public TendencyModel? Tendency { get; set; }
}

public sealed class FeatureEquation
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public List<string> Features { get; set; } = [];
}

public sealed class TendencyModel
{
    public string Player { get; set; } = "";
    public string Target { get; set; } = "win";
    public string EquationId { get; set; } = "";
    public DateTime TrainedAt { get; set; }
    public int Games { get; set; }
    public int Rows { get; set; }
    public double Explained { get; set; }
    public List<TendencyWeight> Weights { get; set; } = [];
}

public sealed class TendencyWeight
{
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public double Weight { get; set; }
    public double Share { get; set; }
}

public sealed class FeatureCatalogItem
{
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public bool HigherIsBetter { get; set; } = true;
}

public sealed class TrainTendencyRequest
{
    public long[]? ReplayIds { get; set; }
    public string? Player { get; set; }
    public string? Target { get; set; }
    public string[]? FeatureKeys { get; set; }
}

public static class AppSettingsStore
{
    static readonly object Gate = new();
    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    static string PathFile => System.IO.Path.Combine(AppPaths.DataDirectory, "settings.json");

    public static AppSettings Load()
    {
        lock (Gate)
        {
            Directory.CreateDirectory(AppPaths.DataDirectory);
            if (!File.Exists(PathFile))
                return Normalize(new AppSettings());
            try
            {
                var text = File.ReadAllText(PathFile);
                var loaded = JsonSerializer.Deserialize<AppSettings>(text, Json) ?? new AppSettings();
                return Normalize(loaded);
            }
            catch
            {
                return Normalize(new AppSettings());
            }
        }
    }

    public static AppSettings Save(AppSettings settings)
    {
        lock (Gate)
        {
            Directory.CreateDirectory(AppPaths.DataDirectory);
            var clean = Normalize(settings);
            File.WriteAllText(PathFile, JsonSerializer.Serialize(clean, Json));
            return clean;
        }
    }

    public static AppSettings Patch(Action<AppSettings> edit)
    {
        lock (Gate)
        {
            var current = LoadUnlocked();
            edit(current);
            var clean = Normalize(current);
            File.WriteAllText(PathFile, JsonSerializer.Serialize(clean, Json));
            return clean;
        }
    }

    static AppSettings LoadUnlocked()
    {
        if (!File.Exists(PathFile))
            return new AppSettings();
        try
        {
            var text = File.ReadAllText(PathFile);
            return JsonSerializer.Deserialize<AppSettings>(text, Json) ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    static AppSettings Normalize(AppSettings settings)
    {
        settings.Baseline = settings.Baseline is "winners" or "losers" or "lobby" ? settings.Baseline : "lobby";
        settings.NotePairs = Math.Clamp(settings.NotePairs, 1, 3);
        settings.Equations ??= [];
        foreach (var equation in settings.Equations)
        {
            if (string.IsNullOrWhiteSpace(equation.Id))
                equation.Id = Guid.NewGuid().ToString("N");
            equation.Name = string.IsNullOrWhiteSpace(equation.Name) ? "Equation" : equation.Name.Trim();
            equation.Features = (equation.Features ?? [])
                .Where(key => !string.IsNullOrWhiteSpace(key))
                .Select(key => key.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        if (!string.IsNullOrWhiteSpace(settings.ActiveEquationId)
            && settings.Equations.All(item => !string.Equals(item.Id, settings.ActiveEquationId, StringComparison.OrdinalIgnoreCase)))
            settings.ActiveEquationId = "";

        if (settings.Tendency is not null && settings.Tendency.Weights is null)
            settings.Tendency.Weights = [];
        return settings;
    }

    public static FeatureEquation? ActiveEquation(AppSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.ActiveEquationId))
            return null;
        return settings.Equations.FirstOrDefault(item =>
            string.Equals(item.Id, settings.ActiveEquationId, StringComparison.OrdinalIgnoreCase));
    }

    public static List<string>? ActiveFeatureKeys(AppSettings settings)
    {
        var equation = ActiveEquation(settings);
        if (equation is null || equation.Features.Count == 0)
            return null;
        return equation.Features;
    }
}
