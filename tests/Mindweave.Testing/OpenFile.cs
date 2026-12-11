using System.Text;

namespace Mindweave.Testing;

/// <summary>
/// Reading a file the app may hold open or be writing just then, such as the day's log or the database. It is opened with
/// full sharing, which Windows requires while a writer holds it (File.ReadAllText asks the writer to give up its write
/// access and fails); a busy one is tried again for a moment.
/// </summary>
public static class OpenFile
{
    public static byte[] ReadAllBytes(string file)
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

    public static string ReadAllText(string file) => Encoding.UTF8.GetString(ReadAllBytes(file));
}
