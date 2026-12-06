using System.Globalization;
using System.Text;
using Mindweave.Application.Preferences;

namespace Mindweave.Infrastructure.Hosting;

/// <summary>
/// The files <c>zoom</c> and <c>text-size</c> in the channel's data folder, each holding a whole number (requirements
/// §10.12, architecture §3.6). Missing, unreadable or unknown content means the default; a write goes through a temporary
/// file and a move. Erasing all data leaves them, as it leaves the language file.
/// </summary>
public sealed class FileViewSizeChoice(string dataFolder) : IViewSizeChoice
{
    public const string ZoomFileName = "zoom";

    public const string TextSizeFileName = "text-size";

    public int ReadZoom() => ZoomLevel.Normalize(Read(ZoomFileName) ?? ZoomLevel.Default);

    public int ReadTextSize() => TextSizeLevel.Normalize(Read(TextSizeFileName) ?? TextSizeLevel.Default);

    public Task<bool> WriteZoomAsync(int percent) => WriteAsync(ZoomFileName, ZoomLevel.Normalize(percent));

    public Task<bool> WriteTextSizeAsync(int pixels) => WriteAsync(TextSizeFileName, TextSizeLevel.Normalize(pixels));

    private int? Read(string fileName)
    {
        try
        {
            var content = File.ReadAllText(Path.Combine(dataFolder, fileName), Encoding.UTF8).Trim();
            return int.TryParse(content, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private async Task<bool> WriteAsync(string fileName, int value)
    {
        var temp = Path.Combine(dataFolder, $".{fileName}.{Guid.NewGuid():N}.tmp");
        try
        {
            Directory.CreateDirectory(dataFolder);
            await File.WriteAllTextAsync(temp, value.ToString(CultureInfo.InvariantCulture), new UTF8Encoding(false)).ConfigureAwait(false);
            File.Move(temp, Path.Combine(dataFolder, fileName), overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try
            {
                File.Delete(temp);
            }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
            }

            return false;
        }
    }
}
