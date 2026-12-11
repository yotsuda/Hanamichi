using Hanamichi.Core.Syntax;

namespace Hanamichi.Core.Output;

/// <summary>The size, angle and side of a shot as the language writes them.</summary>
public static class Words
{
    public static string Of(ShotSize size) => size.ToString().ToLowerInvariant();

    public static string Of(ShotAngle angle) => angle.ToString().ToLowerInvariant();

    public static string Of(ShotSide side) => side switch
    {
        ShotSide.FrontLeft => "front-left",
        ShotSide.FrontRight => "front-right",
        ShotSide.BackLeft => "back-left",
        ShotSide.BackRight => "back-right",
        _ => side.ToString().ToLowerInvariant(),
    };

    /// <summary>What a shot is, in short, as the preview shows it while it plays: "medium  low  over bob  alice  dolly in".</summary>
    public static string Label(Semantics.BoundShot shot, Semantics.BoundOver? solvedOver = null)
    {
        var words = new List<string>();
        if (shot.Size is { } size)
            words.Add(Of(size));
        if (shot.At is null && shot.Angle != ShotAngle.Eye)
            words.Add(Of(shot.Angle));
        if (shot.At is { } at)
            words.Add(FormattableString.Invariant($"at {Math.Round(at.X, 2)} {Math.Round(at.Y, 2)} {Math.Round(at.Z, 2)}"));
        if (shot.Lens is { } lens)
            words.Add(FormattableString.Invariant($"lens {lens}"));
        if (shot.At is null && shot.Over is null && shot.Side != ShotSide.Front)
            words.Add("from " + Of(shot.Side));
        if ((solvedOver ?? shot.Over) is { } over)
            words.Add("over " + over);
        words.Add(string.Join(" ", shot.Look.Select(t => t.ToString())));
        if (shot.Move is { } move)
            words.Add(Of(move));
        return string.Join("  ", words);
    }

    /// <summary>A movement as written, tidied: "dolly in to close", "pan left 30", "dolly out 0.5m", "follow".</summary>
    public static string Of(MoveSyntax move)
    {
        var words = new List<string> { move.Kind.ToString().ToLowerInvariant() };
        if (move.Way != MoveWay.None)
            words.Add(move.Way.ToString().ToLowerInvariant());
        if (move.ToSize is { } size)
            words.Add("to " + Of(size.Value));
        if (move.ToAngle is { } angle)
            words.Add("to " + Of(angle.Value));
        if (move.To.Count > 0)
            words.Add("to " + string.Join(" ", move.To.Select(t => t.Part is { } p ? $"{t.Name.Value}.{p.Value}" : t.Name.Value)));
        if (move.Amount is { } amount)
        {
            string n = Math.Round(amount, 3).ToString(System.Globalization.CultureInfo.InvariantCulture);
            words.Add(move.Kind is MoveKind.Dolly or MoveKind.Truck or MoveKind.Crane or MoveKind.Track ? n + "m" : n);
        }
        return string.Join(" ", words);
    }
}
