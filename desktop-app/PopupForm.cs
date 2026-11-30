using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace HccLongPhu;

internal sealed class PopupForm : Form
{
    private readonly MainForm owner;
    private readonly CoreWebView2Environment environment;
    private readonly bool internalPane;
    private readonly string functionName;
    public WebView2 Browser { get; } = new() { Dock = DockStyle.Fill };

    public PopupForm(MainForm owner, CoreWebView2Environment environment, bool internalPane, string functionName)
    {
        this.owner = owner;
        this.environment = environment;
        this.internalPane = internalPane;
        this.functionName = functionName;
        Text = functionName;
        Icon = owner.Icon;
        Size = new Size(1000, 760);
        MinimumSize = new Size(640, 480);
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        Controls.Add(Browser);
    }

    public async Task InitializeAsync()
    {
        await Browser.EnsureCoreWebView2Async(environment);
        owner.ConfigureBrowser(Browser.CoreWebView2, internalPane, functionName);
        Browser.CoreWebView2.SourceChanged += (_, _) =>
        {
            if (Uri.TryCreate(Browser.CoreWebView2.Source, UriKind.Absolute, out var uri))
                Text = $"{functionName} — {uri.Host}";
        };
    }
}
