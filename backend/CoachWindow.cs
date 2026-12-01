using Microsoft.Web.WebView2.WinForms;

public sealed class CoachWindow : Form
{
    readonly Label status = new()
    {
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleCenter,
        Text = "Starting BailScale..."
    };

    readonly WebView2 web = new() { Dock = DockStyle.Fill, Visible = false };

    public CoachWindow()
    {
        Text = "BailScale";
        var icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? Application.ExecutablePath);
        if (icon is not null)
            Icon = icon;
        Width = 1280;
        Height = 720;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(18, 18, 18);
        ForeColor = Color.FromArgb(230, 230, 230);
        status.ForeColor = ForeColor;
        status.BackColor = BackColor;
        web.DefaultBackgroundColor = BackColor;
        Controls.Add(web);
        Controls.Add(status);
        FolderPicker.Attach(this);
    }

    protected override async void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        var bundled = AppPaths.HasBundledUi;
        var ready = bundled || await Task.Run(FrontendHost.WaitUntilReady);
        if (IsDisposed)
            return;

        if (!ready)
        {
            status.Text = "The interface did not start on http://localhost:5090.";
            return;
        }

        try
        {
            await web.EnsureCoreWebView2Async();
            await web.CoreWebView2.CallDevToolsProtocolMethodAsync("Network.clearBrowserCache", "{}");
            web.Source = new Uri(bundled ? "http://localhost:5080/" : "http://localhost:5090/");
            web.Visible = true;
            status.Visible = false;
        }
        catch (Exception ex)
        {
            status.Text = "WebView2 could not start. " + ex.Message;
        }
    }
}
