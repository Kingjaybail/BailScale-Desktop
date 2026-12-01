namespace RLCoach.Frontend;

public sealed class BarSeries
{
    public string Label { get; set; } = "";
    public List<BarPoint> Points { get; set; } = [];
}

public sealed class BarPoint
{
    public string Name { get; set; } = "";
    public string Color { get; set; } = "#4aa3ff";
    public double Value { get; set; }
}
