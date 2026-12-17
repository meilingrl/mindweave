using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Mindweave.Application.Preferences;
using Mindweave.Desktop.Themes;

namespace Mindweave.Desktop.Services;

/// <summary>Puts appearance choices into effect at once, without a restart (D-022, D-027).</summary>
public interface IThemeApplier
{
    void Apply(Appearance appearance);

    void ApplyBoldColour(BoldColour colour);

    void ApplyAccent(AccentChoice choice, bool animate = false);
}

/// <summary>
/// Applies the theme, accent and bold ink independently. Subscribes to platform colours only while
/// the accent follows the system, even if the reader has fixed the theme to light or dark.
/// </summary>
internal sealed class AvaloniaThemeApplier : IThemeApplier, IDisposable
{
    private IPlatformSettings? _platform;
    private bool _disposed;
    private int _revision;

    public void ApplyAccent(AccentChoice choice, bool animate = false)
    {
        if (_disposed || Avalonia.Application.Current is not { } app)
        {
            return;
        }

        _revision++;
        var settings = choice.Colour == AccentColour.System ? app.PlatformSettings : null;
        if (!ReferenceEquals(settings, _platform))
        {
            StopWatching();
            _platform = settings;
            if (_platform is not null)
            {
                _platform.ColorValuesChanged += OnColoursChanged;
            }
        }

        var duration = animate && Views.Motion.Enabled ? Views.Motion.Base * Views.Motion.DurationScale : TimeSpan.Zero;
        AccentPalette.Apply(app, choice, SystemColour(settings), duration);
    }

    private static Color? SystemColour(IPlatformSettings? settings)
    {
        try
        {
            return settings?.GetColorValues().AccentColor1;
        }
        catch (Exception ex) when (!UiExceptionGuard.IsFatal(ex))
        {
            DesktopLog.Swallowed(ex);
            return null;
        }
    }

    internal void OnColoursChanged(object? sender, PlatformColorValues e)
    {
        var revision = _revision;
        Dispatcher.UIThread.Post(() =>
        {
            // A notification can arrive after a restore, a new choice, or the end of this session.
            if (_platform is not null && revision == _revision && Avalonia.Application.Current is { } app)
            {
                AccentPalette.Apply(app, new AccentChoice(AccentColour.System), e.AccentColor1);
            }
        });
    }

    public void Dispose()
    {
        _disposed = true;
        StopWatching();
    }

    private void StopWatching()
    {
        if (_platform is not null)
        {
            _platform.ColorValuesChanged -= OnColoursChanged;
            _platform = null;
        }
    }

    /// <summary>The resource bold text in answers is drawn with (Styles/Conversation.axaml).</summary>
    public const string BoldTextKey = "BoldText";

    public void Apply(Appearance appearance)
    {
        if (Avalonia.Application.Current is { } app)
        {
            app.RequestedThemeVariant = Variant(appearance);
        }
    }

    public void ApplyBoldColour(BoldColour colour)
    {
        if (Avalonia.Application.Current is { } app)
        {
            ApplyBoldColour(app, colour);
        }
    }

    /// <summary>
    /// Each theme's BoldText becomes that theme's value of the chosen colour (Themes/Colors.axaml), so the colour follows
    /// a later theme switch too; the bold weight follows the colour (<see cref="Markdown.BoldWeight"/>).
    /// </summary>
    public static void ApplyBoldColour(Avalonia.Application app, BoldColour colour)
    {
        ArgumentNullException.ThrowIfNull(app);
        var source = ResourceKey(colour);
        foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            if (app.TryGetResource(source, variant, out var brush))
            {
                if (!app.Resources.ThemeDictionaries.TryGetValue(variant, out var provider))
                {
                    provider = new ResourceDictionary();
                    app.Resources.ThemeDictionaries[variant] = provider;
                }

                ((IResourceDictionary)provider)[BoldTextKey] = brush;
            }
        }

        Markdown.BoldWeight.Use(Markdown.BoldWeight.For(colour));
    }

    public static string ResourceKey(BoldColour colour) => BoldTextKey + colour;

    public static ThemeVariant Variant(Appearance appearance) => appearance switch
    {
        Appearance.Light => ThemeVariant.Light,
        Appearance.Dark => ThemeVariant.Dark,
        _ => ThemeVariant.Default,
    };
}
