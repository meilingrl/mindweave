using Mindweave.Application.Resources;
using Mindweave.Core.Resources;

namespace Mindweave.Desktop.ViewModels.Quotes;

/// <summary>
/// A list of quotes that can give the picture of a picture quote (requirements §10.11.1): the composer, the quote panel. The
/// view asks the list its quote belongs to, so a quote needs no service of its own.
/// </summary>
public interface IQuotePictureSource
{
    /// <summary>The picture's bytes; null when it is gone or cannot be read.</summary>
    Task<byte[]?> PictureAsync(ResourceId picture);
}

/// <summary>Reading a picture quote's original.</summary>
public static class QuotePictures
{
    public static async Task<byte[]?> ReadAsync(IResources? resources, ResourceId picture)
    {
        if (resources is null || await resources.OpenOriginalAsync(picture, CancellationToken.None) is not { } stream)
        {
            return null;
        }

        await using (stream)
        {
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer);
            return buffer.ToArray();
        }
    }
}
