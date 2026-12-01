namespace RLCoach.Frontend;

public static class StatText
{
    // A car tops out at 2,300 unreal units per second.
    public const double MaxSpeedUu = 2300;
    const double UuPerMeter = 100;

    public static string SpeedNumber(double uuPerSecond) => uuPerSecond.ToString("0");

    public static double PercentOfMaxValue(double uuPerSecond) => uuPerSecond / MaxSpeedUu * 100;

    public static string PercentOfMax(double uuPerSecond) => $"{PercentOfMaxValue(uuPerSecond):0}%";

    public static string Distance(double uu)
    {
        double meters = uu / UuPerMeter;
        if (meters >= 1000)
            return $"{meters / 1000:0.00} km";
        if (meters >= 100)
            return $"{meters:0} m";
        return $"{meters:0.0} m";
    }

    public static string Meters(double uu)
    {
        double meters = uu / UuPerMeter;
        return meters >= 10 ? $"{meters:0} m" : $"{meters:0.0} m";
    }

    public static string Clock(double seconds)
    {
        if (seconds < 0)
            seconds = 0;
        int total = (int)Math.Round(seconds);
        int hours = total / 3600;
        int minutes = total % 3600 / 60;
        int secs = total % 60;
        return hours > 0
            ? $"{hours}:{minutes:00}:{secs:00}"
            : $"{minutes}:{secs:00}";
    }

    public static string Percent(double value) => $"{value:0}%";

    public static string BoostSpent(double amount) => $"{amount:0} boost";

    public static bool TryFormat(string key, double value, out string text)
    {
        text = key switch
        {
            "averageSpeed" => SpeedNumber(value),
            "distance" => Distance(value),
            "ballDistance" => Meters(value),
            "boostAverage" => Percent(value),
            "boostLostGround" or "boostLostSupersonic" => BoostSpent(value),
            "supersonic" or "boostSpeed" or "highBoost" or "boostHigh" or "timeOnBall"
                or "behindBall" or "furthest" or "insideGoal" or "inOpponentGoal"
                or "inFront" or "lowBoost" or "boostLow" or "outOfBoost" or "speedStop"
                or "slow" or "tooFar" => Clock(value),
            _ => ""
        };
        return text.Length > 0;
    }
}
