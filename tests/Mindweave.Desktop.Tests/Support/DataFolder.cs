using System.Text;

namespace Mindweave.Desktop.Tests;

/// <summary>Reading the data folder while the app holds its files open, for the erase tests.</summary>
internal static class DataFolder
{
    /// <summary>Whether any file under the data folder holds the marker, as UTF-8 bytes.</summary>
    public static bool MarkerInDataFolder(DesktopHarness app, string marker)
    {
        var needle = Encoding.UTF8.GetBytes(marker);
        return Directory.EnumerateFiles(app.Paths.DataDirectory, "*", SearchOption.AllDirectories)
            .Where(HoldsContent)
            .Any(file => ReadWhileOpen(file).AsSpan().IndexOf(needle) >= 0);
    }

    /// <summary>
    /// Every file but the write-ahead log's shared-memory index ("-shm"). It holds only page numbers and checksums, never
    /// row content, and the open database keeps it locked: .NET's own file lock on macOS then refuses to open it, sharing
    /// or not (the dispatcher's merge run, 2026-11-30).
    /// </summary>
    public static bool HoldsContent(string file) => !file.EndsWith("-shm", StringComparison.Ordinal);

    /// <summary>
    /// A file the app may hold open or be writing just then. It is opened with full sharing, which Windows requires while
    /// the database holds it (File.ReadAllBytes asks the writer to give up its write access); a busy one is tried again
    /// for a moment.
    /// </summary>
    public static byte[] ReadWhileOpen(string file)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var memory = new MemoryStream();
                stream.CopyTo(memory);
                return memory.ToArray();
            }
            catch (IOException) when (attempt < 20 && File.Exists(file))
            {
                Thread.Sleep(50);
            }
        }
    }
}
