using System.Text.Json;

namespace RLCoach.Frontend.Models;

public sealed class ReplayLibrary
{
    public List<ReplayFolder> Folders { get; set; } = [];
    public List<StoredReplay> Replays { get; set; } = [];
}

public sealed class ReplayFolder
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
}

public sealed class GroupGameStat
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string Map { get; set; } = "";
    public DateTime SavedAt { get; set; }
    public int BlueScore { get; set; }
    public int OrangeScore { get; set; }
    public List<GroupPlayerStat> Players { get; set; } = [];
}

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

public sealed class StoredReplay
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public DateTime SavedAt { get; set; }
    public long Length { get; set; }
    public long? FolderId { get; set; }
    public int? BlueScore { get; set; }
    public int? OrangeScore { get; set; }
    public string Playlist { get; set; } = "";
    public string Map { get; set; } = "";
    public double? DurationSeconds { get; set; }
    public string[] BluePlayers { get; set; } = [];
    public string[] OrangePlayers { get; set; } = [];
}

public sealed class ParsedMatch
{
    public string Name { get; set; } = "";
    public int BlueScore { get; set; }
    public int OrangeScore { get; set; }
    public string Playlist { get; set; } = "";
    public string Map { get; set; } = "";
    public double DurationSeconds { get; set; }
    public List<PlayerResult> Players { get; set; } = [];
}

public sealed class ReplayNotice
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public long ReplayId { get; set; }
    public DateTime At { get; set; }
}

public sealed class UploadResponse
{
    public List<StoredReplay> Saved { get; set; } = [];
    public List<string> Skipped { get; set; } = [];
    public List<string> Rejected { get; set; } = [];
}

public sealed class ApiMessage
{
    public string Message { get; set; } = "";
}

public sealed class WatcherStatus
{
    public bool Running { get; set; }
    public string Folder { get; set; } = "";
}

public sealed class PlayerResult
{
    public string Name { get; set; } = "";
    public int Team { get; set; }
    public bool Bot { get; set; }
    public Dictionary<string, JsonElement>? RecordedStats { get; set; }
    public OffenseStats Offense { get; set; } = new();
    public SpeedStats Speed { get; set; } = new();
    public BoostStats Boost { get; set; } = new();
    public BallControlStats BallControl { get; set; } = new();
    public ChallengeStats Challenges { get; set; } = new();
    public MovementStats Movement { get; set; } = new();
    public BoostStealingStats BoostStealing { get; set; } = new();
    public PositioningStats Positioning { get; set; } = new();
    public PositioningMistakeStats PositioningMistakes { get; set; } = new();
    public BadPlayStats BadPlay { get; set; } = new();
    public BoostMisuseStats BoostMisuse { get; set; } = new();
    public DisruptionStats Disruptions { get; set; } = new();
    public InefficiencyStats Inefficiency { get; set; } = new();
    public float SteeringSensitivity { get; set; }
    public CameraView Camera { get; set; } = new();
}

public sealed class CameraView
{
    public float Fov { get; set; }
    public float Height { get; set; }
    public float Pitch { get; set; }
    public float Distance { get; set; }
    public float Stiffness { get; set; }
    public float SwivelSpeed { get; set; }
    public float TransitionSpeed { get; set; }
}

public sealed class OffenseStats
{
    public int Score { get; set; }
    public int Shots { get; set; }
    public int Goals { get; set; }
    public int Assists { get; set; }
    public int Saves { get; set; }
    public int PassesGiven { get; set; }
    public int PassesReceived { get; set; }
}

public sealed class SpeedStats
{
    public double SupersonicSeconds { get; set; }
    public double BoostSpeedSeconds { get; set; }
    public double AverageSpeed { get; set; }
}

public sealed class BoostStats
{
    public double Average { get; set; }
    public double HighSeconds { get; set; }
}

public sealed class BallControlStats
{
    public double TimeOnBallSeconds { get; set; }
    public int BallTouches { get; set; }
    public int SelfTouches { get; set; }
}

public sealed class ChallengeStats
{
    public int FiftyFifties { get; set; }
    public int Interceptions { get; set; }
    public int DemosInflicted { get; set; }
}

public sealed class MovementStats
{
    public double DistanceTraveled { get; set; }
}

public sealed class BoostStealingStats
{
    public int SmallPickupsOffense { get; set; }
    public int LargePickupsOffense { get; set; }
}

public sealed class PositioningStats
{
    public double BehindBallSeconds { get; set; }
}

public sealed class PositioningMistakeStats
{
    public double BallDistance { get; set; }
    public double TooFarSeconds { get; set; }
    public double FurthestFromBallSeconds { get; set; }
    public double InsideOpponentGoalSeconds { get; set; }
}

public sealed class BadPlayStats
{
    public double InFrontOfBallSeconds { get; set; }
    public int PossessionLosses { get; set; }
}

public sealed class BoostMisuseStats
{
    public double LostOnGround { get; set; }
    public double LostWhileSupersonic { get; set; }
    public double LowSeconds { get; set; }
    public double OutOfBoostSeconds { get; set; }
}

public sealed class DisruptionStats
{
    public int DemosReceived { get; set; }
}

public sealed class InefficiencyStats
{
    public double SpeedStopSeconds { get; set; }
}

public sealed class CoachReport
{
    public string Player { get; set; } = "";
    public int Games { get; set; }
    public string ComparedWith { get; set; } = "";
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
    public string ComparedWith { get; set; } = "";
    public bool ModelReady { get; set; }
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

public sealed class AppSettingsModel
{
    public bool CoachMode { get; set; }
    public string Baseline { get; set; } = "lobby";
    public int NotePairs { get; set; } = 3;
    public bool RequireBalancedNotes { get; set; } = true;
    public string ActiveEquationId { get; set; } = "";
    public string LastModeFilter { get; set; } = "";
    public List<FeatureEquationModel> Equations { get; set; } = [];
    public TendencyModelDto? Tendency { get; set; }
}

public sealed class FeatureEquationModel
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public List<string> Features { get; set; } = [];
}

public sealed class TendencyModelDto
{
    public string Player { get; set; } = "";
    public string Target { get; set; } = "win";
    public string EquationId { get; set; } = "";
    public DateTime TrainedAt { get; set; }
    public int Games { get; set; }
    public int Rows { get; set; }
    public double Explained { get; set; }
    public List<TendencyWeightDto> Weights { get; set; } = [];
}

public sealed class TendencyWeightDto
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
