using RLCoach.Frontend.Models;

namespace RLCoach.Frontend;

public sealed class AiSession
{
    public long[] ReplayIds { get; set; } = [];
    public string Target { get; set; } = "win";
    public string Player { get; set; } = "";
    public string Phrase { get; set; } = "who won and who lost";
    public FeatureReport? Report { get; set; }
    public CoachReport? Notes { get; set; }
    public bool RankingBusy { get; set; }
    public bool NotesBusy { get; set; }
    public string RankingError { get; set; } = "";
    public string NotesError { get; set; } = "";
}
