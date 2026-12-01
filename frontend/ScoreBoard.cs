namespace RLCoach.Frontend;

public sealed class ScoreBoardPlayer
{
    public string Name { get; init; } = "";
    public int Team { get; init; }
    public int Games { get; init; }
    public Dictionary<string, double> Values { get; init; } = new(StringComparer.Ordinal);
}

public static class ScoreBoard
{
    public sealed record Stat(string Key, string Label, bool HigherIsBetter);

    public static readonly Stat[] Positive =
    [
        new("goals", "Goals", true),
        new("assists", "Assists", true),
        new("saves", "Saves", true),
        new("supersonic", "Supersonic", true),
        new("boostSpeed", "Boost speed", true),
        new("timeOnBall", "Time on ball", true),
        new("ballTouches", "Ball touches", true),
        new("distance", "Distance traveled", true),
        new("averageSpeed", "Average speed", true),
        new("boostAverage", "Average boost", true),
        new("boostHigh", "High boost", true),
        new("passesGiven", "Passes given", true),
        new("fifties", "50/50s", true),
        new("interceptions", "Interceptions", true),
        new("selfTouches", "Self touches", true),
        new("passesReceived", "Passes received", true),
        new("behindBall", "Time behind the ball", true),
        new("demosInflicted", "Demos inflicted", true),
        new("smallPads", "Small boost pads", true),
        new("largePads", "Large boost pads", true)
    ];

    public static readonly Stat[] Negative =
    [
        new("ballDistance", "Distance from the ball", false),
        new("furthest", "Time furthest from the ball", false),
        new("boostLostGround", "Boost wasted on ground", false),
        new("inFront", "Time in front of the ball", false),
        new("demosReceived", "Demos taken", false),
        new("possessionLosses", "Possession losses", false),
        new("boostLostSupersonic", "Boost wasted at top speed", false),
        new("inOpponentGoal", "Time in opponent's goal", false),
        new("outOfBoost", "Time with no boost", false),
        new("boostLow", "Time on low boost", false),
        new("slow", "Time stopped", false)
    ];

    public static IEnumerable<Stat> All => Positive.Concat(Negative);
}
