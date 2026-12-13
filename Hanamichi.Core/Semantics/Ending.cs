using Hanamichi.Core.Syntax;

namespace Hanamichi.Core.Semantics;

/// <summary>
/// How the film ends after its last shot (DESIGN.md 8.10): the last picture stays <see cref="Hold"/> seconds, then goes
/// to black in <see cref="Fade"/> seconds, while the song's last notes ring out and fade with it. Both 0: the film
/// stops with the last shot.
/// </summary>
public sealed record Ending(double Hold, double Fade)
{
    /// <summary>Without an `ending` line: a second of stillness, then two seconds to black.</summary>
    public static readonly Ending Default = new(1, 2);

    public static readonly Ending None = new(0, 0);

    /// <summary>How long the film runs past its last shot.</summary>
    public double Length => Hold + Fade;

    private const double Longest = 30;

    public static Ending Bind(SyntaxTree tree, Action<string, DiagnosticSeverity, TextSpan, string> say)
    {
        foreach (var extra in tree.Endings.Skip(1))
            say("HM1003", DiagnosticSeverity.Warning, extra.Span, "The file already has an `ending`; this one is not used.");
        if (tree.Endings.Count == 0)
            return Default;
        var line = tree.Endings[0];
        if (line.None)
            return None;
        double Seconds(Located<double>? given, string word)
        {
            if (given is not { } s)
                return 0;
            if (s.Value is >= 0 and <= Longest)
                return s.Value;
            say("HM1049", DiagnosticSeverity.Error, s.Span, $"`{word}` is from 0s to {Longest}s.");
            return Math.Clamp(s.Value, 0, Longest);
        }
        return new Ending(Seconds(line.Hold, "hold"), Seconds(line.Fade, "fade"));
    }
}