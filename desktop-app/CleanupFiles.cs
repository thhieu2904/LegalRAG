using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace HccLongPhu;

internal enum EntryKind { File, Link, Special, UnreadableDirectory }

internal sealed record FoundEntry(string Relative, EntryKind Kind);

internal sealed record DeleteOutcome(string Status, string? Reason);

internal sealed class CleanupPathException(string message) : Exception(message);

internal sealed class CleanupRoot : IDisposable
{
    private const uint FileListDirectory = 0x00000001;
    private const uint FileReadAttributes = 0x00000080;
    private const uint FileWriteAttributes = 0x00000100;
    private const uint DeleteAccess = 0x00010000;

    private const uint FileShareRead = 0x00000001;
    private const uint FileShareWrite = 0x00000002;
    private const uint FileShareDelete = 0x00000004;
    private const uint FileShareAll = FileShareRead | FileShareWrite | FileShareDelete;

    private const uint OpenExisting = 3;

    private const uint FileAttributeReadOnly = 0x00000001;
    private const uint FileAttributeDirectory = 0x00000010;
    private const uint FileAttributeNormal = 0x00000080;
    private const uint FileAttributeReparsePoint = 0x00000400;

    private const uint FileFlagOpenReparsePoint = 0x00200000;
    private const uint FileFlagBackupSemantics = 0x02000000;

    private const uint DriveFixed = 3;
    private const uint FileTypeDisk = 1;

    private const int FileBasicInfoClass = 0;
    private const int FileDispositionInfoClass = 4;
    private const int FileAttributeTagInfoClass = 9;
    private const int FileDispositionInfoExClass = 21;

    private const uint FileDispositionDelete = 0x00000001;
    private const uint FileDispositionPosixSemantics = 0x00000002;
    private const uint FileDispositionIgnoreReadOnly = 0x00000010;

    private const int ErrorInvalidFunction = 1;
    private const int ErrorFileNotFound = 2;
    private const int ErrorPathNotFound = 3;
    private const int ErrorAccessDenied = 5;
    private const int ErrorNoMoreFiles = 18;
    private const int ErrorSharingViolation = 32;
    private const int ErrorLockViolation = 33;
    private const int ErrorNotSupported = 50;
    private const int ErrorInvalidParameter = 87;
    private const int ErrorInvalidLevel = 124;

    private static readonly TimeSpan MinimumFileAge = TimeSpan.FromMinutes(10);
    private static readonly long MaximumFileTime = DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc).ToFileTimeUtc();

    private readonly SafeFileHandle rootHandle;
    private readonly string realRoot;
    private readonly string extendedRoot;
    private bool disposed;
    internal string RealDirectory => realRoot;

    private CleanupRoot(SafeFileHandle rootHandle, string realRoot)
    {
        this.rootHandle = rootHandle;
        this.realRoot = realRoot;
        extendedRoot = @"\\?\" + realRoot;
    }

    public static CleanupRoot Open(string directory, ProtectedPaths machine)
    {
        if (string.IsNullOrWhiteSpace(directory))
            throw new CleanupPathException("Thiếu đường dẫn thư mục.");

        string? policyError = CleanupPathPolicy.Check(directory, machine);
        if (policyError is not null)
            throw new CleanupPathException(policyError);

        string normalized = NormalizeDrivePath(directory);
        if (GetDriveTypeW(normalized[..3]) != DriveFixed)
            throw new CleanupPathException("Chỉ hỗ trợ thư mục trên ổ đĩa cố định.");

        SafeFileHandle handle = CreateFileW(
            @"\\?\" + normalized,
            FileListDirectory | FileReadAttributes,
            FileShareRead | FileShareWrite,
            IntPtr.Zero,
            OpenExisting,
            FileFlagBackupSemantics,
            IntPtr.Zero);

        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw new CleanupPathException(error switch
            {
                ErrorFileNotFound or ErrorPathNotFound => "Thư mục không tồn tại.",
                ErrorAccessDenied => "Không có quyền truy cập thư mục.",
                _ => $"Không mở được thư mục (lỗi {error}).",
            });
        }

        try
        {
            if (!TryGetAttributeTag(handle, out uint attributes, out _) ||
                (attributes & FileAttributeDirectory) == 0)
            {
                throw new CleanupPathException("Đường dẫn không phải là thư mục.");
            }

            string? finalRaw = TryGetFinalPath(handle);
            if (finalRaw is null)
                throw new CleanupPathException("Không xác định được đường dẫn thật của thư mục.");

            if (finalRaw.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase) ||
                finalRaw.StartsWith(@"\\", StringComparison.Ordinal) && !finalRaw.StartsWith(@"\\?\", StringComparison.Ordinal))
            {
                throw new CleanupPathException("Không hỗ trợ thư mục mạng (UNC).");
            }

            if (!TryStripExtendedLocalPath(finalRaw, out string realPath))
                throw new CleanupPathException("Đường dẫn thật của thư mục không hợp lệ.");

            if (GetDriveTypeW(realPath[..3]) != DriveFixed)
                throw new CleanupPathException("Đường dẫn thật không nằm trên ổ đĩa cố định.");

            string? realPolicyError = CleanupPathPolicy.Check(realPath, machine);
            if (realPolicyError is not null)
                throw new CleanupPathException(realPolicyError);

            return new CleanupRoot(handle, realPath);
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    public static EntryKind ClassifyReparseTag(uint tag)
    {
        if ((tag & 0x20000000u) != 0)
            return EntryKind.Link;
        if ((tag & 0xFFFF0FFFu) == 0x9000001Au)
            return EntryKind.File;
        return EntryKind.Special;
    }

    public IEnumerable<FoundEntry> Enumerate(bool includeSubdirectories)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        return EnumerateInternal(includeSubdirectories);
    }

    public (int Count, string? InvalidReason) Validate(bool includeSubdirectories)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        try
        {
            return (EnumerateInternal(includeSubdirectories).Count(entry => entry.Kind == EntryKind.File), null);
        }
        catch (CleanupPathException error)
        {
            return (0, error.Message);
        }
    }

    public DeleteOutcome Delete(string relative, DateTimeOffset now)
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        if (HasLoneSurrogate(relative))
            return new DeleteOutcome("skipped", "Tên tệp có ký tự UTF-16 không hợp lệ.");

        if (!IsValidRelativePath(relative))
            return new DeleteOutcome("error", "Đường dẫn tương đối không hợp lệ.");

        int lastSep = relative.LastIndexOf('\\');
        string fileName = lastSep >= 0 ? relative[(lastSep + 1)..] : relative;
        if (fileName.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals("thumbs.db", StringComparison.OrdinalIgnoreCase))
        {
            return new DeleteOutcome("skipped", "Tệp hệ thống.");
        }

        string targetExtended = extendedRoot + "\\" + relative;
        using SafeFileHandle handle = CreateFileW(
            targetExtended,
            DeleteAccess | FileReadAttributes | FileWriteAttributes,
            0,
            IntPtr.Zero,
            OpenExisting,
            FileFlagOpenReparsePoint | FileFlagBackupSemantics,
            IntPtr.Zero);

        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();
            return error switch
            {
                ErrorSharingViolation or ErrorLockViolation => new DeleteOutcome("skipped", "Tệp đang mở."),
                ErrorFileNotFound or ErrorPathNotFound => new DeleteOutcome("skipped", "Tệp không còn tồn tại."),
                ErrorAccessDenied => new DeleteOutcome("error", "Không có quyền xóa tệp."),
                _ => new DeleteOutcome("error", $"Không mở được tệp (lỗi {error})."),
            };
        }

        if (!TryGetAttributeTag(handle, out uint attributes, out uint reparseTag))
        {
            int error = Marshal.GetLastWin32Error();
            return new DeleteOutcome("error", $"Không đọc được thuộc tính tệp (lỗi {error}).");
        }

        if ((attributes & FileAttributeReparsePoint) != 0)
        {
            EntryKind kind = ClassifyReparseTag(reparseTag);
            if (kind == EntryKind.Link)
                return new DeleteOutcome("skipped", "Là liên kết (symlink hoặc junction).");
            if (kind == EntryKind.Special)
                return new DeleteOutcome("skipped", "Tệp hoặc thư mục đặc biệt (reparse point).");
        }

        if ((attributes & FileAttributeDirectory) != 0)
            return new DeleteOutcome("skipped", "Không xóa thư mục.");

        if (GetFileType(handle) != FileTypeDisk)
            return new DeleteOutcome("skipped", "Không phải tệp đĩa thông thường.");

        string? actualRaw = TryGetFinalPath(handle);
        if (actualRaw is null || !TryStripExtendedLocalPath(actualRaw, out string actualPath))
            return new DeleteOutcome("skipped", "Không xác minh được đường dẫn thật của tệp.");

        string expectedPath = realRoot + "\\" + relative;
        if (!actualPath.Equals(expectedPath, StringComparison.OrdinalIgnoreCase))
            return new DeleteOutcome("skipped", "Đường dẫn thật nằm ngoài hoặc đi qua liên kết trung gian.");

        if (!TryGetBasicInfo(handle, out FILE_BASIC_INFO basicInfo))
        {
            int error = Marshal.GetLastWin32Error();
            return new DeleteOutcome("error", $"Không đọc được thời gian tệp (lỗi {error}).");
        }

        if (basicInfo.CreationTime <= 0 || basicInfo.LastWriteTime <= 0 ||
            basicInfo.CreationTime > MaximumFileTime || basicInfo.LastWriteTime > MaximumFileTime)
            return new DeleteOutcome("skipped", "Thời gian tệp không hợp lệ.");

        DateTimeOffset creationUtc = new(DateTime.FromFileTimeUtc(basicInfo.CreationTime), TimeSpan.Zero);
        DateTimeOffset writeUtc = new(DateTime.FromFileTimeUtc(basicInfo.LastWriteTime), TimeSpan.Zero);
        DateTimeOffset latest = creationUtc >= writeUtc ? creationUtc : writeUtc;

        if (latest > now)
            return new DeleteOutcome("skipped", "Tệp có thời gian ở tương lai.");
        if (now - latest < MinimumFileAge)
            return new DeleteOutcome("skipped", "Tệp tạo hoặc sửa dưới 10 phút.");

        var exInfo = new FILE_DISPOSITION_INFO_EX
        {
            Flags = FileDispositionDelete | FileDispositionPosixSemantics | FileDispositionIgnoreReadOnly,
        };

        if (SetFileInformationByHandle(handle, FileDispositionInfoExClass, in exInfo, (uint)Marshal.SizeOf<FILE_DISPOSITION_INFO_EX>()))
            return new DeleteOutcome("deleted", null);

        int exError = Marshal.GetLastWin32Error();
        if (exError is ErrorSharingViolation or ErrorLockViolation)
            return new DeleteOutcome("skipped", "Tệp đang mở.");

        if (exError is not (ErrorInvalidFunction or ErrorNotSupported or ErrorInvalidParameter or ErrorInvalidLevel))
            return new DeleteOutcome("error", $"Không xóa được tệp (lỗi {exError}).");

        bool clearedReadOnly = false;
        if ((attributes & FileAttributeReadOnly) != 0)
        {
            uint writableAttributes = attributes & ~FileAttributeReadOnly;
            if (writableAttributes == 0)
                writableAttributes = FileAttributeNormal;

            var writableBasic = new FILE_BASIC_INFO { FileAttributes = writableAttributes };
            if (!SetFileInformationByHandle(handle, FileBasicInfoClass, in writableBasic, (uint)Marshal.SizeOf<FILE_BASIC_INFO>()))
            {
                int attrError = Marshal.GetLastWin32Error();
                return new DeleteOutcome("error", $"Không bỏ được thuộc tính chỉ đọc (lỗi {attrError}).");
            }

            clearedReadOnly = true;
        }

        var dispInfo = new FILE_DISPOSITION_INFO { DeleteFile = 1 };
        if (SetFileInformationByHandle(handle, FileDispositionInfoClass, in dispInfo, (uint)Marshal.SizeOf<FILE_DISPOSITION_INFO>()))
            return new DeleteOutcome("deleted", null);

        int fallbackError = Marshal.GetLastWin32Error();
        if (clearedReadOnly)
        {
            var restoreBasic = new FILE_BASIC_INFO { FileAttributes = attributes };
            SetFileInformationByHandle(handle, FileBasicInfoClass, in restoreBasic, (uint)Marshal.SizeOf<FILE_BASIC_INFO>());
        }

        if (fallbackError is ErrorSharingViolation or ErrorLockViolation)
            return new DeleteOutcome("skipped", "Tệp đang mở.");

        return new DeleteOutcome("error", $"Không xóa được tệp (lỗi {fallbackError}).");
    }

    public bool? Exists(string relative)
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        if (!IsValidRelativePath(relative))
            return null;

        int lastSep = relative.LastIndexOf('\\');
        string parentRelative = lastSep >= 0 ? relative[..lastSep] : string.Empty;
        string expectedParent = string.IsNullOrEmpty(parentRelative) ? realRoot : realRoot + "\\" + parentRelative;

        using SafeFileHandle parentHandle = CreateFileW(
            @"\\?\" + expectedParent,
            FileReadAttributes,
            FileShareAll,
            IntPtr.Zero,
            OpenExisting,
            FileFlagBackupSemantics,
            IntPtr.Zero);

        if (parentHandle.IsInvalid)
            return null;

        if (!TryGetAttributeTag(parentHandle, out uint parentAttrs, out _) ||
            (parentAttrs & FileAttributeDirectory) == 0)
        {
            return null;
        }

        string? actualParentRaw = TryGetFinalPath(parentHandle);
        if (actualParentRaw is null || !TryStripExtendedLocalPath(actualParentRaw, out string actualParent) ||
            !actualParent.Equals(expectedParent, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string expectedTarget = realRoot + "\\" + relative;
        using SafeFileHandle targetHandle = CreateFileW(
            @"\\?\" + expectedTarget,
            0,
            FileShareAll,
            IntPtr.Zero,
            OpenExisting,
            FileFlagOpenReparsePoint | FileFlagBackupSemantics,
            IntPtr.Zero);

        if (targetHandle.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();
            return error switch
            {
                ErrorFileNotFound => false,
                ErrorSharingViolation or ErrorLockViolation => true,
                _ => null,
            };
        }

        string? actualTargetRaw = TryGetFinalPath(targetHandle);
        if (actualTargetRaw is null || !TryStripExtendedLocalPath(actualTargetRaw, out string actualTarget) ||
            !actualTarget.Equals(expectedTarget, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return true;
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        rootHandle.Dispose();
    }

    private List<FoundEntry> EnumerateInternal(bool includeSubdirectories)
    {
        var results = new List<FoundEntry>();
        var pending = new Stack<string>();
        pending.Push(string.Empty);

        while (pending.Count > 0)
        {
            string current = pending.Pop();
            if (!TryListDirectory(current, out List<RawItem> items, out int error))
            {
                if (current.Length == 0)
                    throw new CleanupPathException($"Không đọc được thư mục (lỗi {error}).");
                results.Add(new FoundEntry(current, EntryKind.UnreadableDirectory));
                continue;
            }

            items.Sort(static (a, b) => StringComparer.Ordinal.Compare(a.Name, b.Name));
            var subdirs = new List<string>();

            foreach (RawItem item in items)
            {
                if (includeSubdirectories && CleanupPathPolicy.IsForbiddenChild(item.Name))
                    throw new CleanupPathException($"Thư mục chứa mục được bảo vệ ({item.Name}).");

                string relative = string.IsNullOrEmpty(current) ? item.Name : current + "\\" + item.Name;
                bool isReparse = (item.Attributes & FileAttributeReparsePoint) != 0;
                bool isDir = (item.Attributes & FileAttributeDirectory) != 0;

                if (isReparse)
                {
                    EntryKind kind = ClassifyReparseTag(item.ReparseTag);
                    if (kind is EntryKind.Link or EntryKind.Special)
                    {
                        results.Add(new FoundEntry(relative, kind));
                        continue;
                    }
                }

                if (isDir)
                {
                    if (includeSubdirectories)
                        subdirs.Add(relative);
                }
                else
                {
                    results.Add(new FoundEntry(relative, EntryKind.File));
                }
            }

            for (int i = subdirs.Count - 1; i >= 0; i--)
                pending.Push(subdirs[i]);
        }

        return results;
    }

    private bool TryListDirectory(string relativeDirectory, out List<RawItem> items, out int error)
    {
        items = [];
        error = 0;
        string pattern = string.IsNullOrEmpty(relativeDirectory)
            ? extendedRoot + @"\*"
            : extendedRoot + "\\" + relativeDirectory + @"\*";

        IntPtr findHandle = FindFirstFileW(pattern, out WIN32_FIND_DATAW data);
        if (findHandle == InvalidHandleValue)
        {
            error = Marshal.GetLastWin32Error();
            if (error == ErrorNoMoreFiles)
            {
                error = 0;
                return true;
            }
            return false;
        }

        try
        {
            while (true)
            {
                string name = data.cFileName;
                if (name is not ("." or ".."))
                    items.Add(new RawItem(name, data.dwFileAttributes, data.dwReserved0));

                if (!FindNextFileW(findHandle, out data))
                {
                    int nextError = Marshal.GetLastWin32Error();
                    if (nextError != ErrorNoMoreFiles)
                    {
                        error = nextError;
                        return false;
                    }
                    break;
                }
            }

            return true;
        }
        finally
        {
            FindClose(findHandle);
        }
    }

    private static string NormalizeDrivePath(string directory)
    {
        string cleaned = directory.Trim().Replace('/', '\\');
        string[] parts = cleaned[3..].Split('\\', StringSplitOptions.RemoveEmptyEntries);
        return char.ToUpperInvariant(cleaned[0]) + @":\" + string.Join('\\', parts);
    }

    private static bool TryStripExtendedLocalPath(string raw, out string localPath)
    {
        localPath = string.Empty;
        if (!raw.StartsWith(@"\\?\", StringComparison.Ordinal))
            return false;

        string stripped = raw[4..].TrimEnd('\\');
        if (stripped.Length < 3 || !char.IsAsciiLetter(stripped[0]) || stripped[1] != ':' || stripped[2] != '\\')
            return false;

        localPath = stripped;
        return true;
    }

    private static bool HasLoneSurrogate(string value)
    {
        for (int i = 0; i < value.Length; i++)
        {
            if (char.IsHighSurrogate(value[i]))
            {
                if (i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
                    i++;
                else
                    return true;
            }
            else if (char.IsLowSurrogate(value[i]))
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsValidRelativePath(string relative)
    {
        if (string.IsNullOrEmpty(relative) || relative.Contains('\0') || relative.Contains('/'))
            return false;
        if (relative.StartsWith('\\') || relative.EndsWith('\\'))
            return false;

        foreach (string part in relative.Split('\\'))
        {
            if (part.Length == 0 || part is "." or "..")
                return false;
        }
        return true;
    }

    private static bool TryGetAttributeTag(SafeFileHandle handle, out uint attributes, out uint reparseTag)
    {
        if (GetFileInformationByHandleEx(handle, FileAttributeTagInfoClass, out FILE_ATTRIBUTE_TAG_INFO info,
            (uint)Marshal.SizeOf<FILE_ATTRIBUTE_TAG_INFO>()))
        {
            attributes = info.FileAttributes;
            reparseTag = info.ReparseTag;
            return true;
        }
        attributes = 0;
        reparseTag = 0;
        return false;
    }

    private static bool TryGetBasicInfo(SafeFileHandle handle, out FILE_BASIC_INFO info) =>
        GetFileInformationByHandleEx(handle, FileBasicInfoClass, out info, (uint)Marshal.SizeOf<FILE_BASIC_INFO>());

    private static string? TryGetFinalPath(SafeFileHandle handle)
    {
        uint required = GetFinalPathNameByHandleW(handle, null, 0, 0);
        if (required == 0)
            return null;

        char[] buffer = new char[required + 1];
        uint written = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Length, 0);
        if (written == 0 || written >= buffer.Length)
            return null;

        return new string(buffer, 0, (int)written);
    }

    private static readonly IntPtr InvalidHandleValue = new(-1);

    private readonly record struct RawItem(string Name, uint Attributes, uint ReparseTag);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WIN32_FIND_DATAW
    {
        public uint dwFileAttributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME ftCreationTime;
        public System.Runtime.InteropServices.ComTypes.FILETIME ftLastAccessTime;
        public System.Runtime.InteropServices.ComTypes.FILETIME ftLastWriteTime;
        public uint nFileSizeHigh;
        public uint nFileSizeLow;
        public uint dwReserved0;
        public uint dwReserved1;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string cFileName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)]
        public string cAlternateFileName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FILE_ATTRIBUTE_TAG_INFO
    {
        public uint FileAttributes;
        public uint ReparseTag;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FILE_BASIC_INFO
    {
        public long CreationTime;
        public long LastAccessTime;
        public long LastWriteTime;
        public long ChangeTime;
        public uint FileAttributes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FILE_DISPOSITION_INFO
    {
        public byte DeleteFile;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FILE_DISPOSITION_INFO_EX
    {
        public uint Flags;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        IntPtr lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandleW(
        SafeFileHandle hFile,
        [Out] char[]? lpszFilePath,
        uint cchFilePath,
        uint dwFlags);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetDriveTypeW(string lpRootPathName);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint GetFileType(SafeFileHandle hFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandleEx(
        SafeFileHandle hFile,
        int fileInformationClass,
        out FILE_ATTRIBUTE_TAG_INFO lpFileInformation,
        uint dwBufferSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandleEx(
        SafeFileHandle hFile,
        int fileInformationClass,
        out FILE_BASIC_INFO lpFileInformation,
        uint dwBufferSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileInformationByHandle(
        SafeFileHandle hFile,
        int fileInformationClass,
        in FILE_DISPOSITION_INFO_EX lpFileInformation,
        uint dwBufferSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileInformationByHandle(
        SafeFileHandle hFile,
        int fileInformationClass,
        in FILE_DISPOSITION_INFO lpFileInformation,
        uint dwBufferSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileInformationByHandle(
        SafeFileHandle hFile,
        int fileInformationClass,
        in FILE_BASIC_INFO lpFileInformation,
        uint dwBufferSize);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr FindFirstFileW(string lpFileName, out WIN32_FIND_DATAW lpFindFileData);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FindNextFileW(IntPtr hFindFile, out WIN32_FIND_DATAW lpFindFileData);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FindClose(IntPtr hFindFile);
}

internal static class CleanupMachine
{
    private static readonly Guid FolderDesktop = new("B4BFCC3A-DB2C-424C-B029-7FE99A87C641");
    private static readonly Guid FolderDocuments = new("FDD39AD0-238F-46AF-ADB4-6C85480369C7");
    private static readonly Guid FolderDownloads = new("374DE290-123F-4565-9164-39C4925E467B");
    private static readonly Guid FolderPictures = new("33E28130-4E1E-4676-835A-98395C3BC3BB");
    private static readonly Guid FolderVideos = new("18989B1D-99B5-455B-841C-AB7C74E4DDFC");
    private static readonly Guid FolderMusic = new("4BD8D571-6D19-48D3-BE97-422220080E43");
    private static readonly Guid FolderProfile = new("5E6C858F-0E22-4760-9AFE-EA3317B67173");
    private static readonly Guid FolderUserProfiles = new("0762D272-C50A-4BB0-A382-697DCD729B80");
    private static readonly Guid FolderOneDrive = new("A52BBA46-E9E1-435F-B3D9-28DAA648C0F6");

    public static ProtectedPaths Read()
    {
        var trees = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var exact = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Add(HashSet<string> target, string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return;
            string normalized = value.Trim().Replace('/', '\\').TrimEnd('\\');
            if (normalized.Length >= 3 && char.IsAsciiLetter(normalized[0]) && normalized[1] == ':' && normalized[2] == '\\')
                target.Add(normalized);
        }

        Add(trees, Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        Add(trees, Environment.GetEnvironmentVariable("SystemRoot"));
        Add(trees, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
        Add(trees, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));
        Add(trees, Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData));
        Add(trees, Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
        Add(trees, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        Add(trees, AppContext.BaseDirectory);

        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(userProfile))
        {
            Add(trees, Path.Combine(userProfile, "AppData"));
            Add(trees, Path.Combine(userProfile, ".ssh"));
            Add(trees, Path.Combine(userProfile, ".docker"));
            Add(exact, userProfile);
            string? usersRoot = Path.GetDirectoryName(userProfile.TrimEnd('\\', '/'));
            if (!string.IsNullOrWhiteSpace(usersRoot) && usersRoot.Length > 3)
                Add(exact, usersRoot);
        }

        if (OperatingSystem.IsWindows())
        {
            foreach (Guid folderId in new[]
                     {
                         FolderUserProfiles, FolderProfile, FolderDesktop, FolderDocuments,
                         FolderDownloads, FolderPictures, FolderVideos, FolderMusic, FolderOneDrive,
                     })
            {
                Add(exact, TryGetKnownFolder(folderId));
            }
        }
        else
        {
            foreach (Environment.SpecialFolder special in new[]
                     {
                         Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyDocuments,
                         Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyVideos,
                         Environment.SpecialFolder.MyMusic,
                     })
            {
                Add(exact, Environment.GetFolderPath(special));
            }
        }

        foreach (string envName in new[] { "OneDrive", "OneDriveCommercial", "OneDriveConsumer" })
            Add(exact, Environment.GetEnvironmentVariable(envName));

        return new ProtectedPaths([.. trees], [.. exact]);
    }

    private static string? TryGetKnownFolder(Guid folderId)
    {
        IntPtr ptr = IntPtr.Zero;
        try
        {
            int hr = SHGetKnownFolderPath(in folderId, 0, IntPtr.Zero, out ptr);
            return hr == 0 && ptr != IntPtr.Zero ? Marshal.PtrToStringUni(ptr) : null;
        }
        finally
        {
            if (ptr != IntPtr.Zero)
                Marshal.FreeCoTaskMem(ptr);
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHGetKnownFolderPath(
        in Guid rfid,
        uint dwFlags,
        IntPtr hToken,
        out IntPtr ppszPath);
}
