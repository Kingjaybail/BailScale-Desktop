public static class FolderPicker
{
    static Control? owner;

    public static void Attach(Control control)
    {
        owner = control;
    }

    public static string? Pick(string current)
    {
        var window = owner;
        if (window is null || window.IsDisposed)
            return null;

        string? selected = null;
        window.Invoke(() =>
        {
            using var dialog = new FolderBrowserDialog
            {
                Description = "Select the folder where Rocket League saves replays",
                UseDescriptionForTitle = true,
                InitialDirectory = Directory.Exists(current)
                    ? current
                    : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                SelectedPath = Directory.Exists(current) ? current : ""
            };

            if (dialog.ShowDialog(window) == DialogResult.OK)
                selected = dialog.SelectedPath;
        });

        return selected;
    }
}
