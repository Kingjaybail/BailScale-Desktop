using RLCoach.Frontend.Models;

namespace RLCoach.Frontend;

public sealed class AppSettingsState
{
    public AppSettingsModel Current { get; private set; } = new();
    public event Action? Changed;

    public bool CoachMode => Current.CoachMode;

    public void Replace(AppSettingsModel settings)
    {
        Current = settings ?? new AppSettingsModel();
        Changed?.Invoke();
    }
}
