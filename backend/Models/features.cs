public sealed class FeatureRequest
{
    public long[]? ReplayIds { get; set; }
    public string? Target { get; set; }
    public string? Player { get; set; }
    public string[]? FeatureKeys { get; set; }
    public bool? UseActiveEquation { get; set; }
}

public sealed class FeatureReport
{
    public string Target { get; set; } = "";
    public string Note { get; set; } = "";
    public int Games { get; set; }
    public int Players { get; set; }
    public int Rows { get; set; }
    public int TiesLeftOut { get; set; }
    public double Explained { get; set; }
    public bool Unstable { get; set; }
    public List<string> Failures { get; set; } = [];
    public List<FeatureShare> Features { get; set; } = [];
}

public sealed class FeatureShare
{
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public double Share { get; set; }
}

public static class FeatureRank
{
    const int MinimumGames = 8;

    static readonly Spec[] Specs =
    [
        new("goals", "Goals", player => player.Offense.Goals),
        new("assists", "Assists", player => player.Offense.Assists),
        new("saves", "Saves", player => player.Offense.Saves),
        new("shots", "Shots", player => player.Offense.Shots),
        new("shooting", "Shooting %", player => player.Offense.Shots <= 0 ? 0 : 100.0 * player.Offense.Goals / player.Offense.Shots),
        new("score", "Score", player => player.Offense.Score),
        new("passesGiven", "Passes Given", player => player.Offense.PassesGiven),
        new("passesReceived", "Passes Received", player => player.Offense.PassesReceived),
        new("supersonic", "Time at supersonic", player => player.Speed.SupersonicSeconds),
        new("boostSpeed", "Time at boost speed", player => player.Speed.BoostSpeedSeconds),
        new("averageSpeed", "Average speed", player => player.Speed.AverageSpeed),
        new("boostAverage", "Average boost", player => player.Boost.Average),
        new("highBoost", "Time on high boost", player => player.Boost.HighSeconds),
        new("timeOnBall", "Time on the ball", player => player.BallControl.TimeOnBallSeconds),
        new("ballTouches", "Ball Touches", player => player.BallControl.BallTouches),
        new("selfTouches", "Self Touches", player => player.BallControl.SelfTouches),
        new("fifties", "Fifty-Fifties", player => player.Challenges.FiftyFifties),
        new("interceptions", "Interceptions", player => player.Challenges.Interceptions),
        new("demosInflicted", "Demos Inflicted", player => player.Challenges.DemosInflicted),
        new("distance", "Distance traveled", player => player.Movement.DistanceTraveled),
        new("smallPads", "Small boost pads", player => player.BoostStealing.SmallPickupsOffense),
        new("largePads", "Large boost pads", player => player.BoostStealing.LargePickupsOffense),
        new("behindBall", "Time behind the ball", player => player.Positioning.BehindBallSeconds),
        new("ballDistance", "Distance from the ball", player => player.PositioningMistakes.BallDistance),
        new("furthest", "Time furthest from the ball", player => player.PositioningMistakes.FurthestFromBallSeconds),
        new("insideGoal", "Time in the opponent's goal", player => player.PositioningMistakes.InsideOpponentGoalSeconds),
        new("inFront", "Time in front of the ball", player => player.BadPlay.InFrontOfBallSeconds),
        new("possessionLosses", "Possession losses", player => player.BadPlay.PossessionLosses),
        new("boostLostGround", "Boost wasted on the ground", player => player.BoostMisuse.LostOnGround),
        new("boostLostSupersonic", "Boost wasted at top speed", player => player.BoostMisuse.LostWhileSupersonic),
        new("lowBoost", "Time on low boost", player => player.BoostMisuse.LowSeconds),
        new("outOfBoost", "Time with no boost", player => player.BoostMisuse.OutOfBoostSeconds),
        new("demosReceived", "Demos taken", player => player.Disruptions.DemosReceived),
        new("speedStop", "Time stopped", player => player.Inefficiency.SpeedStopSeconds),
    ];

    public static IReadOnlyList<FeatureCatalogItem> Catalog() =>
        Specs.Select(spec => new FeatureCatalogItem
        {
            Key = spec.Key,
            Label = spec.Label,
            HigherIsBetter = !LowerIsBetter.Contains(spec.Key)
        }).ToList();

    static readonly HashSet<string> LowerIsBetter = new(StringComparer.Ordinal)
    {
        "ballDistance", "furthest", "insideGoal", "inFront", "possessionLosses",
        "boostLostGround", "boostLostSupersonic", "lowBoost", "outOfBoost", "demosReceived", "speedStop"
    };

    public static FeatureReport Build(IReadOnlyList<long> ids, string? target, string? player, out string? error, IReadOnlyList<string>? featureKeys = null)
    {
        error = null;
        string key = (target ?? "").Trim().ToLowerInvariant();
        if (key is not ("win" or "difference" or "score"))
        {
            error = "Pick a result to predict.";
            return new FeatureReport();
        }

        string? name = string.IsNullOrWhiteSpace(player) ? null : player.Trim();
        var failures = new List<string>();
        var rows = new List<Row>();
        int ties = 0;
        foreach (var id in ids)
        {
            if (!ReplayDatabase.TryRead(id, out var bytes))
            {
                failures.Add("Replay " + id + " is missing.");
                continue;
            }

            try
            {
                ReadGame(id, bytes, key, name, rows, ref ties);
            }
            catch (Exception ex)
            {
                failures.Add("Replay " + id + " could not be read: " + ex.Message);
            }
        }

        if (rows.Count == 0)
        {
            error = failures.Count > 0
                ? failures[0]
                : name is null
                    ? "Those replays did not produce any player rows."
                    : "No rows matched " + name + ".";
            return new FeatureReport { Failures = failures, TiesLeftOut = ties };
        }

        int games = rows.Select(row => row.GameId).Distinct().Count();
        if (games < 2)
        {
            error = "Pick at least two games. One game does not show which stats line up with the result.";
            return new FeatureReport { Failures = failures, TiesLeftOut = ties, Games = games };
        }

        if (rows.Max(row => row.Label) - rows.Min(row => row.Label) < 0.0001)
        {
            error = "Every row has the same result, so there is nothing to separate.";
            return new FeatureReport { Failures = failures, TiesLeftOut = ties, Games = games };
        }

        var allowed = featureKeys is null || featureKeys.Count == 0
            ? null
            : new HashSet<string>(featureKeys.Where(item => !string.IsNullOrWhiteSpace(item)).Select(item => item.Trim()), StringComparer.OrdinalIgnoreCase);
        var used = Specs
            .Where(spec => spec.Key != key && (allowed is null || allowed.Contains(spec.Key)) && Varies(rows, spec))
            .ToList();
        if (used.Count == 0)
        {
            error = allowed is null
                ? "The chosen games do not vary in the recorded stats."
                : "The active equation has no varying stats in these games.";
            return new FeatureReport { Failures = failures, TiesLeftOut = ties, Games = games };
        }

        var shares = Rank(rows, used, out var explained);
        return new FeatureReport
        {
            Target = key,
            Note = explained >= 5 && shares.Any(item => item.Share > 0)
                ? "This is how the recorded stats lined up with the result in these games."
                : "These stats did not separate the result in the chosen games.",
            Explained = Math.Round(explained, 1),
            Games = games,
            Players = rows.Select(row => row.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
            Rows = rows.Count,
            TiesLeftOut = ties,
            Unstable = games < MinimumGames,
            Failures = failures,
            Features = shares
        };
    }

    public static TendencyModel? TrainTendencies(IReadOnlyList<long> ids, string? player, string? target, IReadOnlyList<string>? featureKeys, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(player))
        {
            error = "Pick one player to train on.";
            return null;
        }

        string key = string.IsNullOrWhiteSpace(target) ? "win" : target.Trim().ToLowerInvariant();
        if (key is not ("win" or "difference" or "score"))
        {
            error = "Pick a result to train on.";
            return null;
        }

        var settings = AppSettingsStore.Load();
        var keys = featureKeys is null || featureKeys.Count == 0
            ? AppSettingsStore.ActiveFeatureKeys(settings)
            : featureKeys.Where(item => !string.IsNullOrWhiteSpace(item)).Select(item => item.Trim()).ToList();
        var report = Build(ids, key, player.Trim(), out error, keys);
        if (error is not null)
            return null;

        var model = new TendencyModel
        {
            Player = player.Trim(),
            Target = key,
            EquationId = settings.ActiveEquationId,
            TrainedAt = DateTime.UtcNow,
            Games = report.Games,
            Rows = report.Rows,
            Explained = report.Explained,
            Weights = report.Features.Select(item => new TendencyWeight
            {
                Key = item.Key,
                Label = item.Label,
                Weight = item.Share,
                Share = item.Share
            }).ToList()
        };
        AppSettingsStore.Patch(current => current.Tendency = model);
        return model;
    }

    static void ReadGame(long id, byte[] bytes, string target, string? name, List<Row> rows, ref int ties)
    {
        var temp = Path.Combine(Path.GetTempPath(), "bailscale-" + Guid.NewGuid().ToString("N") + ".replay");
        try
        {
            File.WriteAllBytes(temp, bytes);
            var replay = RocketRP.Replay.Deserialize(temp, true, false);
            var overview = ReplayDatabase.Overview(replay);
            bool tie = overview.BlueScore == overview.OrangeScore;
            bool countedTie = false;
            foreach (var player in PlayerStats.Collect(replay))
            {
                if (string.IsNullOrWhiteSpace(player.Name))
                    continue;
                if (name is not null && !string.Equals(player.Name, name, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (player.Team is not (0 or 1))
                    continue;
                if (target == "win" && tie)
                {
                    if (!countedTie)
                    {
                        ties++;
                        countedTie = true;
                    }
                    continue;
                }

                float label = target switch
                {
                    "win" => player.Team == 0
                        ? overview.BlueScore > overview.OrangeScore ? 1 : 0
                        : overview.OrangeScore > overview.BlueScore ? 1 : 0,
                    "difference" => player.Team == 0
                        ? overview.BlueScore - overview.OrangeScore
                        : overview.OrangeScore - overview.BlueScore,
                    _ => player.Offense.Score
                };
                rows.Add(new Row(id, player.Name, label, player));
            }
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
        }
    }

    static bool Varies(List<Row> rows, Spec spec)
    {
        double first = spec.Read(rows[0].Player);
        for (int i = 1; i < rows.Count; i++)
        {
            if (Math.Abs(spec.Read(rows[i].Player) - first) > 0.0001)
                return true;
        }

        return false;
    }

    static List<FeatureShare> Rank(List<Row> rows, List<Spec> used, out double explained)
    {
        int count = rows.Count;
        int width = used.Count;
        var means = new double[width];
        var scales = new double[width];
        for (int column = 0; column < width; column++)
        {
            double mean = rows.Average(row => used[column].Read(row.Player));
            double variance = rows.Average(row =>
            {
                double delta = used[column].Read(row.Player) - mean;
                return delta * delta;
            });
            means[column] = mean;
            scales[column] = Math.Sqrt(variance);
        }

        double labelMean = rows.Average(row => (double)row.Label);
        var input = new double[count, width];
        var centered = new double[count];
        for (int rowIndex = 0; rowIndex < count; rowIndex++)
        {
            centered[rowIndex] = rows[rowIndex].Label - labelMean;
            for (int column = 0; column < width; column++)
            {
                input[rowIndex, column] = scales[column] < 0.0001
                    ? 0
                    : (used[column].Read(rows[rowIndex].Player) - means[column]) / scales[column];
            }
        }

        var weights = Solve(input, centered, count * 0.5);
        double residual = 0;
        double total = 0;
        for (int rowIndex = 0; rowIndex < count; rowIndex++)
        {
            double predicted = labelMean;
            for (int column = 0; column < width; column++)
                predicted += input[rowIndex, column] * weights[column];
            double gap = rows[rowIndex].Label - predicted;
            residual += gap * gap;
            double spread = rows[rowIndex].Label - labelMean;
            total += spread * spread;
        }

        explained = total <= 0.0000001 ? 0 : Math.Max(0, (1 - residual / total) * 100);
        var weighted = used.Select((spec, index) => (spec, Weight: Math.Abs(weights[index]))).Where(item => item.Weight > 0).ToList();
        var shares = Tenths(weighted.Select(item => item.Weight).ToArray());
        return weighted.Select((item, index) => new FeatureShare
        {
            Key = item.spec.Key,
            Label = item.spec.Label,
            Share = shares[index]
        }).OrderByDescending(item => item.Share).ThenBy(item => item.Label, StringComparer.OrdinalIgnoreCase).ToList();
    }

    static double[] Tenths(double[] weights)
    {
        var shares = new double[weights.Length];
        double total = weights.Sum();
        if (weights.Length == 0 || total <= 0.0000001)
            return shares;

        var exact = new double[weights.Length];
        var floor = new int[weights.Length];
        int used = 0;
        for (int i = 0; i < weights.Length; i++)
        {
            exact[i] = 1000.0 * weights[i] / total;
            floor[i] = (int)Math.Floor(exact[i] + 1e-8);
            used += floor[i];
        }

        int remain = 1000 - used;
        var order = Enumerable.Range(0, weights.Length).OrderByDescending(i => exact[i] - floor[i]).ToArray();
        for (int n = 0; n < remain && n < order.Length; n++)
            floor[order[n]]++;

        for (int i = 0; i < weights.Length; i++)
            shares[i] = floor[i] / 10.0;
        return shares;
    }

    static double[] Solve(double[,] input, double[] target, double penalty)
    {
        int count = target.Length;
        int width = input.GetLength(1);
        var matrix = new double[width, width];
        var answer = new double[width];
        for (int rowIndex = 0; rowIndex < count; rowIndex++)
        {
            for (int column = 0; column < width; column++)
            {
                answer[column] += input[rowIndex, column] * target[rowIndex];
                for (int other = 0; other < width; other++)
                    matrix[column, other] += input[rowIndex, column] * input[rowIndex, other];
            }
        }

        for (int column = 0; column < width; column++)
            matrix[column, column] += penalty;

        for (int column = 0; column < width; column++)
        {
            int pivot = column;
            double best = Math.Abs(matrix[column, column]);
            for (int rowIndex = column + 1; rowIndex < width; rowIndex++)
            {
                double value = Math.Abs(matrix[rowIndex, column]);
                if (value > best)
                {
                    best = value;
                    pivot = rowIndex;
                }
            }

            if (best < 0.000000000001)
                continue;
            if (pivot != column)
            {
                for (int other = column; other < width; other++)
                    (matrix[column, other], matrix[pivot, other]) = (matrix[pivot, other], matrix[column, other]);
                (answer[column], answer[pivot]) = (answer[pivot], answer[column]);
            }

            double divisor = matrix[column, column];
            for (int other = column; other < width; other++)
                matrix[column, other] /= divisor;
            answer[column] /= divisor;
            for (int rowIndex = 0; rowIndex < width; rowIndex++)
            {
                if (rowIndex == column)
                    continue;
                double factor = matrix[rowIndex, column];
                if (factor == 0)
                    continue;
                for (int other = column; other < width; other++)
                    matrix[rowIndex, other] -= factor * matrix[column, other];
                answer[rowIndex] -= factor * answer[column];
            }
        }

        return answer;
    }

    sealed record Row(long GameId, string Name, float Label, PlayerObject Player);

    sealed class Spec
    {
        public Spec(string key, string label, Func<PlayerObject, double> read)
        {
            Key = key;
            Label = label;
            Read = read;
        }

        public string Key { get; }
        public string Label { get; }
        public Func<PlayerObject, double> Read { get; }
    }
}
