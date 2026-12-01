internal sealed class CleanupTestDirectory(string prefix) : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory(prefix);
    private readonly List<string> junctions = [];
    private bool passed;
    public string PathOnDisk => directory.FullName;

    public void RememberJunction(string path) => junctions.Add(path);
    public void MarkPassed() => passed = true;

    public void Dispose()
    {
        if (!passed)
        {
            Console.WriteLine($"Cleanup fixture retained: {PathOnDisk}");
            return;
        }

        string parent = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()));
        if (!string.Equals(directory.Parent?.FullName, parent, StringComparison.OrdinalIgnoreCase) ||
            (directory.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Refusing to remove a directory outside the freshly created test fixture.");

        foreach (string junction in junctions)
            Directory.Delete(junction);
        string exactPath = OperatingSystem.IsWindows() ? @"\\?\" + PathOnDisk : PathOnDisk;
        Directory.Delete(exactPath, recursive: true);
    }
}
