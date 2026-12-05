using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Mindweave.Core.Conversations;
using Mindweave.Desktop.ViewModels.Quotes;
using Mindweave.Desktop.Views.Conversations;

namespace Mindweave.Desktop.Views.Quotes;

/// <summary>
/// The thumbnail of a picture quote in a list of quotes (requirements §10.11.1). Its data context is the quote's
/// <see cref="QuotePicture"/>; the picture is asked of the nearest list above it that can give one
/// (<see cref="IQuotePictureSource"/>), and decoded at the size shown.
/// </summary>
public sealed class QuotePictureImage : Image
{
    /// <summary>The width a thumbnail is decoded at: twice what it shows, for a sharp picture on a Retina screen.</summary>
    private const int DecodeWidth = 480;

    private QuotePicture? _shown;

    protected override Type StyleKeyOverride => typeof(Image);

    protected override void OnAttachedToLogicalTree(LogicalTreeAttachmentEventArgs e)
    {
        base.OnAttachedToLogicalTree(e);
        _ = LoadAsync();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _ = LoadAsync();
    }

    private async Task LoadAsync()
    {
        if (DataContext is not QuotePicture picture || ReferenceEquals(picture, _shown) || ((ILogical)this).IsAttachedToLogicalTree is false)
        {
            return;
        }

        var source = this.GetLogicalAncestors().OfType<StyledElement>().Select(a => a.DataContext).OfType<IQuotePictureSource>().FirstOrDefault();
        if (source is null)
        {
            return;
        }

        _shown = picture;
        var bytes = await source.PictureAsync(picture.Resource);
        if (ReferenceEquals(DataContext, picture))
        {
            Source = AttachmentImages.Decode(bytes, DecodeWidth);
        }
    }
}
