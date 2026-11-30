using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace HccLongPhu;

internal static class DesktopCapture
{
    [DllImport("user32.dll",SetLastError=true)]private static extern IntPtr OpenInputDesktop(uint flags,bool inherit,uint access);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]private static extern bool GetUserObjectInformation(IntPtr handle,int index,System.Text.StringBuilder text,int length,out int needed);
    [DllImport("user32.dll")]private static extern bool CloseDesktop(IntPtr handle);
    [DllImport("user32.dll")]public static extern bool SetForegroundWindow(IntPtr handle);

    public static void RequireUnlocked()
    {
        var desktop=OpenInputDesktop(0,false,0x0001);
        if(desktop==IntPtr.Zero)throw new InvalidOperationException("Interactive desktop is not accessible; unlock Windows to capture.");
        try
        {
            var name=new System.Text.StringBuilder(256);
            if(!GetUserObjectInformation(desktop,2,name,512,out _)||name.ToString()!="Default")
                throw new InvalidOperationException("Windows is locked or a secure desktop is active.");
        }
        finally{CloseDesktop(desktop);}
    }
    public static void Save(string path)
    {
        RequireUnlocked();
        var bounds=Screen.PrimaryScreen?.Bounds??throw new InvalidOperationException("No interactive display.");
        using var bitmap=new Bitmap(bounds.Width,bounds.Height);
        using var graphics=Graphics.FromImage(bitmap);
        graphics.CopyFromScreen(bounds.Location,Point.Empty,bounds.Size,CopyPixelOperation.SourceCopy);
        bitmap.Save(path,ImageFormat.Png);
    }
}

internal sealed class ShortcutTestLauncher:Form
{
    public ShortcutTestLauncher(string directory)
    {
        ShowInTaskbar=false;Opacity=0;Size=new Size(1,1);
        Shown+=async(_,_)=>
        {
            try
            {
                DesktopCapture.RequireUnlocked();
                var shellType=Type.GetTypeFromProgID("Shell.Application")??throw new InvalidOperationException();
                dynamic shell=Activator.CreateInstance(shellType)!;
                shell.MinimizeAll();Marshal.FinalReleaseComObject(shell);
                await Task.Delay(1200);
                DesktopCapture.Save(Path.Combine(directory,"01-server-desktop-shortcut.png"));
                var shortcut=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),MainForm.AppName+".lnk");
                if(!File.Exists(shortcut))throw new FileNotFoundException("The Desktop shortcut is missing.");
                Process.Start(new ProcessStartInfo(shortcut){UseShellExecute=true});
                File.WriteAllText(Path.Combine(directory,"shortcut-launch.json"),JsonSerializer.Serialize(new{success=true,
                    shortcutLaunched=true,sessionId=Process.GetCurrentProcess().SessionId,
                    user=System.Security.Principal.WindowsIdentity.GetCurrent().Name}));
            }
            catch(Exception ex){File.WriteAllText(Path.Combine(directory,"shortcut-launch.json"),JsonSerializer.Serialize(new{success=false,error=ex.Message}));}
            Close();
        };
    }
}
