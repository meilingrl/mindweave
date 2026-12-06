using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Mindweave.Infrastructure.Platform;

/// <summary>
/// The Win32 calls quoting from outside needs on Windows (requirements §10.11.1): the window in front and its process, a
/// process's name and integrity level, and bringing a window back to the front. Each answers "none" rather than throwing.
/// </summary>
[SupportedOSPlatform("windows")]
internal static unsafe partial class WindowsNative
{
    private const string User32 = "user32.dll";
    private const string Kernel32 = "kernel32.dll";
    private const string Advapi32 = "advapi32.dll";

    private const uint ProcessQueryLimitedInformation = 0x1000;
    private const uint TokenQuery = 0x0008;
    private const int TokenIntegrityLevel = 25;
    private const int ErrorAccessDenied = 5;

    /// <summary>The host of Store applications: the window in front belongs to it, the application to a child window.</summary>
    private const string FrameHost = "ApplicationFrameHost";

    /// <summary>The window in front, the process that owns it (for a Store application, the application's own) and its title.</summary>
    public static ForegroundWindow? Foreground()
    {
        var window = GetForegroundWindow();
        if (window == 0)
        {
            return null;
        }

        var pid = ProcessOf(window);
        if (pid != 0 && string.Equals(Path.GetFileNameWithoutExtension(ImagePath(pid)), FrameHost, StringComparison.OrdinalIgnoreCase))
        {
            // A Store application runs in a child window of the frame host; its own process is the one to name.
            for (var next = FindWindowExW(window, 0, "Windows.UI.Core.CoreWindow", null); next != 0; next = FindWindowExW(window, next, "Windows.UI.Core.CoreWindow", null))
            {
                if (ProcessOf(next) is var other && other != 0 && other != pid)
                {
                    pid = other;
                    break;
                }
            }
        }

        return new ForegroundWindow(window, pid, Title(window));
    }

    /// <summary>Whether <paramref name="window"/> still exists.</summary>
    public static bool Exists(nint window) => window != 0 && IsWindow(window);

    /// <summary>Brings <paramref name="window"/> to the front; allowed while Mindweave is in front.</summary>
    public static bool BringToFront(nint window) => SetForegroundWindow(window);

    /// <summary>The full path of the executable of process <paramref name="pid"/>; null when it cannot be read.</summary>
    public static string? ImagePath(int pid)
    {
        var process = OpenProcess(ProcessQueryLimitedInformation, false, (uint)pid);
        if (process == 0)
        {
            return null;
        }

        try
        {
            const int Capacity = 1024;
            var buffer = stackalloc char[Capacity];
            var length = (uint)Capacity;
            return QueryFullProcessImageNameW(process, 0, buffer, &length) ? new string(buffer, 0, (int)length) : null;
        }
        finally
        {
            _ = CloseHandle(process);
        }
    }

    /// <summary>The name an application shows for itself: the description in its executable's version, else its file name.</summary>
    public static string? ApplicationName(int pid)
    {
        if (ImagePath(pid) is not { } path)
        {
            return null;
        }

        string? description = null;
        string? product = null;
        try
        {
            var version = FileVersionInfo.GetVersionInfo(path);
            description = version.FileDescription;
            product = version.ProductName;
        }
        catch (FileNotFoundException)
        {
        }

        return WindowsApplications.Name(description, product, path);
    }

    /// <summary>
    /// The mandatory integrity level of process <paramref name="pid"/> (0x2000 medium, 0x3000 high: run as administrator);
    /// <see cref="WindowsApplications.Unknown"/> when its token cannot be read, <see cref="WindowsApplications.Denied"/> when
    /// the system refused, which for a process Mindweave may see is one that runs higher.
    /// </summary>
    public static int IntegrityLevel(int pid)
    {
        var process = pid == Environment.ProcessId ? GetCurrentProcess() : OpenProcess(ProcessQueryLimitedInformation, false, (uint)pid);
        if (process == 0)
        {
            return Marshal.GetLastPInvokeError() == ErrorAccessDenied ? WindowsApplications.Denied : WindowsApplications.Unknown;
        }

        try
        {
            if (!OpenProcessToken(process, TokenQuery, out var token))
            {
                return Marshal.GetLastPInvokeError() == ErrorAccessDenied ? WindowsApplications.Denied : WindowsApplications.Unknown;
            }

            try
            {
                _ = GetTokenInformation(token, TokenIntegrityLevel, 0, 0, out var size);
                if (size == 0)
                {
                    return WindowsApplications.Unknown;
                }

                var buffer = Marshal.AllocHGlobal((int)size);
                try
                {
                    if (!GetTokenInformation(token, TokenIntegrityLevel, buffer, size, out _))
                    {
                        return WindowsApplications.Unknown;
                    }

                    // TOKEN_MANDATORY_LABEL starts with SID_AND_ATTRIBUTES, whose first member is the SID; the level is its last sub-authority.
                    var sid = Marshal.ReadIntPtr(buffer);
                    var count = Marshal.ReadByte(GetSidSubAuthorityCount(sid));
                    return count == 0 ? WindowsApplications.Unknown : Marshal.ReadInt32(GetSidSubAuthority(sid, (uint)(count - 1)));
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }
            finally
            {
                _ = CloseHandle(token);
            }
        }
        finally
        {
            if (pid != Environment.ProcessId)
            {
                _ = CloseHandle(process);
            }
        }
    }

    private static int ProcessOf(nint window)
    {
        _ = GetWindowThreadProcessId(window, out var pid);
        return (int)pid;
    }

    private static string? Title(nint window)
    {
        var length = GetWindowTextLengthW(window);
        if (length <= 0)
        {
            return null;
        }

        var buffer = new char[length + 1];
        fixed (char* start = buffer)
        {
            var copied = GetWindowTextW(window, start, buffer.Length);
            return copied > 0 ? new string(start, 0, copied) : null;
        }
    }

    [LibraryImport(User32)]
    private static partial nint GetForegroundWindow();

    [LibraryImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint window);

    [LibraryImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindow(nint window);

    [LibraryImport(User32)]
    private static partial uint GetWindowThreadProcessId(nint window, out uint processId);

    [LibraryImport(User32, SetLastError = true)]
    private static partial int GetWindowTextLengthW(nint window);

    [LibraryImport(User32, SetLastError = true)]
    private static partial int GetWindowTextW(nint window, char* text, int maxCount);

    [LibraryImport(User32, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowExW(nint parent, nint after, string? className, string? title);

    [LibraryImport(Kernel32, SetLastError = true)]
    private static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint processId);

    [LibraryImport(Kernel32)]
    private static partial nint GetCurrentProcess();

    [LibraryImport(Kernel32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);

    [LibraryImport(Kernel32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryFullProcessImageNameW(nint process, uint flags, char* name, uint* size);

    [LibraryImport(Advapi32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenProcessToken(nint process, uint access, out nint token);

    [LibraryImport(Advapi32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetTokenInformation(nint token, int informationClass, nint information, uint length, out uint returned);

    [LibraryImport(Advapi32)]
    private static partial nint GetSidSubAuthorityCount(nint sid);

    [LibraryImport(Advapi32)]
    private static partial nint GetSidSubAuthority(nint sid, uint index);
}

/// <summary>The window in front: its handle, the process of the application it shows, and its title.</summary>
internal sealed record ForegroundWindow(nint Handle, int ProcessId, string? Title);

/// <summary>Rules about another application on Windows that need no system call, so they can be checked anywhere.</summary>
internal static class WindowsApplications
{
    /// <summary>An integrity level that could not be read.</summary>
    public const int Unknown = -1;

    /// <summary>The system refused to say: for a process Mindweave can see, one that runs at a higher level.</summary>
    public const int Denied = -2;

    /// <summary>
    /// The name to show for an application: the description its executable gives (what Task Manager shows), else its product
    /// name, else the file name without ".exe". Descriptions some applications leave as a placeholder are passed over.
    /// </summary>
    public static string? Name(string? description, string? product, string? path)
    {
        foreach (var candidate in new[] { description, product })
        {
            var name = candidate?.Trim();
            if (!string.IsNullOrEmpty(name) && !name.Equals("Application", StringComparison.OrdinalIgnoreCase))
            {
                return name;
            }
        }

        var file = string.IsNullOrWhiteSpace(path) ? null : Path.GetFileNameWithoutExtension(path.Replace('\\', '/').Split('/')[^1]);
        return string.IsNullOrWhiteSpace(file) ? null : file;
    }

    /// <summary>
    /// Whether an application at <paramref name="theirs"/> runs above Mindweave at <paramref name="ours"/>: run as
    /// administrator while Mindweave is not. Windows then keeps Mindweave from reading it or sending it keys (UIPI). A level the
    /// system refused to give counts as higher; one that could not be read does not, so a reading is still tried.
    /// </summary>
    public static bool RunsAbove(int ours, int theirs) =>
        theirs == Denied ? ours < 0x3000 : ours >= 0 && theirs > ours;
}
