using Avalonia.Media;

namespace Mindweave.Desktop.Themes;

/// <summary>
/// Light and dark shades of one sRGB colour. The Oklab matrices follow CSS Color 4. Scaling a and b
/// together varies OKLCH chroma at constant hue, including near the edge of the sRGB gamut.
/// </summary>
internal readonly struct AccentTint
{
    private readonly Color _seed;
    private readonly double _a;
    private readonly double _b;
    private readonly double _chroma;
    private readonly double _lightness;

    public AccentTint(Color colour)
    {
        _seed = Color.FromRgb(colour.R, colour.G, colour.B);
        var r = Linear(colour.R);
        var g = Linear(colour.G);
        var b = Linear(colour.B);
        var l = Math.Cbrt((0.4122214708 * r) + (0.5363325363 * g) + (0.0514459929 * b));
        var m = Math.Cbrt((0.2119034982 * r) + (0.6806995451 * g) + (0.1073969566 * b));
        var s = Math.Cbrt((0.0883024619 * r) + (0.2817188376 * g) + (0.6299787005 * b));
        _lightness = (0.2104542553 * l) + (0.7936177850 * m) - (0.0040720468 * s);
        _a = (1.9779984951 * l) - (2.4285922050 * m) + (0.4505937099 * s);
        _b = (0.0259040371 * l) + (0.7827717662 * m) - (0.8086757660 * s);
        _chroma = Math.Sqrt((_a * _a) + (_b * _b));
    }

    // The same brush is also used as ink on a selected row. Leave room for that surface,
    // for the button label and for two distinct states on either side of the theme switch.
    public (Color Normal, Color Hover, Color Pressed) Button(bool dark)
    {
        var lightness = _lightness;
        // An sRGB colour already fits. A round trip at the gamut boundary can lose a few RGB levels.
        var rest = _seed;
        if (!Readable(rest, dark))
        {
            var safe = dark ? 1d : 0d;
            var unsafeValue = lightness;
            for (var i = 0; i < 10; i++)
            {
                var mid = (safe + unsafeValue) / 2;
                if (Readable(At(mid), dark))
                {
                    safe = mid;
                }
                else
                {
                    unsafeValue = mid;
                }
            }

            lightness = safe;
            rest = At(safe);
        }

        var step = dark ? -0.058 : 0.058;
        var hover = At(lightness + step);
        if (Readable(hover, dark))
        {
            var nearEdge = dark ? lightness > 0.94 : lightness < 0.06;
            return (rest, hover, At(lightness + (nearEdge ? 2 * step : -step)));
        }

        return (rest, At(lightness - step), At(lightness - (2 * step)));

        // The dark label is tinted. Keep extra contrast for light buttons on the dark theme.
        static bool Readable(Color c, bool dark)
        {
            var luminance = (0.2126 * Linear(c.R)) + (0.7152 * Linear(c.G)) + (0.0722 * Linear(c.B));
            return dark ? luminance >= 0.29 : luminance <= 0.178;
        }
    }

    private Color At(double lightness) => Render(lightness, _chroma);

    public Color Shade(double lightness, double maxChroma)
    {
        // Let a pale seed stay a little lighter without losing the contrast of a text or border role.
        if (maxChroma > 0.065)
        {
            lightness += (_lightness - 0.5) * 0.105;
        }

        return Render(lightness, maxChroma);
    }

    private Color Render(double lightness, double maxChroma)
    {
        var high = _chroma < 0.00001 ? 0 : Math.Min(1, maxChroma / _chroma);
        var channels = Channels(lightness, high);
        if (!Fits(channels))
        {
            var low = 0d;
            for (var i = 0; i < 10; i++)
            {
                var mid = (low + high) / 2;
                if (Fits(Channels(lightness, mid)))
                {
                    low = mid;
                }
                else
                {
                    high = mid;
                }
            }

            channels = Channels(lightness, low);
        }

        return Color.FromRgb(Encoded(channels.R), Encoded(channels.G), Encoded(channels.B));
    }

    private static bool Fits((double R, double G, double B) c) =>
        c.R is >= 0 and <= 1 && c.G is >= 0 and <= 1 && c.B is >= 0 and <= 1;

    private (double R, double G, double B) Channels(double lightness, double scale)
    {
        var a = _a * scale;
        var b = _b * scale;
        var l = Cube(lightness + (0.3963377774 * a) + (0.2158037573 * b));
        var m = Cube(lightness - (0.1055613458 * a) - (0.0638541728 * b));
        var s = Cube(lightness - (0.0894841775 * a) - (1.2914855480 * b));
        return (
            (4.0767416621 * l) - (3.3077115913 * m) + (0.2309699292 * s),
            (-1.2684380046 * l) + (2.6097574011 * m) - (0.3413193965 * s),
            (-0.0041960863 * l) - (0.7034186147 * m) + (1.7076147010 * s));

        static double Cube(double n) => n * n * n;
    }

    private static double Linear(byte channel)
    {
        var x = channel / 255d;
        return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
    }

    private static byte Encoded(double linear)
    {
        var x = linear <= 0.0031308 ? linear * 12.92 : (1.055 * Math.Pow(linear, 1 / 2.4)) - 0.055;
        return (byte)Math.Round(Math.Clamp(x, 0, 1) * 255);
    }
}
