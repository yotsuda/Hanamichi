using System.Globalization;
using Hanamichi.Core.Cameras;

namespace Hanamichi.Core.Stages;

/// <summary>
/// The colours a light, the screen or the floor may be named (M5, DESIGN.md 8.3): the names lighting people say, as red,
/// green and blue from 0 to 1 (gel-like: a coloured light is saturated), and `#rrggbb`.
/// </summary>
public static class LightColours
{
    public static readonly IReadOnlyDictionary<string, Vec3> Named = new Dictionary<string, Vec3>
    {
        ["white"] = new(1, 1, 1),
        ["warm"] = new(1, 0.78, 0.55),     // a tungsten white, about 3200 K
        ["cool"] = new(0.75, 0.85, 1),     // a daylight white
        ["red"] = new(1, 0.08, 0.05),
        ["orange"] = new(1, 0.45, 0.08),
        ["amber"] = new(1, 0.62, 0.18),
        ["yellow"] = new(1, 0.9, 0.2),
        ["lime"] = new(0.6, 1, 0.15),
        ["green"] = new(0.1, 1, 0.25),
        ["cyan"] = new(0.1, 0.85, 1),
        ["blue"] = new(0.1, 0.25, 1),
        ["uv"] = new(0.35, 0.05, 1),
        ["purple"] = new(0.6, 0.15, 1),
        ["magenta"] = new(1, 0.12, 0.65),
        ["pink"] = new(1, 0.45, 0.75),
        ["black"] = new(0.03, 0.03, 0.035),
        ["grey"] = new(0.35, 0.35, 0.39),
    };

    public static bool IsName(string word) => Named.ContainsKey(word);

    /// <summary>A colour as written (a name or `#rrggbb`), or null when it is neither.</summary>
    public static Vec3? Of(string text)
    {
        if (Named.TryGetValue(text, out var named))
            return named;
        if (text.Length == 7 && text[0] == '#' && int.TryParse(text.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb))
            return new Vec3(((rgb >> 16) & 255) / 255.0, ((rgb >> 8) & 255) / 255.0, (rgb & 255) / 255.0);
        return null;
    }

    /// <summary>How bright a colour looks (Rec. 709 luma), 0 to 1.</summary>
    public static double Luma(Vec3 c) => 0.2126 * c.X + 0.7152 * c.Y + 0.0722 * c.Z;

    /// <summary>`#rrggbb` of a colour.</summary>
    public static string Hex(Vec3 c)
    {
        static int B(double v) => (int)Math.Round(Math.Clamp(v, 0, 1) * 255);
        return $"#{B(c.X):x2}{B(c.Y):x2}{B(c.Z):x2}";
    }

    /// <summary>The name of a colour if it is a named one, else `#rrggbb`.</summary>
    public static string Name(Vec3 c)
    {
        foreach (var (name, value) in Named)
            if ((value - c).Length < 1e-6)
                return name;
        return Hex(c);
    }
}
