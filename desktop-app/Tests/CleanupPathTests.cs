using HccLongPhu;

internal static class CleanupPathTests
{
    public static void Run(Action<bool, string> check)
    {
        ProtectedPaths empty = new([], []);
        string[] blocked =
        [
            @"\\host\share", @"C:\", @"C:\Windows\Tasks", @"c:\PROGRAM FILES\App",
            @"C:\Program Files (x86)\App", @"C:\ProgramData\App", @"C:\Users",
            @"C:\Users\QA", @"C:\Users\QA\AppData\Temp", @"C:\Users\QA\Documents",
            @"D:\LegalRAG\Docs", @"D:\LegalRAG-source\Docs", @"D:\LegalRAG-Desktop\Logs",
            @"D:\test\.git\objects", @"D:\test\.ssh", @"D:\test\..\QA", @"D:\test\file:stream",
            @"C:\Users\QA\AppData.\Temp", @"C:\PROGRA~1\App",
            @"D:\OneDrive", @"C:\Users\QA\OneDrive - QA", @"D:\OneDrive\Desktop",
            @"C:\Users\QA\OneDrive - QA\Documents", @"C:\Users\QA\OneDrive\Pictures",
            @"D:\OneDrive\Downloads", @"D:\OneDrive\Videos", @"D:\OneDrive\Music",
            @"D:\Windows.old\QA", @"D:\$Recycle.Bin\QA", @"D:\System Volume Information",
            @"D:\Recovery", @"D:\test\.docker\QA", @"D:\test\COM¹.txt", @"D:\DockerDesktop\files",
            @"D:\data\Docker Desktop\files", @"D:\data\Trung tâm HCC Long Phú\files",
            @"D:\data \files", @"D:\data\.\files", @"D:data", @"\\?\D:\data",
        ];
        foreach (string path in blocked)
            check(CleanupPathPolicy.Check(path, empty) is not null, $"Cleanup policy blocks {path}");

        foreach (string path in new[]
                 {
                     @"C:\Users\QA\Documents\Scans", @"C:\Users\QA\OneDrive - QA\Scans",
                     @"D:\OneDrive\Documents\Scans", " d:/Scans//2026/ "
                 })
            check(CleanupPathPolicy.Check(path, empty) is null, $"Cleanup policy allows {path}");

        ProtectedPaths machine = new([@"D:\Apps\Hcc"], [@"E:\MyDesktop", @"E:\Users\Moved\Documents"]);
        foreach (string path in new[] { @"D:\Apps", @"D:\apps\hcc", @"D:\Apps\Hcc\x", @"E:\MyDesktop", @"E:\Users\Moved" })
            check(CleanupPathPolicy.Check(path, machine) is not null, $"Cleanup protects machine path {path}");
        foreach (string path in new[] { @"D:\Apps\Hcc2", @"E:\MyDesktop\Scans", @"D:\MayQuet" })
            check(CleanupPathPolicy.Check(path, machine) is null, $"Cleanup allows machine path {path}");

        check(CleanupPathPolicy.IsInside(@"D:\Scans\", @"d:\scans"), "Cleanup containment includes root");
        check(CleanupPathPolicy.IsInside(@"D:\Scans", @"d:\Scans\file"), "Cleanup containment accepts child");
        check(!CleanupPathPolicy.IsInside(@"D:\Scans", @"D:\Scans2\file"), "Cleanup containment requires separator");
        check(CleanupPathPolicy.IsForbiddenChild(".GIT") && CleanupPathPolicy.IsForbiddenChild(".ssh") &&
              CleanupPathPolicy.IsForbiddenChild(".docker") && !CleanupPathPolicy.IsForbiddenChild(".git-backup"),
            "Cleanup forbidden child uses exact names");
    }
}
