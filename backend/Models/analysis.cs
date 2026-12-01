using RocketRP;

public sealed class AnalysisRequest
{
    public long[]? ReplayIds { get; set; }
    public long? FolderId { get; set; }
}

public static class ReplayAnalysis
{
    const double FullGameSeconds = 300;

    static readonly StatDef[] Catalog =
    [
        new("goals", "Goals", "Offense", true, false),
        new("assists", "Assists", "Offense", true, false),
        new("saves", "Saves", "Offense", true, false),
        new("passesGiven", "Passes Given", "Offense", true, false),
        new("passesReceived", "Passes Received", "Offense", true, false),
        new("supersonic", "Time at supersonic", "Speed", true, false),
        new("boostSpeed", "Time at boost speed", "Speed", true, false),
        new("averageSpeed", "Average speed", "Speed", true, true),
        new("boostAverage", "Average boost", "Boost", true, true),
        new("highBoost", "Time on high boost", "Boost", true, false),
        new("timeOnBall", "Time on the ball", "Ball Control", true, false),
        new("ballTouches", "Ball Touches", "Ball Control", true, false),
        new("selfTouches", "Self Touches", "Ball Control", true, false),
        new("fifties", "Fifty-Fifties", "Challenges", true, false),
        new("interceptions", "Interceptions", "Challenges", true, false),
        new("demosInflicted", "Demos Inflicted", "Challenges", true, false),
        new("distance", "Distance traveled", "Movement", true, false),
        new("smallPads", "Small boost pads", "Boost Stealing", true, false),
        new("largePads", "Large boost pads", "Boost Stealing", true, false),
        new("behindBall", "Time behind the ball", "Positioning", true, false),
        new("ballDistance", "Distance from the ball", "Positioning Mistakes", false, true),
        new("furthest", "Time furthest from the ball", "Positioning Mistakes", false, false),
        new("insideGoal", "Time in the opponent's goal", "Positioning Mistakes", false, false),
        new("inFront", "Time in front of the ball", "Bad Play", false, false),
        new("possessionLosses", "Possession losses", "Bad Play", false, false),
        new("boostLostGround", "Boost wasted on the ground", "Boost Misuse", false, false),
        new("boostLostSupersonic", "Boost wasted at top speed", "Boost Misuse", false, false),
        new("lowBoost", "Time on low boost", "Boost Misuse", false, false),
        new("outOfBoost", "Time with no boost", "Boost Misuse", false, false),
        new("demosReceived", "Demos taken", "Disruptions", false, false),
        new("speedStop", "Time stopped", "Inefficiency", false, false),
    ];

    public static AnalysisReport Build(IReadOnlyList<long> ids)
    {
        var slices = new List<GameSlice>();
        var failures = new List<string>();
        foreach (var id in ids)
        {
            if (!ReplayDatabase.TryRead(id, out var bytes))
            {
                failures.Add("Replay " + id + " is missing.");
                continue;
            }

            try
            {
                slices.Add(ReadSlice(id, bytes));
            }
            catch (Exception ex)
            {
                failures.Add("Replay " + id + " could not be read: " + ex.Message);
            }
        }

        return Aggregate(slices, failures);
    }

    static GameSlice ReadSlice(long id, byte[] bytes)
    {
        var temp = Path.Combine(Path.GetTempPath(), "bailscale-" + Guid.NewGuid().ToString("N") + ".replay");
        try
        {
            File.WriteAllBytes(temp, bytes);
            var replay = Replay.Deserialize(temp, true, false);
            var overview = ReplayDatabase.Overview(replay);
            var trace = new ReplayTrace();
            var players = PlayerStats.Collect(replay, trace);
            return new GameSlice(id, overview, players, trace);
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

    static AnalysisReport Aggregate(List<GameSlice> slices, List<string> failures)
    {
        var perPlayer = new Dictionary<string, PlayerBucket>(StringComparer.OrdinalIgnoreCase);
        var games = new List<AnalysisGame>();
        var shots = new List<AnalysisShot>();
        var marks = new List<AnalysisMark>();
        var samples = new List<AnalysisSample>();
        var passCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var giveCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var padCounts = new Dictionary<string, PadBucket>(StringComparer.OrdinalIgnoreCase);
        var routeCounts = new Dictionary<string, RouteBucket>(StringComparer.OrdinalIgnoreCase);
        var heat = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase);

        foreach (var slice in slices)
        {
            double scale = slice.Duration > 1 && slice.Duration < FullGameSeconds
                ? FullGameSeconds / slice.Duration
                : 1;
            var gamePlayers = new List<AnalysisGamePlayer>();
            foreach (var player in slice.Players)
            {
                if (string.IsNullOrWhiteSpace(player.Name))
                    continue;
                var raw = Values(player);
                var scaled = new Dictionary<string, double>(StringComparer.Ordinal);
                foreach (var stat in Catalog)
                    scaled[stat.Key] = stat.Rate ? raw[stat.Key] : raw[stat.Key] * scale;

                bool won = player.Team == 0
                    ? slice.BlueScore > slice.OrangeScore
                    : player.Team == 1 && slice.OrangeScore > slice.BlueScore;
                if (!perPlayer.TryGetValue(player.Name, out var bucket))
                {
                    bucket = new PlayerBucket { Name = player.Name };
                    perPlayer[player.Name] = bucket;
                }

                bucket.Games++;
                if (won)
                    bucket.Wins++;
                bucket.Team = player.Team;
                foreach (var stat in Catalog)
                    bucket.Sums[stat.Key] = bucket.Sums.GetValueOrDefault(stat.Key) + scaled[stat.Key];

                gamePlayers.Add(new AnalysisGamePlayer
                {
                    Name = player.Name,
                    Team = player.Team,
                    Won = won,
                    Stats = scaled
                });
            }

            foreach (var (name, grid) in slice.Trace.Heat)
            {
                if (!heat.TryGetValue(name, out var total))
                {
                    total = new int[ReplayTrace.Cells];
                    heat[name] = total;
                }

                for (int i = 0; i < ReplayTrace.Cells; i++)
                    total[i] += grid[i];
            }

            foreach (var shot in slice.Trace.Shots)
            {
                shots.Add(new AnalysisShot
                {
                    GameId = slice.Id,
                    Game = slice.Name,
                    Player = shot.Player,
                    Time = shot.Time,
                    X = shot.X,
                    Y = shot.Y,
                    Speed = Math.Round(shot.Speed, 1),
                    Boost = Math.Round(shot.Boost, 1),
                    Defenders = shot.Defenders,
                    Goal = shot.Goal,
                    ExpectedGoals = Math.Round(ExpectedGoals(shot), 3)
                });
            }

            foreach (var mark in slice.Trace.Marks)
            {
                marks.Add(new AnalysisMark
                {
                    GameId = slice.Id,
                    Player = mark.Player,
                    Time = mark.Time,
                    Kind = mark.Kind,
                    Boost = Math.Round(mark.Boost, 1)
                });
            }

            foreach (var sample in slice.Trace.Samples)
            {
                samples.Add(new AnalysisSample
                {
                    GameId = slice.Id,
                    Player = sample.Player,
                    Time = sample.Time,
                    Boost = Math.Round(sample.Boost, 1),
                    Speed = Math.Round(sample.Speed, 1)
                });
            }

            foreach (var link in slice.Trace.Links)
            {
                var key = link.From + "\u001f" + link.To;
                if (link.Pass)
                    passCounts[key] = passCounts.GetValueOrDefault(key) + 1;
                else
                    giveCounts[key] = giveCounts.GetValueOrDefault(key) + 1;
            }

            foreach (var pad in slice.Trace.Pads)
            {
                int x = (int)Math.Round(pad.X / 250.0) * 250;
                int y = (int)Math.Round(pad.Y / 250.0) * 250;
                var key = pad.Player + "\u001f" + x + "\u001f" + y + "\u001f" + pad.Big;
                if (!padCounts.TryGetValue(key, out var bucket))
                {
                    bucket = new PadBucket { Player = pad.Player, X = x, Y = y, Big = pad.Big };
                    padCounts[key] = bucket;
                }

                bucket.Count++;
            }

            foreach (var route in slice.Trace.Routes)
            {
                int x1 = (int)Math.Round(route.X1 / 400.0) * 400;
                int y1 = (int)Math.Round(route.Y1 / 400.0) * 400;
                int x2 = (int)Math.Round(route.X2 / 400.0) * 400;
                int y2 = (int)Math.Round(route.Y2 / 400.0) * 400;
                var key = route.Player + "\u001f" + x1 + "\u001f" + y1 + "\u001f" + x2 + "\u001f" + y2;
                if (!routeCounts.TryGetValue(key, out var bucket))
                {
                    bucket = new RouteBucket { Player = route.Player, X1 = x1, Y1 = y1, X2 = x2, Y2 = y2 };
                    routeCounts[key] = bucket;
                }

                bucket.Count++;
            }

            games.Add(new AnalysisGame
            {
                Id = slice.Id,
                Name = slice.Name,
                Map = slice.Map,
                Duration = Math.Round(slice.Duration, 1),
                BlueScore = slice.BlueScore,
                OrangeScore = slice.OrangeScore,
                Players = gamePlayers
            });
        }

        var names = perPlayer.Keys.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToList();
        var means = new Dictionary<string, double>(StringComparer.Ordinal);
        var deviations = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var stat in Catalog)
        {
            var values = names.Select(name => Average(perPlayer[name], stat.Key)).ToList();
            double mean = values.Count == 0 ? 0 : values.Average();
            double variance = values.Count == 0 ? 0 : values.Average(value => (value - mean) * (value - mean));
            means[stat.Key] = mean;
            deviations[stat.Key] = Math.Sqrt(variance);
        }

        var players = new List<AnalysisPlayer>();
        foreach (var name in names)
        {
            var bucket = perPlayer[name];
            var compares = new List<AnalysisCompare>();
            var signed = new List<double>();
            foreach (var stat in Catalog)
            {
                double value = Average(bucket, stat.Key);
                double mean = means[stat.Key];
                double deviation = deviations[stat.Key];
                double z = deviation < 0.0001 ? 0 : (value - mean) / deviation;
                if (mean > 0.0001)
                {
                    double ratio = value / mean;
                    signed.Add(stat.Positive ? ratio - 1 : 1 - ratio);
                }

                compares.Add(new AnalysisCompare
                {
                    Key = stat.Key,
                    Label = stat.Label,
                    Group = stat.Group,
                    Positive = stat.Positive,
                    Value = Math.Round(value, 2),
                    Average = Math.Round(mean, 2),
                    Z = Math.Round(z, 2),
                    Outlier = Math.Abs(z) >= 1.5
                });
            }

            double score = signed.Count == 0 ? 60 : 60 + 20 * signed.Average();
            int[] grid = heat.TryGetValue(name, out var cells) ? cells : new int[ReplayTrace.Cells];
            players.Add(new AnalysisPlayer
            {
                Name = bucket.Name,
                Games = bucket.Games,
                Wins = bucket.Wins,
                Team = bucket.Team,
                Score = Math.Round(score, 1),
                Compares = compares,
                Heat = grid,
                HeatMax = grid.Length == 0 ? 0 : grid.Max()
            });
        }

        return new AnalysisReport
        {
            Failures = failures,
            HeatWidth = ReplayTrace.Width,
            HeatHeight = ReplayTrace.Height,
            Games = games,
            Players = players,
            Shots = shots,
            Marks = marks,
            Samples = samples,
            Passes = Edges(passCounts, true),
            Giveaways = Edges(giveCounts, false),
            Pads = padCounts.Values.Select(pad => new AnalysisPad
            {
                Player = pad.Player,
                X = pad.X,
                Y = pad.Y,
                Big = pad.Big,
                Count = pad.Count
            }).ToList(),
            Routes = routeCounts.Values
                .OrderByDescending(route => route.Count)
                .Take(400)
                .Select(route => new AnalysisRoute
                {
                    Player = route.Player,
                    X1 = route.X1,
                    Y1 = route.Y1,
                    X2 = route.X2,
                    Y2 = route.Y2,
                    Count = route.Count
                }).ToList()
        };
    }

    static double ExpectedGoals(ShotMark shot) =>
        ShotChance(shot.Distance, shot.Angle, shot.Speed, shot.Boost, shot.Defenders);

    internal static double ShotChance(double distance, double angle, double speed, double boost, int defenders)
    {
        double z = 1.35
            - 0.00095 * distance
            - 1.7 * angle
            + 0.00028 * Math.Min(speed, 4000)
            + 0.011 * boost
            - 0.5 * defenders;
        double probability = 1.0 / (1.0 + Math.Exp(-z));
        return Math.Clamp(probability, 0.01, 0.92);
    }

    static double Average(PlayerBucket bucket, string key) =>
        bucket.Games == 0 ? 0 : bucket.Sums.GetValueOrDefault(key) / bucket.Games;

    static List<AnalysisEdge> Edges(Dictionary<string, int> counts, bool pass) =>
        counts.Select(pair =>
        {
            var parts = pair.Key.Split('\u001f');
            return new AnalysisEdge { From = parts[0], To = parts[1], Count = pair.Value, Pass = pass };
        }).OrderByDescending(edge => edge.Count).ToList();

    static Dictionary<string, double> Values(PlayerObject player) => new(StringComparer.Ordinal)
    {
        ["goals"] = player.Offense.Goals,
        ["assists"] = player.Offense.Assists,
        ["saves"] = player.Offense.Saves,
        ["passesGiven"] = player.Offense.PassesGiven,
        ["passesReceived"] = player.Offense.PassesReceived,
        ["supersonic"] = player.Speed.SupersonicSeconds,
        ["boostSpeed"] = player.Speed.BoostSpeedSeconds,
        ["averageSpeed"] = player.Speed.AverageSpeed,
        ["boostAverage"] = player.Boost.Average,
        ["highBoost"] = player.Boost.HighSeconds,
        ["timeOnBall"] = player.BallControl.TimeOnBallSeconds,
        ["ballTouches"] = player.BallControl.BallTouches,
        ["selfTouches"] = player.BallControl.SelfTouches,
        ["fifties"] = player.Challenges.FiftyFifties,
        ["interceptions"] = player.Challenges.Interceptions,
        ["demosInflicted"] = player.Challenges.DemosInflicted,
        ["distance"] = player.Movement.DistanceTraveled,
        ["smallPads"] = player.BoostStealing.SmallPickupsOffense,
        ["largePads"] = player.BoostStealing.LargePickupsOffense,
        ["behindBall"] = player.Positioning.BehindBallSeconds,
        ["ballDistance"] = player.PositioningMistakes.BallDistance,
        ["furthest"] = player.PositioningMistakes.FurthestFromBallSeconds,
        ["insideGoal"] = player.PositioningMistakes.InsideOpponentGoalSeconds,
        ["inFront"] = player.BadPlay.InFrontOfBallSeconds,
        ["possessionLosses"] = player.BadPlay.PossessionLosses,
        ["boostLostGround"] = player.BoostMisuse.LostOnGround,
        ["boostLostSupersonic"] = player.BoostMisuse.LostWhileSupersonic,
        ["lowBoost"] = player.BoostMisuse.LowSeconds,
        ["outOfBoost"] = player.BoostMisuse.OutOfBoostSeconds,
        ["demosReceived"] = player.Disruptions.DemosReceived,
        ["speedStop"] = player.Inefficiency.SpeedStopSeconds
    };

    sealed record StatDef(string Key, string Label, string Group, bool Positive, bool Rate);

    sealed class GameSlice
    {
        public GameSlice(long id, MatchOverview overview, List<PlayerObject> players, ReplayTrace trace)
        {
            Id = id;
            Name = string.IsNullOrWhiteSpace(overview.Name) ? "Replay " + id : overview.Name;
            Map = overview.Map;
            Duration = overview.DurationSeconds;
            BlueScore = overview.BlueScore;
            OrangeScore = overview.OrangeScore;
            Players = players;
            Trace = trace;
        }

        public long Id { get; }
        public string Name { get; }
        public string Map { get; }
        public double Duration { get; }
        public int BlueScore { get; }
        public int OrangeScore { get; }
        public List<PlayerObject> Players { get; }
        public ReplayTrace Trace { get; }
    }

    sealed class PlayerBucket
    {
        public string Name { get; set; } = "";
        public int Team { get; set; }
        public int Games { get; set; }
        public int Wins { get; set; }
        public Dictionary<string, double> Sums { get; } = new(StringComparer.Ordinal);
    }

    sealed class PadBucket
    {
        public string Player { get; set; } = "";
        public int X { get; set; }
        public int Y { get; set; }
        public bool Big { get; set; }
        public int Count { get; set; }
    }

    sealed class RouteBucket
    {
        public string Player { get; set; } = "";
        public int X1 { get; set; }
        public int Y1 { get; set; }
        public int X2 { get; set; }
        public int Y2 { get; set; }
        public int Count { get; set; }
    }
}

public sealed class AnalysisReport
{
    public List<string> Failures { get; set; } = [];
    public int HeatWidth { get; set; }
    public int HeatHeight { get; set; }
    public List<AnalysisGame> Games { get; set; } = [];
    public List<AnalysisPlayer> Players { get; set; } = [];
    public List<AnalysisShot> Shots { get; set; } = [];
    public List<AnalysisMark> Marks { get; set; } = [];
    public List<AnalysisSample> Samples { get; set; } = [];
    public List<AnalysisEdge> Passes { get; set; } = [];
    public List<AnalysisEdge> Giveaways { get; set; } = [];
    public List<AnalysisPad> Pads { get; set; } = [];
    public List<AnalysisRoute> Routes { get; set; } = [];
}

public sealed class AnalysisGame
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string Map { get; set; } = "";
    public double Duration { get; set; }
    public int BlueScore { get; set; }
    public int OrangeScore { get; set; }
    public List<AnalysisGamePlayer> Players { get; set; } = [];
}

public sealed class AnalysisGamePlayer
{
    public string Name { get; set; } = "";
    public int Team { get; set; }
    public bool Won { get; set; }
    public Dictionary<string, double> Stats { get; set; } = new();
}

public sealed class AnalysisPlayer
{
    public string Name { get; set; } = "";
    public int Games { get; set; }
    public int Wins { get; set; }
    public int Team { get; set; }
    public double Score { get; set; }
    public List<AnalysisCompare> Compares { get; set; } = [];
    public int[] Heat { get; set; } = [];
    public int HeatMax { get; set; }
}

public sealed class AnalysisCompare
{
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public string Group { get; set; } = "";
    public bool Positive { get; set; }
    public double Value { get; set; }
    public double Average { get; set; }
    public double Z { get; set; }
    public bool Outlier { get; set; }
}

public sealed class AnalysisShot
{
    public long GameId { get; set; }
    public string Game { get; set; } = "";
    public string Player { get; set; } = "";
    public float Time { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public double Speed { get; set; }
    public double Boost { get; set; }
    public int Defenders { get; set; }
    public bool Goal { get; set; }
    public double ExpectedGoals { get; set; }
}

public sealed class AnalysisMark
{
    public long GameId { get; set; }
    public string Player { get; set; } = "";
    public float Time { get; set; }
    public string Kind { get; set; } = "";
    public double Boost { get; set; }
}

public sealed class AnalysisSample
{
    public long GameId { get; set; }
    public string Player { get; set; } = "";
    public float Time { get; set; }
    public double Boost { get; set; }
    public double Speed { get; set; }
}

public sealed class AnalysisEdge
{
    public string From { get; set; } = "";
    public string To { get; set; } = "";
    public int Count { get; set; }
    public bool Pass { get; set; }
}

public sealed class AnalysisPad
{
    public string Player { get; set; } = "";
    public int X { get; set; }
    public int Y { get; set; }
    public bool Big { get; set; }
    public int Count { get; set; }
}

public sealed class AnalysisRoute
{
    public string Player { get; set; } = "";
    public int X1 { get; set; }
    public int Y1 { get; set; }
    public int X2 { get; set; }
    public int Y2 { get; set; }
    public int Count { get; set; }
}
