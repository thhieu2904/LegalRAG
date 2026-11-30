using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;

namespace HccLongPhu;

internal sealed partial class MainForm
{
    private string? qaDialogAction;
    private string? qaDownloadPath;
    private CoreWebView2DownloadOperation? qaDownload;
    private bool qaDialogSeen;
    [DllImport("user32.dll")]private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]private static extern uint GetWindowThreadProcessId(IntPtr window,out uint processId);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]private static extern int GetWindowText(IntPtr window,System.Text.StringBuilder text,int length);

    private void HandleDownloadStarting(CoreWebView2 core,CoreWebView2DownloadStartingEventArgs args)
    {
        var deferral=args.GetDeferral();
        if(IsDisposed || !IsHandleCreated){args.Cancel=true;deferral.Dispose();return;}
        // Return from the WebView event before entering a native modal message loop.
        BeginInvoke(new Action(() =>
        {
            using(deferral)
            {
                args.Handled=true;
                var qa=options.Qa && options.SuiteDirectory is not null && qaDialogAction is not null &&
                    Uri.TryCreate(core.Source,UriKind.Absolute,out var source) && NavigationPolicy.SameOrigin(source,Config.ChatOrigin);
                using var dialog=new SaveFileDialog{Title="Lưu tệp",FileName=Path.GetFileName(args.ResultFilePath),
                    Filter="Tất cả tệp (*.*)|*.*",OverwritePrompt=true,RestoreDirectory=true};
                System.Windows.Forms.Timer? driver=null;
                if(qa)
                {
                    var downloads=Path.Combine(options.SuiteDirectory!,"downloads");
                    Directory.CreateDirectory(downloads);
                    dialog.InitialDirectory=downloads;
                    dialog.FileName="hcc-qa-filled.docx";
                    driver=new System.Windows.Forms.Timer{Interval=1000};
                    driver.Tick+=(_,_)=>
                    {
                        var foreground=GetForegroundWindow();
                        GetWindowThreadProcessId(foreground,out var pid);
                        var title=new System.Text.StringBuilder(256);GetWindowText(foreground,title,256);
                        if(pid!=(uint)Environment.ProcessId || title.ToString()!="Lưu tệp")return;
                        driver.Stop();qaDialogSeen=true;
                        DesktopCapture.Save(Path.Combine(options.SuiteDirectory!,qaDialogAction=="cancel"?"word-dialog-cancel.png":"word-dialog-save.png"));
                        // Only this app's QA-owned dialog, never an authentication/permission dialog.
                        SendKeys.SendWait(qaDialogAction=="cancel"?"{ESC}":"{ENTER}");
                    };
                    driver.Start();
                }
                try
                {
                    var result=dialog.ShowDialog(this);
                    if(result!=DialogResult.OK){args.Cancel=true;return;}
                    args.ResultFilePath=dialog.FileName;
                    if(qa){qaDownloadPath=dialog.FileName;qaDownload=args.DownloadOperation;}
                }
                finally{driver?.Stop();driver?.Dispose();if(qa)qaDialogAction=null;}
            }
        }));
    }
}
