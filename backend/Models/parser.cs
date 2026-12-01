using System.Reflection;
using RocketRP;
using RocketRP.Actors.Core;
using RocketRP.Actors.Engine;
using RocketRP.Actors.TAGame;
using RocketRP.DataTypes;

public class PlayerObject
{
    public string Name { get; set; } = "";
    public int Team { get; set; }
    public bool Bot { get; set; }
    public Dictionary<string, object?> RecordedStats { get; set; } = [];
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
    public FieldSplits Splits { get; set; } = new();
}

public class FieldSplits
{
    public double AttackDistance { get; set; }
    public double AttackSeconds { get; set; }
    public double DefendDistance { get; set; }
    public double DefendSeconds { get; set; }
    public double MiddleAheadPercent { get; set; }
    public double MiddleSeconds { get; set; }
    public double AverageStretch { get; set; }
    public int StretchCount { get; set; }
    public double ShotChance { get; set; }
    public int ShotsRated { get; set; }
}

public class CameraView
{
    public float Fov { get; set; }
    public float Height { get; set; }
    public float Pitch { get; set; }
    public float Distance { get; set; }
    public float Stiffness { get; set; }
    public float SwivelSpeed { get; set; }
    public float TransitionSpeed { get; set; }
}

public class OffenseStats
{
    public int Score { get; set; }
    public int Shots { get; set; }
    public int Goals { get; set; }
    public int Assists { get; set; }
    public int Saves { get; set; }
    public int PassesGiven { get; set; }
    public int PassesReceived { get; set; }
}

public class SpeedStats
{
    public double SupersonicSeconds { get; set; }
    public double BoostSpeedSeconds { get; set; }
    public double AverageSpeed { get; set; }
}

public class BoostStats
{
    public double Average { get; set; }
    public double HighSeconds { get; set; }
}

public class BallControlStats
{
    public double TimeOnBallSeconds { get; set; }
    public int BallTouches { get; set; }
    public int SelfTouches { get; set; }
}

public class ChallengeStats
{
    public int FiftyFifties { get; set; }
    public int Interceptions { get; set; }
    public int DemosInflicted { get; set; }
}

public class MovementStats
{
    public double DistanceTraveled { get; set; }
}

public class BoostStealingStats
{
    public int SmallPickupsOffense { get; set; }
    public int LargePickupsOffense { get; set; }
}

public class PositioningStats
{
    public double BehindBallSeconds { get; set; }
}

public class PositioningMistakeStats
{
    public double BallDistance { get; set; }
    public double TooFarSeconds { get; set; }
    public double FurthestFromBallSeconds { get; set; }
    public double InsideOpponentGoalSeconds { get; set; }
}

public class BadPlayStats
{
    public double InFrontOfBallSeconds { get; set; }
    public int PossessionLosses { get; set; }
}

public class BoostMisuseStats
{
    public double LostOnGround { get; set; }
    public double LostWhileSupersonic { get; set; }
    public double LowSeconds { get; set; }
    public double OutOfBoostSeconds { get; set; }
}

public class DisruptionStats
{
    public int DemosReceived { get; set; }
}

public class InefficiencyStats
{
    public double SpeedStopSeconds { get; set; }
}

public static class PlayerStats
{
    const float SupersonicUu = 2200f;
    const float BoostSpeedUu = 1410f;
    const float StopSpeedUu = 300f;
    const float FarUu = 3500f;
    const float GoalLineUu = 5120f;
    const float GoalHalfWidthUu = 893f;
    const float BigPadUu = 400f;
    const float HighBoost = 75f;
    const float LowBoost = 25f;
    const float FiftyWindow = 0.75f;
    const float MaxPossession = 8f;

    static readonly (float X, float Y)[] BigPads =
    [
        (3072f, -4096f),
        (-3072f, -4096f),
        (3584f, 0f),
        (-3584f, 0f),
        (3072f, 4096f),
        (-3072f, 4096f),
    ];

    public static List<PlayerObject> Collect(Replay replay, ReplayTrace? trace = null)
    {
        var header = replay.Properties as Replay_Soccar_TA;
        var teamByName = new Dictionary<string, int>(StringComparer.Ordinal);
        if (header?.PlayerStats is not null)
        {
            foreach (var stats in header.PlayerStats)
            {
                if (!string.IsNullOrEmpty(stats.Name))
                    teamByName[stats.Name] = stats.Team;
            }
        }

        var players = new Dictionary<int, Accumulator>();
        var bodies = new Dictionary<int, BodyState>();
        var ballChannels = new HashSet<int>();
        var componentCar = new Dictionary<int, int>();
        var lastBoost = new Dictionary<int, float>();
        var lastPickup = new Dictionary<int, byte>();
        int? lastTouchPri = null;
        float lastTouchTime = 0f;
        float lastFrameTime = 0f;
        int ballChannel = -1;
        float unrealPerUnit = 1f;
        bool scaleKnown = false;
        float rawBallX = 0f, rawBallY = 0f, rawBallVx = 0f, rawBallVy = 0f;

        foreach (var frame in replay.Frames)
        {
            if (frame.Time > 0f)
                lastFrameTime = frame.Time;

            foreach (var update in frame.ActorUpdates)
            {
                int channel = update.ChannelId;
                if (update.State == ChannelState.Close)
                {
                    bodies.Remove(channel);
                    ballChannels.Remove(channel);
                    if (ballChannel == channel)
                        ballChannel = -1;
                    continue;
                }

                if (update.State == ChannelState.Open && update.Actor is RBActor_TA)
                {
                    bodies[channel] = new BodyState { Position = update.InitialPosition };
                    if (update.Actor is Ball_TA)
                    {
                        ballChannels.Add(channel);
                        ballChannel = channel;
                    }
                }

                if (update.ActorSnapshot is RBActor_TA body && Updated(update, "ReplicatedRBState"))
                {
                    if (!bodies.TryGetValue(channel, out var state))
                    {
                        state = new BodyState();
                        bodies[channel] = state;
                    }
                    state.Position = body.ReplicatedRBState.Position;
                    state.Velocity = body.ReplicatedRBState.LinearVelocity;
                    if (update.Actor is Ball_TA || ballChannels.Contains(channel))
                    {
                        ballChannels.Add(channel);
                        ballChannel = channel;
                        rawBallX = state.Position.X;
                        rawBallY = state.Position.Y;
                        rawBallVx = state.Velocity.X;
                        rawBallVy = state.Velocity.Y;
                    }
                    NoteScale(state.Position, ref unrealPerUnit, ref scaleKnown);
                }

                if (update.ActorSnapshot is Vehicle_TA vehicle && Updated(update, "bDriving") && bodies.TryGetValue(channel, out var drivingBody))
                    drivingBody.Driving = vehicle.bDriving;

                if (update.ActorSnapshot is Car_TA car && Updated(update, "PlayerReplicationInfo") && bodies.TryGetValue(channel, out var linkedBody))
                {
                    if (ChannelOf(car.PlayerReplicationInfo) is int priChannel)
                    {
                        linkedBody.PriChannel = priChannel;
                        linkedBody.HasPri = true;
                        Ensure(players, priChannel).HadCar = true;
                    }
                }

                if (update.Actor is PRI_TA priActor)
                {
                    var acc = Ensure(players, channel);
                    acc.Pri = priActor;
                    if (priActor.bIsSpectator || priActor.bOnlySpectator)
                        acc.Spectator = true;
                    RememberTeam(acc, priActor, teamByName);
                    RememberCamera(acc, priActor.CameraSettings, priActor.SteeringSensitivity, true);
                }

                if (update.ActorSnapshot is PRI_TA priSettings)
                {
                    var acc = Ensure(players, channel);
                    if (Updated(update, "CameraSettings"))
                        RememberCamera(acc, priSettings.CameraSettings, 0, false);
                    if (Updated(update, "SteeringSensitivity"))
                        RememberCamera(acc, default, priSettings.SteeringSensitivity, true);
                }

                if (update.Actor is CameraSettingsActor_TA cameraOpen && ChannelOf(cameraOpen.PRI) is int cameraPri)
                    RememberCamera(Ensure(players, cameraPri), cameraOpen.ProfileSettings, 0, false);

                if (update.ActorSnapshot is CameraSettingsActor_TA cameraSnap && Updated(update, "ProfileSettings") && ChannelOf(cameraSnap.PRI) is int cameraPriSnap)
                    RememberCamera(Ensure(players, cameraPriSnap), cameraSnap.ProfileSettings, 0, false);

                if (update.ActorSnapshot is PRI_TA priFlag && (Updated(update, "bIsSpectator") || Updated(update, "bOnlySpectator")))
                {
                    var acc = Ensure(players, channel);
                    if (priFlag.bIsSpectator || priFlag.bOnlySpectator)
                        acc.Spectator = true;
                }

                if (update.ActorSnapshot is PRI_TA goalSnap && Updated(update, "MatchGoals"))
                {
                    var acc = Ensure(players, channel);
                    if (goalSnap.MatchGoals > acc.SeenGoals)
                    {
                        acc.SeenGoals = goalSnap.MatchGoals;
                        trace?.MarkGoal(channel, frame.Time, rawBallX * unrealPerUnit, rawBallY * unrealPerUnit, acc.HasBoost ? acc.BoostPercent : 33f);
                    }
                }

                if (update.ActorSnapshot is PRI_TA assistSnap && Updated(update, "MatchAssists"))
                {
                    var acc = Ensure(players, channel);
                    if (assistSnap.MatchAssists > acc.SeenAssists)
                    {
                        acc.SeenAssists = assistSnap.MatchAssists;
                        trace?.AddMark(channel, frame.Time, "assist", acc.BoostPercent);
                    }
                }

                if (update.ActorSnapshot is PRI_TA demoSnap && Updated(update, "MatchDemolishes"))
                {
                    var acc = Ensure(players, channel);
                    if (demoSnap.MatchDemolishes > acc.SeenDemos)
                    {
                        acc.SeenDemos = demoSnap.MatchDemolishes;
                        trace?.AddMark(channel, frame.Time, "demo", acc.BoostPercent);
                    }
                }

                if (update.ActorSnapshot is PRI_TA priSnap && Updated(update, "BallTouches"))
                {
                    var acc = Ensure(players, channel);
                    if (priSnap.BallTouches > acc.LastBallTouches)
                    {
                        RegisterTouch(channel, frame.Time);
                        acc.LastBallTouches = priSnap.BallTouches;
                    }
                }

                if (update.ActorSnapshot is CarComponent_TA component && Updated(update, "Vehicle"))
                {
                    if (ChannelOf(component.Vehicle) is int carChannel)
                        componentCar[channel] = carChannel;
                }

                if (update.ActorSnapshot is CarComponent_Boost_TA boost && Updated(update, "ReplicatedBoost"))
                    ApplyBoost(channel, boost);

                if (update.ActorSnapshot is VehiclePickup_Boost_TA pad && Updated(update, "NewReplicatedPickupData"))
                    ApplyPickup(channel, pad);
            }

            float weight = frame.Delta > 0f && frame.Delta <= 0.5f ? frame.Delta : 0f;
            if (weight <= 0f || !scaleKnown || !bodies.TryGetValue(ballChannel, out var ballBody))
                continue;

            int furthestPri = -1;
            float furthest = -1f;
            foreach (var (channel, body) in bodies)
            {
                if (!body.HasPri || ballChannels.Contains(channel) || !players.TryGetValue(body.PriChannel, out var acc))
                    continue;

                float speed = Length(body.Velocity) * unrealPerUnit;
                float carX = body.Position.X * unrealPerUnit;
                float carY = body.Position.Y * unrealPerUnit;
                float ballX = ballBody.Position.X * unrealPerUnit;
                float ballY = ballBody.Position.Y * unrealPerUnit;
                float dx = carX - ballX;
                float dy = carY - ballY;
                float dz = (body.Position.Z - ballBody.Position.Z) * unrealPerUnit;
                float distance = MathF.Sqrt(dx * dx + dy * dy + dz * dz);

                acc.SpeedSum += speed * weight;
                acc.SpeedTime += weight;
                acc.Distance += speed * weight;
                if (trace is not null && !acc.Spectator)
                {
                    PaintHeat(acc, carX, carY);
                    if (frame.Time - acc.LastSample >= 4f)
                    {
                        acc.LastSample = frame.Time;
                        trace.AddSample(body.PriChannel, frame.Time, acc.BoostPercent, speed);
                    }
                }
                if (speed >= SupersonicUu)
                    acc.SupersonicSeconds += weight;
                else if (speed >= BoostSpeedUu)
                    acc.BoostSpeedSeconds += weight;
                if (speed < StopSpeedUu)
                    acc.SpeedStopSeconds += weight;

                if (acc.HasBoost)
                {
                    float percent = acc.BoostPercent;
                    acc.BoostSum += percent * weight;
                    acc.BoostTime += weight;
                    if (percent >= HighBoost)
                        acc.HighBoostSeconds += weight;
                    else if (percent < 1f)
                        acc.OutOfBoostSeconds += weight;
                    else if (percent < LowBoost)
                        acc.LowBoostSeconds += weight;
                }

                acc.BallDistanceSum += distance * weight;
                acc.BallDistanceTime += weight;
                if (distance >= FarUu)
                    acc.TooFarSeconds += weight;
                bool behind = acc.Team == 0 ? carY < ballY : acc.Team == 1 && carY > ballY;
                bool ahead = acc.Team == 0 ? carY > ballY : acc.Team == 1 && carY < ballY;
                if (behind)
                    acc.BehindSeconds += weight;
                if (ahead)
                {
                    acc.InFrontSeconds += weight;
                    if (!acc.StretchOpen)
                    {
                        acc.StretchOpen = true;
                        acc.StretchCount++;
                    }

                    acc.StretchSeconds += weight;
                }
                else
                    acc.StretchOpen = false;

                if (acc.Team is 0 or 1)
                {
                    float ballAlong = acc.Team == 0 ? ballY : -ballY;
                    if (ballAlong > GoalLineUu / 3f)
                    {
                        acc.AttackDistanceSum += distance * weight;
                        acc.AttackDistanceTime += weight;
                    }
                    else if (ballAlong < -GoalLineUu / 3f)
                    {
                        acc.DefendDistanceSum += distance * weight;
                        acc.DefendDistanceTime += weight;
                    }
                    else
                    {
                        acc.MiddleSeconds += weight;
                        if (ahead)
                            acc.MiddleAheadSeconds += weight;
                    }
                }

                bool inOpponentGoal = acc.Team == 0
                    ? carY > GoalLineUu && MathF.Abs(carX) < GoalHalfWidthUu
                    : acc.Team == 1 && carY < -GoalLineUu && MathF.Abs(carX) < GoalHalfWidthUu;
                if (inOpponentGoal)
                    acc.InsideOpponentGoalSeconds += weight;

                if (distance > furthest)
                {
                    furthest = distance;
                    furthestPri = body.PriChannel;
                }
            }

            if (furthestPri >= 0)
                players[furthestPri].FurthestSeconds += weight;
        }

        if (lastTouchPri is int tail
            && players.TryGetValue(tail, out var tailPlayer)
            && lastFrameTime - lastTouchTime is float remain
            && remain > 0f
            && remain < MaxPossession)
        {
            tailPlayer.TimeOnBall += remain;
        }

        var results = new List<PlayerObject>();
        foreach (var acc in players.Values)
        {
            var pri = acc.Pri;
            if (pri is null || acc.Spectator || pri.bIsSpectator || pri.bOnlySpectator || string.IsNullOrEmpty(pri.PlayerName))
                continue;

            ReplayPlayerStats? box = null;
            if (header?.PlayerStats is not null)
            {
                foreach (var stats in header.PlayerStats)
                {
                    if (stats.Name == pri.PlayerName)
                    {
                        box = stats;
                        break;
                    }
                }
            }

            bool played = acc.HadCar && acc.Distance > 100
                || pri.BallTouches > 0
                || pri.MatchGoals > 0
                || pri.MatchAssists > 0
                || pri.MatchSaves > 0
                || pri.MatchDemolishes > 0
                || (box?.Score ?? 0) != 0
                || (box?.Shots ?? 0) != 0
                || (box?.Goals ?? 0) != 0
                || (box?.Assists ?? 0) != 0
                || (box?.Saves ?? 0) != 0;
            if (!played)
                continue;

            results.Add(new PlayerObject
            {
                Name = pri.PlayerName,
                Team = box?.Team ?? (acc.Team < 0 ? 0 : acc.Team),
                Bot = box?.bBot ?? pri.bBot,
                RecordedStats = ReadRecorded(pri),
                Offense = new OffenseStats
                {
                    Score = box?.Score ?? 0,
                    Shots = box?.Shots ?? 0,
                    Goals = Math.Max(pri.MatchGoals, box?.Goals ?? 0),
                    Assists = Math.Max(pri.MatchAssists, box?.Assists ?? 0),
                    Saves = Math.Max(pri.MatchSaves, box?.Saves ?? 0),
                    PassesGiven = acc.PassesGiven,
                    PassesReceived = acc.PassesReceived,
                },
                Speed = new SpeedStats
                {
                    SupersonicSeconds = Round(acc.SupersonicSeconds),
                    BoostSpeedSeconds = Round(acc.BoostSpeedSeconds),
                    AverageSpeed = Round(acc.SpeedTime > 0 ? acc.SpeedSum / acc.SpeedTime : 0),
                },
                Boost = new BoostStats
                {
                    Average = Round(acc.BoostTime > 0 ? acc.BoostSum / acc.BoostTime : 0),
                    HighSeconds = Round(acc.HighBoostSeconds),
                },
                BallControl = new BallControlStats
                {
                    TimeOnBallSeconds = Round(acc.TimeOnBall),
                    BallTouches = pri.BallTouches,
                    SelfTouches = acc.SelfTouches,
                },
                Challenges = new ChallengeStats
                {
                    FiftyFifties = acc.FiftyFifties,
                    Interceptions = acc.Interceptions,
                    DemosInflicted = Math.Max(pri.MatchDemolishes, pri.CarDemolitions),
                },
                Movement = new MovementStats
                {
                    DistanceTraveled = Round(acc.Distance),
                },
                BoostStealing = new BoostStealingStats
                {
                    SmallPickupsOffense = acc.SmallPickupsOffense,
                    LargePickupsOffense = acc.LargePickupsOffense,
                },
                Positioning = new PositioningStats
                {
                    BehindBallSeconds = Round(acc.BehindSeconds),
                },
                PositioningMistakes = new PositioningMistakeStats
                {
                    BallDistance = Round(acc.BallDistanceTime > 0 ? acc.BallDistanceSum / acc.BallDistanceTime : 0),
                    TooFarSeconds = Round(acc.TooFarSeconds),
                    FurthestFromBallSeconds = Round(acc.FurthestSeconds),
                    InsideOpponentGoalSeconds = Round(acc.InsideOpponentGoalSeconds),
                },
                BadPlay = new BadPlayStats
                {
                    InFrontOfBallSeconds = Round(acc.InFrontSeconds),
                    PossessionLosses = acc.PossessionLosses,
                },
                BoostMisuse = new BoostMisuseStats
                {
                    LostOnGround = Round(acc.BoostLostGround),
                    LostWhileSupersonic = Round(acc.BoostLostSupersonic),
                    LowSeconds = Round(acc.LowBoostSeconds),
                    OutOfBoostSeconds = Round(acc.OutOfBoostSeconds),
                },
                Disruptions = new DisruptionStats
                {
                    DemosReceived = pri.MatchTimesDemolished,
                },
                Splits = new FieldSplits
                {
                    AttackDistance = Round(acc.AttackDistanceTime > 0 ? acc.AttackDistanceSum / acc.AttackDistanceTime : 0),
                    AttackSeconds = Round(acc.AttackDistanceTime),
                    DefendDistance = Round(acc.DefendDistanceTime > 0 ? acc.DefendDistanceSum / acc.DefendDistanceTime : 0),
                    DefendSeconds = Round(acc.DefendDistanceTime),
                    MiddleAheadPercent = Round(acc.MiddleSeconds > 0 ? 100.0 * acc.MiddleAheadSeconds / acc.MiddleSeconds : 0),
                    MiddleSeconds = Round(acc.MiddleSeconds),
                    AverageStretch = Round(acc.StretchCount > 0 ? acc.StretchSeconds / acc.StretchCount : 0),
                    StretchCount = acc.StretchCount,
                    ShotChance = Round(acc.ChanceCount > 0 ? 100.0 * acc.ChanceSum / acc.ChanceCount : 0),
                    ShotsRated = acc.ChanceCount,
                },
                SteeringSensitivity = acc.HasSteering ? acc.Steering : acc.Camera.FOV > 1f ? 1f : 0f,
                Camera = new CameraView
                {
                    Fov = acc.Camera.FOV,
                    Height = acc.Camera.Height,
                    Pitch = acc.Camera.Pitch,
                    Distance = acc.Camera.Distance,
                    Stiffness = acc.Camera.Stiffness,
                    SwivelSpeed = acc.Camera.SwivelSpeed,
                    TransitionSpeed = acc.Camera.TransitionSpeed,
                },
                Inefficiency = new InefficiencyStats
                {
                    SpeedStopSeconds = Round(acc.SpeedStopSeconds),
                },
            });
        }

        results.Sort((a, b) =>
        {
            int team = a.Team.CompareTo(b.Team);
            return team != 0 ? team : string.Compare(a.Name, b.Name, StringComparison.Ordinal);
        });
        if (trace is not null)
            PublishTrace(players, trace);
        return results;

        void RegisterTouch(int channel, float time)
        {
            var current = players[channel];
            if (lastTouchPri is int previous && players.TryGetValue(previous, out var prior))
            {
                float held = time - lastTouchTime;
                if (held > 0f && held < MaxPossession)
                    prior.TimeOnBall += held;

                if (previous == channel)
                {
                    current.SelfTouches++;
                }
                else if (prior.Team >= 0 && current.Team >= 0 && prior.Team == current.Team)
                {
                    prior.PassesGiven++;
                    current.PassesReceived++;
                    trace?.AddLink(previous, channel, true);
                }
                else if (prior.Team >= 0 && current.Team >= 0)
                {
                    prior.PossessionLosses++;
                    current.Interceptions++;
                    trace?.AddLink(previous, channel, false);
                    if (held >= 0f && held <= FiftyWindow)
                    {
                        prior.FiftyFifties++;
                        current.FiftyFifties++;
                    }
                }
            }

            NoteShot(channel, time);
            lastTouchPri = channel;
            lastTouchTime = time;
        }

        void PublishTrace(Dictionary<int, Accumulator> source, ReplayTrace target)
        {
            var names = new Dictionary<int, string>();
            foreach (var (channel, acc) in source)
            {
                if (acc.Spectator || acc.Pri is null || string.IsNullOrWhiteSpace(acc.Pri.PlayerName))
                    continue;
                names[channel] = acc.Pri.PlayerName;
                if (acc.Heat is null)
                    continue;
                if (!target.Heat.TryGetValue(acc.Pri.PlayerName, out var grid))
                {
                    grid = new int[ReplayTrace.Cells];
                    target.Heat[acc.Pri.PlayerName] = grid;
                }

                for (int i = 0; i < ReplayTrace.Cells; i++)
                    grid[i] += acc.Heat[i];
            }

            string Name(int channel) => names.TryGetValue(channel, out var name) ? name : "";
            target.Shots.RemoveAll(shot => string.IsNullOrEmpty(shot.Player = Name(shot.Channel)));
            target.Pads.RemoveAll(pad => string.IsNullOrEmpty(pad.Player = Name(pad.Channel)));
            target.Marks.RemoveAll(mark => string.IsNullOrEmpty(mark.Player = Name(mark.Channel)));
            target.Samples.RemoveAll(sample => string.IsNullOrEmpty(sample.Player = Name(sample.Channel)));
            target.Links.RemoveAll(link =>
            {
                link.From = Name(link.FromChannel);
                link.To = Name(link.ToChannel);
                return link.From.Length == 0 || link.To.Length == 0;
            });
            target.Routes.RemoveAll(route => string.IsNullOrEmpty(route.Player = Name(route.Channel)));
        }

        void PaintHeat(Accumulator acc, float x, float y)
        {
            acc.Heat ??= new int[ReplayTrace.Cells];
            int ix = (int)((x + 4096f) / 8192f * ReplayTrace.Width);
            int iy = (int)((y + 5120f) / 10240f * ReplayTrace.Height);
            if (ix < 0 || iy < 0 || ix >= ReplayTrace.Width || iy >= ReplayTrace.Height)
                return;
            acc.Heat[iy * ReplayTrace.Width + ix]++;
        }

        void NoteShot(int channel, float time)
        {
            if (!players.TryGetValue(channel, out var acc) || acc.Spectator || acc.Team is not (0 or 1))
                return;

            float scale = unrealPerUnit;
            float x = rawBallX * scale;
            float y = rawBallY * scale;
            float vx = rawBallVx * scale;
            float vy = rawBallVy * scale;
            float attack = acc.Team == 0 ? 1f : -1f;
            float toward = vy * attack;
            if (toward < 900f)
                return;

            float depth = attack * GoalLineUu - y * attack;
            if (depth < 80f || depth > 8000f)
                return;

            float lateral = MathF.Abs(x);
            float angle = MathF.Atan(lateral / MathF.Max(depth, 80f));
            if (angle > 1.15f)
                return;

            int defenders = 0;
            foreach (var (bodyChannel, body) in bodies)
            {
                if (!body.HasPri || ballChannels.Contains(bodyChannel) || !players.TryGetValue(body.PriChannel, out var other))
                    continue;
                if (other.Team == acc.Team || other.Spectator)
                    continue;
                float ox = body.Position.X * scale;
                float oy = body.Position.Y * scale;
                float ahead = (oy - y) * attack;
                if (ahead < 0f || ahead > depth)
                    continue;
                if (MathF.Abs(ox - x) < 1100f)
                    defenders++;
            }

            float speed = MathF.Sqrt(vx * vx + vy * vy);
            float boost = acc.HasBoost ? acc.BoostPercent : 33f;
            float shotDistance = MathF.Sqrt(lateral * lateral + depth * depth);
            acc.ChanceSum += ReplayAnalysis.ShotChance(shotDistance, angle, speed, boost, defenders);
            acc.ChanceCount++;
            if (trace is null)
                return;

            trace.AddShot(new ShotMark
            {
                Channel = channel,
                Time = time,
                X = x,
                Y = y,
                Speed = speed,
                Boost = boost,
                Distance = shotDistance,
                Angle = angle,
                Defenders = defenders
            });
        }

        void ApplyBoost(int channel, CarComponent_Boost_TA boost)
        {
            if (!componentCar.TryGetValue(channel, out int carChannel))
            {
                if (ChannelOf(boost.Vehicle) is not int direct)
                    return;
                carChannel = direct;
            }
            if (!bodies.TryGetValue(carChannel, out var body) || !body.HasPri)
                return;
            if (!players.TryGetValue(body.PriChannel, out var acc))
                return;

            float percent = BoostPercent(boost);
            if (lastBoost.TryGetValue(channel, out float previous))
            {
                float drop = previous - percent;
                if (drop > 0.4f)
                {
                    float speed = Length(body.Velocity) * unrealPerUnit;
                    if (body.Driving)
                        acc.BoostLostGround += drop;
                    if (speed >= SupersonicUu)
                        acc.BoostLostSupersonic += drop;
                }
            }

            lastBoost[channel] = percent;
            acc.BoostPercent = percent;
            acc.HasBoost = true;
        }

        void ApplyPickup(int channel, VehiclePickup_Boost_TA pad)
        {
            byte pickedUp = pad.NewReplicatedPickupData.PickedUp;
            lastPickup.TryGetValue(channel, out byte previous);
            lastPickup[channel] = pickedUp;
            if (pickedUp == 0 || previous != 0)
                return;
            if (ChannelOf(pad.NewReplicatedPickupData.Instigator) is not int carChannel)
                return;
            if (!bodies.TryGetValue(carChannel, out var body) || !body.HasPri)
                return;
            if (!players.TryGetValue(body.PriChannel, out var acc))
                return;

            float x = body.Position.X * unrealPerUnit;
            float y = body.Position.Y * unrealPerUnit;
            trace?.AddPad(body.PriChannel, x, y, IsLargePad(x, y));
            bool offense = acc.Team == 0 ? y > 0f : acc.Team == 1 && y < 0f;
            if (!offense)
                return;

            if (IsLargePad(x, y))
                acc.LargePickupsOffense++;
            else
                acc.SmallPickupsOffense++;
        }
    }

    static void RememberCamera(Accumulator acc, ProfileCameraSettings settings, float steering, bool steeringKnown)
    {
        if (settings.FOV > 1f)
            acc.Camera = settings;
        if (steeringKnown && steering > 0f)
        {
            acc.Steering = steering;
            acc.HasSteering = true;
        }
    }

    static void RememberTeam(Accumulator acc, PRI_TA pri, Dictionary<string, int> teamByName)
    {
        if (acc.Team >= 0)
            return;
        if (pri.PlayerName is string name && teamByName.TryGetValue(name, out int team))
            acc.Team = team;
    }

    static void NoteScale(Vector position, ref float unrealPerUnit, ref bool scaleKnown)
    {
        if (scaleKnown)
            return;
        float span = MathF.Max(MathF.Abs(position.X), MathF.Abs(position.Y));
        if (span < 1f)
            return;
        unrealPerUnit = span > 200f ? 1f : 100f;
        scaleKnown = true;
    }

    static Accumulator Ensure(Dictionary<int, Accumulator> players, int channel)
    {
        if (!players.TryGetValue(channel, out var acc))
        {
            acc = new Accumulator();
            players[channel] = acc;
        }
        return acc;
    }

    static bool Updated(ActorUpdate update, string name)
    {
        if (update.SetProperties is null)
            return false;
        foreach (var set in update.SetProperties)
        {
            if (set.Property.PropertyInfo?.Name == name)
                return true;
        }
        return false;
    }

    static int? ChannelOf(IObjectTarget target)
    {
        if (!target.IsActor || target.TargetIndex == 0)
            return null;
        return target.TargetIndex;
    }

    static Dictionary<string, object?> ReadRecorded(PRI_TA pri)
    {
        var stats = new Dictionary<string, object?>();
        foreach (var prop in typeof(PRI_TA).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (prop.Name == "PlayerName" || prop.GetIndexParameters().Length > 0)
                continue;

            var type = prop.PropertyType;
            if (type is not { IsPrimitive: true } && type != typeof(string) && !type.IsEnum)
                continue;

            object? value = prop.GetValue(pri);
            stats[prop.Name] = type.IsEnum ? value?.ToString() : value;
        }
        return stats;
    }

    static float BoostPercent(CarComponent_Boost_TA boost)
    {
        int raw = boost.ReplicatedBoost.BoostAmount;
        if (raw == 0 && boost.ReplicatedBoostAmount != 0)
            raw = boost.ReplicatedBoostAmount;
        return raw / 255f * 100f;
    }

    static bool IsLargePad(float x, float y)
    {
        foreach (var pad in BigPads)
        {
            float dx = x - pad.X;
            float dy = y - pad.Y;
            if (dx * dx + dy * dy <= BigPadUu * BigPadUu)
                return true;
        }
        return false;
    }

    static float Length(Vector vector)
    {
        return MathF.Sqrt(vector.X * vector.X + vector.Y * vector.Y + vector.Z * vector.Z);
    }

    static double Round(double value) => Math.Round(value, 2);

    sealed class Accumulator
    {
        public PRI_TA? Pri;
        public int Team = -1;
        public bool Spectator;
        public bool HadCar;
        public int LastBallTouches;
        public int SeenGoals;
        public int SeenAssists;
        public int SeenDemos;
        public float LastSample = -10f;
        public int[]? Heat;
        public bool HasBoost;
        public float BoostPercent;
        public double SpeedSum;
        public double SpeedTime;
        public double SupersonicSeconds;
        public double BoostSpeedSeconds;
        public double BoostSum;
        public double BoostTime;
        public double HighBoostSeconds;
        public double LowBoostSeconds;
        public double OutOfBoostSeconds;
        public double BoostLostGround;
        public double BoostLostSupersonic;
        public int PassesGiven;
        public int PassesReceived;
        public int SelfTouches;
        public int Interceptions;
        public int PossessionLosses;
        public int FiftyFifties;
        public int SmallPickupsOffense;
        public int LargePickupsOffense;
        public double TimeOnBall;
        public double BehindSeconds;
        public double InFrontSeconds;
        public double TooFarSeconds;
        public double FurthestSeconds;
        public double InsideOpponentGoalSeconds;
        public double SpeedStopSeconds;
        public float Steering;
        public bool HasSteering;
        public ProfileCameraSettings Camera;
        public double Distance;
        public double BallDistanceSum;
        public double BallDistanceTime;
        public bool StretchOpen;
        public int StretchCount;
        public double StretchSeconds;
        public double AttackDistanceSum;
        public double AttackDistanceTime;
        public double DefendDistanceSum;
        public double DefendDistanceTime;
        public double MiddleSeconds;
        public double MiddleAheadSeconds;
        public double ChanceSum;
        public int ChanceCount;
    }

    sealed class BodyState
    {
        public Vector Position;
        public Vector Velocity;
        public bool Driving;
        public int PriChannel;
        public bool HasPri;
    }
}

public sealed class ShotMark
{
    public int Channel { get; set; }
    public string Player { get; set; } = "";
    public float Time { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Speed { get; set; }
    public float Boost { get; set; }
    public float Distance { get; set; }
    public float Angle { get; set; }
    public int Defenders { get; set; }
    public bool Goal { get; set; }
}

public sealed class PadMark
{
    public int Channel { get; set; }
    public string Player { get; set; } = "";
    public float X { get; set; }
    public float Y { get; set; }
    public bool Big { get; set; }
}

public sealed class LinkMark
{
    public int FromChannel { get; set; }
    public int ToChannel { get; set; }
    public string From { get; set; } = "";
    public string To { get; set; } = "";
    public bool Pass { get; set; }
}

public sealed class TimeMark
{
    public int Channel { get; set; }
    public string Player { get; set; } = "";
    public float Time { get; set; }
    public string Kind { get; set; } = "";
    public float Boost { get; set; }
}

public sealed class SampleMark
{
    public int Channel { get; set; }
    public string Player { get; set; } = "";
    public float Time { get; set; }
    public float Boost { get; set; }
    public float Speed { get; set; }
}

public sealed class ReplayTrace
{
    public const int Width = 32;
    public const int Height = 40;
    public const int Cells = Width * Height;

    public Dictionary<string, int[]> Heat { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<ShotMark> Shots { get; } = [];
    public List<PadMark> Pads { get; } = [];
    public List<LinkMark> Links { get; } = [];
    public List<TimeMark> Marks { get; } = [];
    public List<SampleMark> Samples { get; } = [];

    readonly Dictionary<int, float> lastPadX = [];
    readonly Dictionary<int, float> lastPadY = [];
    public List<RouteMark> Routes { get; } = [];

    public void AddShot(ShotMark shot) => Shots.Add(shot);

    public void MarkGoal(int channel, float time, float x, float y, float boost)
    {
        boost = Math.Clamp(boost, 0f, 100f);
        AddMark(channel, time, "goal", boost);
        for (int i = Shots.Count - 1; i >= 0; i--)
        {
            var shot = Shots[i];
            if (shot.Channel != channel || shot.Time > time || time - shot.Time > 1.5f)
                continue;
            shot.Goal = true;
            shot.X = x;
            shot.Y = y;
            shot.Boost = boost;
            return;
        }

        float attack = y >= 0f ? 1f : -1f;
        float depth = MathF.Max(80f, attack * 5120f - y * attack);
        float lateral = MathF.Abs(x);
        Shots.Add(new ShotMark
        {
            Channel = channel,
            Time = time,
            X = x,
            Y = y,
            Boost = boost,
            Distance = MathF.Sqrt(lateral * lateral + depth * depth),
            Angle = MathF.Atan(lateral / depth),
            Goal = true
        });
    }

    public void AddMark(int channel, float time, string kind, float boost) =>
        Marks.Add(new TimeMark { Channel = channel, Time = time, Kind = kind, Boost = boost });

    public void AddSample(int channel, float time, float boost, float speed) =>
        Samples.Add(new SampleMark { Channel = channel, Time = time, Boost = boost, Speed = speed });

    public void AddLink(int from, int to, bool pass) =>
        Links.Add(new LinkMark { FromChannel = from, ToChannel = to, Pass = pass });

    public void AddPad(int channel, float x, float y, bool big)
    {
        Pads.Add(new PadMark { Channel = channel, X = x, Y = y, Big = big });
        if (lastPadX.TryGetValue(channel, out float px))
        {
            Routes.Add(new RouteMark
            {
                Channel = channel,
                X1 = px,
                Y1 = lastPadY[channel],
                X2 = x,
                Y2 = y
            });
        }

        lastPadX[channel] = x;
        lastPadY[channel] = y;
    }
}

public sealed class RouteMark
{
    public int Channel { get; set; }
    public string Player { get; set; } = "";
    public float X1 { get; set; }
    public float Y1 { get; set; }
    public float X2 { get; set; }
    public float Y2 { get; set; }
}
