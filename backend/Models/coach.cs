using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using LLama;
using LLama.Common;
using LLama.Sampling;
using Microsoft.Extensions.Logging.Abstractions;

public sealed class CoachRequest
{
    public long[]? ReplayIds { get; set; }
    public string? Player { get; set; }
}

public sealed class CoachReport
{
    public string Player { get; set; } = "";
    public int Games { get; set; }
    public string ComparedWith { get; set; } = "the other players in these games";
    public bool ModelReady { get; set; }
    public string ModelNote { get; set; } = "";
    public List<CoachNote> Notes { get; set; } = [];
}

public sealed class CoachNote
{
    public string Title { get; set; } = "";
    public string Fact { get; set; } = "";
    public string Advice { get; set; } = "";
    public bool Strength { get; set; }
}

public sealed class CoachEvent
{
    public string Kind { get; set; } = "";
    public string Text { get; set; } = "";
    public string Title { get; set; } = "";
    public string Advice { get; set; } = "";
    public string Player { get; set; } = "";
    public int Games { get; set; }
    public string ModelNote { get; set; } = "";
    public string ComparedWith { get; set; } = "the other players in these games";
    public bool ModelReady { get; set; }
}

public static class ReplayCoach
{
    const string ModelFile = "qwen2.5-1.5b-instruct-q4_k_m.gguf";
    const long MinimumModelBytes = 900L * 1024 * 1024;

    static readonly Fact[] Facts =
    [
        new("attack", "Distance to the ball in the attacking third (uu)", false, player => player.Splits.AttackSeconds > 0 ? player.Splits.AttackDistance : null),
        new("middle", "Time ahead of the ball in the middle third (%)", false, player => player.Splits.MiddleSeconds > 0 ? player.Splits.MiddleAheadPercent : null),
        new("defend", "Distance to the ball in the defensive third (uu)", false, player => player.Splits.DefendSeconds > 0 ? player.Splits.DefendDistance : null),
        new("stretch", "Average stretch ahead of the ball (seconds)", false, player => player.Splits.StretchCount > 0 ? player.Splits.AverageStretch : null),
        new("chance", "Average shot chance quality (%)", true, player => player.Splits.ShotsRated > 0 ? player.Splits.ShotChance : null),
        new("score", "Score", true, player => player.Offense.Score),
        new("goals", "Goals", true, player => player.Offense.Goals),
        new("assists", "Assists", true, player => player.Offense.Assists),
        new("saves", "Saves", true, player => player.Offense.Saves),
        new("shots", "Shots", true, player => player.Offense.Shots),
        new("shooting", "Shooting percentage", true, player => player.Offense.Shots <= 0 ? null : 100.0 * player.Offense.Goals / player.Offense.Shots),
        new("passesGiven", "Passes given", true, player => player.Offense.PassesGiven),
        new("passesReceived", "Passes received", true, player => player.Offense.PassesReceived),
        new("supersonic", "Time at supersonic (seconds)", true, player => player.Speed.SupersonicSeconds),
        new("boostSpeed", "Time at boost speed (seconds)", true, player => player.Speed.BoostSpeedSeconds),
        new("averageSpeed", "Average speed (uu/s)", true, player => player.Speed.AverageSpeed),
        new("boostAverage", "Average boost", true, player => player.Boost.Average),
        new("highBoost", "Time on high boost (seconds)", true, player => player.Boost.HighSeconds),
        new("timeOnBall", "Time on the ball (seconds)", true, player => player.BallControl.TimeOnBallSeconds),
        new("ballTouches", "Ball touches", true, player => player.BallControl.BallTouches),
        new("selfTouches", "Self touches", true, player => player.BallControl.SelfTouches),
        new("fifties", "Fifty-fifties", true, player => player.Challenges.FiftyFifties),
        new("interceptions", "Interceptions", true, player => player.Challenges.Interceptions),
        new("demosInflicted", "Demos inflicted", true, player => player.Challenges.DemosInflicted),
        new("distance", "Distance traveled (uu)", true, player => player.Movement.DistanceTraveled),
        new("smallPads", "Small boost pads", true, player => player.BoostStealing.SmallPickupsOffense),
        new("largePads", "Large boost pads", true, player => player.BoostStealing.LargePickupsOffense),
        new("behindBall", "Time behind the ball (seconds)", true, player => player.Positioning.BehindBallSeconds),
        new("ballDistance", "Distance from the ball (uu)", false, player => player.PositioningMistakes.BallDistance),
        new("furthest", "Time furthest from the ball (seconds)", false, player => player.PositioningMistakes.FurthestFromBallSeconds),
        new("insideGoal", "Time in the opponent's goal (seconds)", false, player => player.PositioningMistakes.InsideOpponentGoalSeconds),
        new("inFront", "Time in front of the ball (seconds)", false, player => player.BadPlay.InFrontOfBallSeconds),
        new("possessionLosses", "Possession losses", false, player => player.BadPlay.PossessionLosses),
        new("boostLostGround", "Boost wasted on the ground", false, player => player.BoostMisuse.LostOnGround),
        new("boostLostSupersonic", "Boost wasted at top speed", false, player => player.BoostMisuse.LostWhileSupersonic),
        new("lowBoost", "Time on low boost (seconds)", false, player => player.BoostMisuse.LowSeconds),
        new("outOfBoost", "Time with no boost (seconds)", false, player => player.BoostMisuse.OutOfBoostSeconds),
        new("demosReceived", "Demos taken", false, player => player.Disruptions.DemosReceived),
        new("speedStop", "Time stopped (seconds)", false, player => player.Inefficiency.SpeedStopSeconds),
    ];

    public static async Task<CoachReport> Build(IReadOnlyList<long> ids, string? player, CancellationToken cancel)
    {
        var report = new CoachReport();
        var notes = new List<CoachNote>();
        await foreach (var evt in Watch(ids, player, cancel))
        {
            if (evt.Kind == "error")
                throw new CoachInputException(string.IsNullOrWhiteSpace(evt.Text) ? "The notes could not be written." : evt.Text);
            if (evt.Kind == "note")
                notes.Add(new CoachNote { Title = evt.Title, Advice = evt.Advice });
            if (evt.Kind == "done")
            {
                report.Player = evt.Player;
                report.Games = evt.Games;
                report.ModelNote = evt.ModelNote;
                report.ModelReady = evt.ModelReady;
                if (!string.IsNullOrWhiteSpace(evt.ComparedWith))
                    report.ComparedWith = evt.ComparedWith;
            }
        }

        report.Notes = notes;
        return report;
    }

    public static async IAsyncEnumerable<CoachEvent> Watch(IReadOnlyList<long> ids, string? player, [EnumeratorCancellation] CancellationToken cancel)
    {
        if (string.IsNullOrWhiteSpace(player))
        {
            yield return new CoachEvent { Kind = "error", Text = "Pick one player to write notes for." };
            yield break;
        }

        yield return new CoachEvent { Kind = "status", Text = "Reading the replays." };

        string name = player.Trim();
        var mine = new List<Sample>();
        var others = new List<Sample>();
        var failures = new List<string>();
        foreach (var id in ids)
        {
            cancel.ThrowIfCancellationRequested();
            if (!ReplayDatabase.TryRead(id, out var bytes))
            {
                failures.Add("Replay " + id + " is missing.");
                continue;
            }

            try
            {
                ReadGame(bytes, name, mine, others);
            }
            catch (Exception ex)
            {
                failures.Add("Replay " + id + " could not be read: " + ex.Message);
            }
        }

        if (mine.Count == 0)
        {
            yield return new CoachEvent { Kind = "error", Text = failures.FirstOrDefault() ?? "No games in this selection include " + name + "." };
            yield break;
        }

        if (others.Count == 0)
        {
            yield return new CoachEvent { Kind = "error", Text = "These games have no other players to compare with." };
            yield break;
        }

        var settings = AppSettingsStore.Load();
        var topics = Topics(name, mine, others, settings);
        if (topics.Lines.Count == 0)
        {
            yield return new CoachEvent { Kind = "error", Text = "These games did not produce statistics to write from." };
            yield break;
        }

        if (!TryModelPath(out _))
        {
            yield return new CoachEvent
            {
                Kind = "done",
                Player = name,
                Games = mine.Count,
                ModelReady = false,
                ModelNote = "The coaching model was not found in the app folder, so no notes were written."
            };
            yield break;
        }

        yield return new CoachEvent
        {
            Kind = "status",
            Text = LocalModel.IsReady
                ? "Writing the notes. This can take up to five minutes."
                : "Loading the coaching model. The first time can take a minute, and the notes can take up to five."
        };

        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        budget.CancelAfter(TimeSpan.FromMinutes(5));
        var deadline = DateTime.UtcNow.AddMinutes(5);
        var covered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var plan = Balance(topics.Lines, settings.NotePairs, settings.RequireBalancedNotes);
        int written = 0;
        bool failed = false;
        bool timedOut = false;
        foreach (var topic in plan)
        {
            if (timedOut)
                break;
            cancel.ThrowIfCancellationRequested();
            if (budget.IsCancellationRequested)
                break;
            if (written > 0)
                yield return new CoachEvent { Kind = "status", Text = "Writing the next note." };

            var already = covered.Where(item => !item.Equals(topic.Category, StringComparison.OrdinalIgnoreCase)).OrderBy(item => item, StringComparer.OrdinalIgnoreCase).ToList();
            string avoid = already.Count == 0
                ? ""
                : "Already covered: " + string.Join(", ", already) + ". Do not talk about those.\n";
            string prompt = topics.Header + "\n" + avoid + topic.Text + "\n\nThe only stat in this note is " + topic.Label + ".";
            var final = new CoachEvent();
            var attempt = 0;
            while (final.Kind != "note" && !failed && !timedOut)
            {
                attempt++;
                if (attempt > 1)
                    yield return new CoachEvent { Kind = "status", Text = "Rewriting that note so it stays on " + topic.Label + "." };
                var attemptNote = new CoachEvent();
                await foreach (var piece in WriteTopic(prompt, topic.Label, topic.Better, settings.CoachMode, budget.Token))
                {
                    if (piece.Kind == "timeout")
                    {
                        if (cancel.IsCancellationRequested)
                            throw new OperationCanceledException(cancel);
                        timedOut = true;
                        break;
                    }

                    if (piece.Kind == "error")
                    {
                        failed = true;
                        yield return piece;
                        break;
                    }

                    if (piece.Kind == "token")
                    {
                        yield return piece;
                        continue;
                    }

                    if (piece.Kind == "note")
                        attemptNote = piece;
                }

                if (failed || timedOut || attemptNote.Kind != "note")
                    break;
                bool drifted = OffTopic(attemptNote.Text, topic.Key) || WrongDirection(attemptNote.Text, topic.Better);
                bool outOfTime = attempt >= 4 || DateTime.UtcNow > deadline.AddSeconds(-20);
                if (drifted && !outOfTime)
                {
                    prompt += "\nThe last answer left " + topic.Label + ". Rewrite it and do not mention any other stat.";
                    continue;
                }

                final = attemptNote;
            }

            if (failed)
                break;
            if (final.Kind != "note")
                continue;
            yield return final;
            written++;
            covered.Add(topic.Category);
            Remember(final.Text, covered);

            if (failed)
                yield break;
        }

        if (written == 0)
        {
            yield return new CoachEvent
            {
                Kind = "done",
                Player = name,
                Games = mine.Count,
                ModelReady = false,
                ModelNote = timedOut
                    ? "The notes took longer than five minutes before one could be finished."
                    : plan.Count == 0
                        ? settings.RequireBalancedNotes
                            ? "These games did not have both a strength and a weakness to write about."
                            : "These games did not have a clear strength or weakness to write about."
                        : "The model returned no notes."
            };
            yield break;
        }

        string credit = settings.CoachMode
            ? "Coach mode notes. Written on this computer from the recorded statistics, lobby averages, and any trained equation weights. No pro average."
            : "These notes were written on this computer by the model included with BailScale, from the statistics and outliers in these games. The comparison is the other players in these games, not a pro average.";
        if (timedOut)
            credit += " Stopped at five minutes.";
        yield return new CoachEvent
        {
            Kind = "done",
            Player = name,
            Games = mine.Count,
            ModelReady = true,
            ModelNote = failures.Count == 0 ? credit : string.Join(" ", failures) + " " + credit
        };
    }

    static bool OffTopic(string text, string key)
    {
        (string Word, string[] Keys)[] owned =
        [
            ("goal", ["goals"]),
            ("shot", ["shots", "shooting", "chance"]),
            ("scoring", ["score", "goals", "shots", "shooting", "chance"]),
            ("save", ["saves"]),
            ("assist", ["assists"]),
            ("pass", ["passesGiven", "passesReceived"]),
            ("demo", ["demosInflicted", "demosReceived"]),
            ("intercept", ["interceptions"]),
            ("speed", ["averageSpeed", "boostSpeed", "supersonic", "speedStop"]),
            ("supersonic", ["supersonic"]),
            ("boost", ["boostAverage", "highBoost", "lowBoost", "outOfBoost", "boostLostGround", "boostLostSupersonic", "smallPads", "largePads", "boostSpeed"]),
            ("fifty", ["fifties"]),
            ("possession", ["possessionLosses", "timeOnBall"]),
            ("behind the ball", ["behindBall", "middle", "stretch"]),
            ("attacking", ["attack"]),
            ("defensive third", ["defend"]),
        ];
        foreach (var item in owned)
        {
            if (text.Contains(item.Word, StringComparison.OrdinalIgnoreCase) && !item.Keys.Contains(key))
                return true;
        }

        return key != "score" && Regex.IsMatch(text, @"\b(his|her|their|your) score\b", RegexOptions.IgnoreCase);
    }

    static bool WrongDirection(string text, bool better)
    {
        bool habit = Regex.IsMatch(text, "habit to try|to improve|should improve|focus on increasing|practice session|quality shots", RegexOptions.IgnoreCase);
        return better && habit;
    }

    static async IAsyncEnumerable<CoachEvent> WriteTopic(string prompt, string label, bool better, bool coachMode, [EnumeratorCancellation] CancellationToken cancel)
    {
        var buffer = new StringBuilder();
        var tokens = LocalModel.Tokens(LocalModel.Prompt(prompt, label, better, coachMode), cancel).GetAsyncEnumerator(cancel);
        Exception? fail = null;
        try
        {
            while (true)
            {
                bool more;
                try
                {
                    more = await tokens.MoveNextAsync();
                }
                catch (Exception ex)
                {
                    fail = ex;
                    break;
                }

                if (!more)
                    break;
                buffer.Append(tokens.Current);
                yield return new CoachEvent { Kind = "token", Text = tokens.Current };
            }
        }
        finally
        {
            await tokens.DisposeAsync();
        }

        if (fail is OperationCanceledException)
        {
            yield return new CoachEvent { Kind = "timeout" };
            yield break;
        }
        if (fail is not null)
        {
            yield return new CoachEvent { Kind = "error", Text = "The model could not write the notes (" + fail.Message + ")." };
            yield break;
        }

        string written = LocalModel.Finish(buffer.ToString());
        if (written.Length == 0)
            yield break;
        var note = NoteFrom(written);
        yield return new CoachEvent { Kind = "note", Title = note.Title, Advice = note.Advice, Text = written };
    }

    static void ReadGame(byte[] bytes, string name, List<Sample> mine, List<Sample> others)
    {
        var temp = Path.Combine(Path.GetTempPath(), "bailscale-" + Guid.NewGuid().ToString("N") + ".replay");
        try
        {
            File.WriteAllBytes(temp, bytes);
            var replay = RocketRP.Replay.Deserialize(temp, true, false);
            var overview = ReplayDatabase.Overview(replay);
            foreach (var player in PlayerStats.Collect(replay))
            {
                if (string.IsNullOrWhiteSpace(player.Name) || player.Team is not (0 or 1))
                    continue;
                var sample = Sample.From(player, overview);
                if (string.Equals(player.Name, name, StringComparison.OrdinalIgnoreCase))
                    mine.Add(sample);
                else
                    others.Add(sample);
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

    static readonly Dictionary<string, string> FactCategory = new(StringComparer.Ordinal)
    {
        ["attack"] = "Offense",
        ["middle"] = "Positioning",
        ["defend"] = "Defense",
        ["stretch"] = "Positioning",
        ["chance"] = "Scoring",
        ["score"] = "Scoring",
        ["goals"] = "Scoring",
        ["assists"] = "Offense",
        ["saves"] = "Defense",
        ["shots"] = "Scoring",
        ["shooting"] = "Scoring",
        ["passesGiven"] = "Offense",
        ["passesReceived"] = "Offense",
        ["supersonic"] = "Movement",
        ["boostSpeed"] = "Movement",
        ["averageSpeed"] = "Movement",
        ["boostAverage"] = "Boost",
        ["highBoost"] = "Boost",
        ["timeOnBall"] = "Offense",
        ["ballTouches"] = "Offense",
        ["selfTouches"] = "Possession",
        ["fifties"] = "Possession",
        ["interceptions"] = "Defense",
        ["demosInflicted"] = "Offense",
        ["distance"] = "Movement",
        ["smallPads"] = "Boost",
        ["largePads"] = "Boost",
        ["behindBall"] = "Positioning",
        ["ballDistance"] = "Positioning",
        ["furthest"] = "Positioning",
        ["insideGoal"] = "Positioning",
        ["inFront"] = "Positioning",
        ["possessionLosses"] = "Possession",
        ["boostLostGround"] = "Boost",
        ["boostLostSupersonic"] = "Boost",
        ["lowBoost"] = "Boost",
        ["outOfBoost"] = "Boost",
        ["demosReceived"] = "Defense",
        ["speedStop"] = "Movement",
    };

    static readonly (string Category, string Word)[] Mentions =
    [
        ("Scoring", "goal"),
        ("Scoring", "shooting"),
        ("Scoring", "shot chance"),
        ("Offense", "assist"),
        ("Offense", "pass"),
        ("Offense", "attacking"),
        ("Defense", "save"),
        ("Defense", "defensive"),
        ("Defense", "intercept"),
        ("Movement", "speed"),
        ("Movement", "supersonic"),
        ("Movement", "distance traveled"),
        ("Positioning", "behind the ball"),
        ("Positioning", "in front"),
        ("Positioning", "from the ball"),
        ("Positioning", "middle third"),
        ("Positioning", "furthest"),
        ("Boost", "boost pad"),
        ("Boost", "no boost"),
        ("Boost", "low boost"),
        ("Boost", "average boost"),
        ("Boost", "wasted"),
        ("Possession", "possession"),
        ("Possession", "fifty"),
    ];

    static (string Header, List<Topic> Lines) Topics(string name, List<Sample> mine, List<Sample> others, AppSettings settings)
    {
        var all = mine.Concat(others).ToList();
        var byPlayer = all.GroupBy(sample => sample.Name, StringComparer.OrdinalIgnoreCase).ToList();
        var allowed = AppSettingsStore.ActiveFeatureKeys(settings);
        var allowSet = allowed is null ? null : new HashSet<string>(allowed, StringComparer.OrdinalIgnoreCase);
        var tendency = settings.Tendency is not null
            && string.Equals(settings.Tendency.Player, name, StringComparison.OrdinalIgnoreCase)
            ? settings.Tendency.Weights.ToDictionary(item => item.Key, item => item.Share, StringComparer.OrdinalIgnoreCase)
            : null;
        var lines = new List<Topic>();
        foreach (var fact in Facts)
        {
            if (allowSet is not null && !allowSet.Contains(fact.Key))
                continue;

            double? player = Mean(mine, fact.Key);
            IEnumerable<Sample> baselineRows = settings.Baseline switch
            {
                "winners" => all.Where(sample => sample.Won),
                "losers" => all.Where(sample => sample.Lost),
                _ => others
            };
            double? rest = Mean(baselineRows, fact.Key);
            if (player is null || rest is null)
                continue;

            var means = new List<double>();
            foreach (var group in byPlayer)
            {
                double? mean = Mean(group, fact.Key);
                if (mean is not null)
                    means.Add(mean.Value);
            }

            double z = Z(means, player.Value);
            bool outlier = Math.Abs(z) >= 1.5;
            string category = FactCategory.TryGetValue(fact.Key, out var categoryName) ? categoryName : "Other";
            bool tied = Math.Abs(player.Value - rest.Value) < 0.0001;
            bool better = !tied && (fact.HigherIsBetter ? player.Value > rest.Value : player.Value < rest.Value);
            if (tied)
                continue;
            double score = Math.Abs(z);
            if (tendency is not null && tendency.TryGetValue(fact.Key, out var share))
                score = Math.Abs(z) * (1.0 + share / 25.0);
            string text = Line(fact, player.Value, rest.Value, z, outlier, all, settings.Baseline);
            if (tendency is not null && tendency.TryGetValue(fact.Key, out var trainedShare))
                text += " Trained equation share for this player: " + trainedShare.ToString("0.0", CultureInfo.InvariantCulture) + "%.";
            lines.Add(new Topic(fact.Key, fact.Label, category, better, score, outlier, text));
        }

        string mode = mine.Select(sample => sample.Mode).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1 ? mine[0].Mode : "";
        string word = mine.Count == 1 ? "game" : "games";
        string games = string.IsNullOrEmpty(mode) ? mine.Count + " " + word : mine.Count + " " + mode + " " + word;
        int wins = mine.Count(sample => sample.Won);
        int losses = mine.Count(sample => sample.Lost);
        string compare = settings.Baseline switch
        {
            "winners" => "Compare with winners in these games.",
            "losers" => "Compare with losers in these games.",
            _ => "Compare only with the other players in these games."
        };
        string header = "Player: " + name + "\nGames: " + games + "\nRecord in these games: " + wins + " wins, " + losses + " losses.\nThere is no pro average. " + compare;
        return (header, lines.OrderByDescending(line => line.Z).ToList());
    }

    static List<Topic> Balance(List<Topic> pool, int pairs, bool requireBalanced)
    {
        pairs = Math.Clamp(pairs, 1, 3);
        var positives = pool.Where(topic => topic.Better).OrderByDescending(topic => topic.Z).ToList();
        var negatives = pool.Where(topic => !topic.Better).OrderByDescending(topic => topic.Z).ToList();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var plan = new List<Topic>();
        if (requireBalanced)
        {
            for (int pair = 0; pair < pairs; pair++)
            {
                var worse = Take(negatives, used);
                var better = Take(positives, used);
                if (worse is null || better is null)
                    break;
                plan.Add(worse);
                plan.Add(better);
            }

            return plan;
        }

        var mixed = pool.OrderByDescending(topic => topic.Z).ToList();
        for (int i = 0; i < pairs * 2 && mixed.Count > 0; i++)
        {
            var next = Take(mixed, used);
            if (next is null)
                break;
            plan.Add(next);
        }

        return plan;
    }

    static Topic? Take(List<Topic> side, HashSet<string> used)
    {
        if (side.Count == 0)
            return null;
        int index = side.FindIndex(topic => !used.Contains(topic.Category));
        if (index < 0)
            index = 0;
        var topic = side[index];
        side.RemoveAt(index);
        used.Add(topic.Category);
        return topic;
    }

    static void Remember(string text, HashSet<string> covered)
    {
        foreach (var mention in Mentions)
        {
            if (text.Contains(mention.Word, StringComparison.OrdinalIgnoreCase))
                covered.Add(mention.Category);
        }
    }

    static string Line(Fact fact, double player, double rest, double z, bool outlier, List<Sample> all, string baseline = "lobby")
    {
        bool better = fact.HigherIsBetter ? player > rest : player < rest;
        bool level = Math.Abs(player - rest) < 0.0001;
        string peer = baseline switch
        {
            "winners" => "winners",
            "losers" => "losers",
            _ => "other players"
        };
        string standing = level ? "Level with the " + peer + "." : better ? "This player is better than the " + peer + "." : "This player is worse than the " + peer + ".";
        string way = fact.HigherIsBetter ? "Higher is better." : "Lower is better.";
        string mark = outlier ? "Outlier. " : "Largest difference, not an outlier. ";
        var text = new StringBuilder();
        text.Append(mark).Append(fact.Label).Append(": this player ").Append(Num(player));
        text.Append(", ").Append(peer).Append(' ').Append(Num(rest));
        text.Append(". z ").Append(z.ToString("0.0", CultureInfo.InvariantCulture)).Append(" says how unusual the stat is, and is not the stat itself. ");
        text.Append(way).Append(' ').Append(standing);

        double? winners = Mean(all.Where(sample => sample.Won), fact.Key);
        double? losers = Mean(all.Where(sample => sample.Lost), fact.Key);
        if (winners is not null && losers is not null)
        {
            bool winnersBetter = fact.HigherIsBetter ? winners > losers : winners < losers;
            text.Append(winnersBetter ? " Winners in these games are better on this stat (" : " Winners in these games are not better on this stat (");
            text.Append(Num(winners.Value)).Append(" versus ").Append(Num(losers.Value)).Append(" for players who lost).");
        }

        return text.ToString();
    }

    static double? Mean(IEnumerable<Sample> rows, string key)
    {
        var values = new List<double>();
        foreach (var row in rows)
        {
            if (row.Values.TryGetValue(key, out var value))
                values.Add(value);
        }

        return values.Count == 0 ? null : values.Average();
    }

    static double Z(List<double> means, double player)
    {
        if (means.Count == 0)
            return 0;
        double mean = means.Average();
        double variance = means.Average(value => (value - mean) * (value - mean));
        double deviation = Math.Sqrt(variance);
        return deviation < 0.0001 ? 0 : (player - mean) / deviation;
    }

    static string Num(double value) =>
        Math.Abs(value) >= 100
            ? value.ToString("0", CultureInfo.InvariantCulture)
            : value.ToString("0.0", CultureInfo.InvariantCulture);

    static CoachNote NoteFrom(string text)
    {
        text = text.Trim();
        var match = Regex.Match(text, @"^(?i)(?:\*\*)?\s*Title\s*:\s*(.+?)(?:\*\*)?(?:\r?\n|$)");
        if (!match.Success)
            return new CoachNote { Title = "Note", Advice = text };

        string title = match.Groups[1].Value.Trim().Trim('*', ' ');
        string body = text[match.Length..].Trim().Trim('*', ' ');
        var kept = new List<string>();
        foreach (var raw in body.Replace("\r\n", "\n").Split('\n'))
        {
            string line = raw.Trim();
            if (kept.Count == 0 && Regex.IsMatch(line, @"^(?i)(coaching note|short title)\s*:"))
            {
                string rest = Regex.Replace(line, @"^(?i)(coaching note|short title)\s*:\s*", "").Trim();
                if (rest.Length > 0)
                    kept.Add(rest);
                continue;
            }
            kept.Add(raw);
        }
        body = string.Join("\n", kept).Trim();
        if (title.Length == 0 || body.Length == 0)
            return new CoachNote { Title = "Note", Advice = text };
        return new CoachNote { Title = title, Advice = body };
    }

    static bool TryModelPath(out string path)
    {
        foreach (var candidate in new[]
        {
            Path.Combine(AppContext.BaseDirectory, "models", ModelFile),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Data", "models", ModelFile))
        })
        {
            if (File.Exists(candidate) && new FileInfo(candidate).Length >= MinimumModelBytes)
            {
                path = candidate;
                return true;
            }
        }

        path = "";
        return false;
    }

    sealed class Sample
    {
        public string Name = "";
        public bool Won;
        public bool Lost;
        public string Mode = "";
        public Dictionary<string, double> Values = new(StringComparer.Ordinal);

        public static Sample From(PlayerObject player, MatchOverview overview)
        {
            bool won = player.Team == 0
                ? overview.BlueScore > overview.OrangeScore
                : player.Team == 1 && overview.OrangeScore > overview.BlueScore;
            bool lost = player.Team == 0
                ? overview.BlueScore < overview.OrangeScore
                : player.Team == 1 && overview.OrangeScore < overview.BlueScore;
            string mode = overview.Playlist.Split('·', ' ')[0].Trim();
            if (!mode.Contains('v', StringComparison.Ordinal))
                mode = "";
            var sample = new Sample { Name = player.Name ?? "", Won = won, Lost = lost, Mode = mode };
            foreach (var fact in Facts)
            {
                double? value = fact.Read(player);
                if (value is null || double.IsNaN(value.Value) || double.IsInfinity(value.Value))
                    continue;
                sample.Values[fact.Key] = value.Value;
            }

            return sample;
        }
    }

    sealed record Topic(string Key, string Label, string Category, bool Better, double Z, bool Outlier, string Text);

    sealed class Fact(string key, string label, bool higherIsBetter, Func<PlayerObject, double?> read)
    {
        public string Key { get; } = key;
        public string Label { get; } = label;
        public bool HigherIsBetter { get; } = higherIsBetter;
        public Func<PlayerObject, double?> Read { get; } = read;
    }
}

public sealed class CoachInputException(string message) : Exception(message);

static class LocalModel
{
    static readonly SemaphoreSlim Gate = new(1, 1);
    static LLamaWeights? weights;
    static StatelessExecutor? executor;

    public static bool IsReady => executor is not null;

    public static string Finish(string text) => Clean(text);

    public static async IAsyncEnumerable<string> Tokens(string sheet, [EnumeratorCancellation] CancellationToken cancel)
    {
        var parameters = new InferenceParams
        {
            MaxTokens = 400,
            AntiPrompts = ["<|im_end|>", "<|im_start|>"],
            SamplingPipeline = new DefaultSamplingPipeline { Temperature = 0.1f }
        };

        await Gate.WaitAsync(cancel);
        try
        {
            await foreach (var token in Ready().InferAsync(sheet, parameters, cancel))
                yield return token;
        }
        finally
        {
            Gate.Release();
        }
    }

    static StatelessExecutor Ready()
    {
        if (executor is not null)
            return executor;

        var path = Path.Combine(AppContext.BaseDirectory, "models", "qwen2.5-1.5b-instruct-q4_k_m.gguf");
        if (!File.Exists(path) || new FileInfo(path).Length < 900L * 1024 * 1024)
            path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Data", "models", "qwen2.5-1.5b-instruct-q4_k_m.gguf"));

        var parameters = new ModelParams(path)
        {
            ContextSize = 4096,
            GpuLayerCount = 0,
            BatchSize = 256,
            UBatchSize = 256
        };
        weights = LLamaWeights.LoadFromFile(parameters);
        executor = new StatelessExecutor(weights, parameters, NullLogger.Instance)
        {
            ApplyTemplate = true,
            SystemMessage = "You write one Rocket League note about one stat. Use only the numbers you are given. Never mention a different stat, a rank, or a pro average."
        };
        return executor;
    }

    public static string Prompt(string sheet, string label, bool better, bool coachMode = false)
    {
        if (coachMode)
        {
            string standing = better ? "above" : "below";
            return "Write one analytical note about " + label + " only. Do not mention any other stat.\n"
                + "Coach mode: raw and precise. Cite the player value, the comparison average, the gap or z, and why this stat was selected if a trained share is present.\n"
                + "Do not invent a number, rank, or pro average. z is not the stat.\n"
                + "Explain the feedback. State that the player is " + standing + " the comparison on " + label + " and what that means in these games only.\n"
                + "The first line is Title: and a short title. Then two or three sentences. No markdown and no bullet list.\n"
                + "Do not write motivational filler.\n\n"
                + sheet;
        }

        string ending = better
            ? "This player is better at " + label + ". Say what to keep doing. Do not write a habit to try, and do not tell them to improve."
            : "This player is worse at " + label + ". End with one habit for " + label + " only.";
        return "Write one note about " + label + " only. Do not mention any other stat.\n"
            + "Use only the numbers in the stat line. Do not invent a number or a pro average. z is not the stat.\n"
            + "The first line is Title: and a short title. Then two or three sentences. No markdown and no bullet list.\n"
            + ending + "\n\n"
            + sheet;
    }

    static string Clean(string text)
    {
        text = text.Replace("<|im_end|>", " ").Replace("<|im_start|>", " ").Replace("**", "").Replace("__", "").Trim();
        return text.Length < 20 ? "" : text;
    }
}
