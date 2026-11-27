using System.Globalization;
using Bamen.Core.Scenes;
using Bamen.Core.Semantics;
using Bamen.Core.Syntax;

namespace Bamen.Core.Output;

/// <summary>
/// What `bamen check` says, as lines of text (the language server will hand the same to an AI
/// assistant in the editor, as Shosa's does).
/// </summary>
public static class CheckReport
{
    private static string N(double value) => Math.Round(value, 3).ToString(CultureInfo.InvariantCulture);

    /// <summary>A line for each diagnostic: <c>FILE(line,column): severity CODE: message</c>.</summary>
    public static IEnumerable<string> Problems(BamenCompilation compilation, string path)
    {
        foreach (var d in compilation.Diagnostics)
        {
            var (line, column) = BamenCompilation.LineColumn(compilation.Tree.Text, d.Span.Start);
            yield return $"{path}({line},{column}): {d.Severity.ToString().ToLowerInvariant()} {d.Code}: {d.Message}";
        }
    }

    /// <summary>
    /// <c>FILE: no problems</c> when there is no diagnostic; then the dance (its dancers, length,
    /// tempo and time) and every shot: when it plays in bars and seconds, its size, angle, side and
    /// what it looks at, defaults included, so a writer sees what was understood.
    /// </summary>
    public static IEnumerable<string> Summary(BamenCompilation compilation, string path)
    {
        if (compilation.Diagnostics.Count == 0)
            yield return $"{path}: no problems";
        var bound = compilation.Bound;
        if (bound.Dance is not { } dance)
            yield break;

        int bars = dance.BarAt(dance.TotalBeats - 1e-6);
        string tempo = string.Join(", ", dance.Tempos.Select(t => $"{N(t.Bpm)} bpm" + (t.Beat > 0 ? $" from beat {N(t.Beat + 1)}" : "")));
        string meter = string.Join(", ", dance.Meters.Select(m => $"{m.BeatsPerBar} beats a bar" + (m.Beat > 0 ? $" from beat {N(m.Beat + 1)}" : "")));
        if (bound.DanceFile is not null)
            yield return $"  dance {bound.DanceFile}: {dance.Figures.Count} dancers ({string.Join(", ", dance.Figures.Select(f => f.Name))}), "
                + $"{bars} bars = {N(dance.TotalBeats)} beats = {N(dance.TotalSeconds)} s; {tempo}; {meter}"
                + (dance.Music is { } music ? $"; music {music}" : "");
        else
            yield return $"  scene: {dance.Figures.Count} people ({string.Join(", ", dance.Figures.Select(f => f.Name))}), {N(dance.TotalSeconds)} s, counted in seconds (no song)";
        foreach (var line in Scene(bound))
            yield return line;

        foreach (var shot in bound.Shots)
        {
            double startBeat = dance.BeatAt(shot.Start), endBeat = dance.BeatAt(shot.End);
            string where = $"{N(shot.Start)}-{N(shot.End)} s ({N(shot.Length)} s)" + (bound.DanceFile is null ? "" : $", beats {N(startBeat + 1)}-{N(endBeat)}");
            string look = shot.Look.Count > 0 ? string.Join(" ", shot.Look) : "(nothing)";
            string how = shot.At is null && shot.Over is null
                ? $"{(shot.Size is { } size ? Words.Of(size) + " " : "")}{Words.Of(shot.Angle)} from {Words.Of(shot.Side)}"
                : shot.At is { } at ? FormattableString.Invariant($"{(shot.Size is { } s ? Words.Of(s) + " " : "")}at {N(at.X)} {N(at.Y)} {N(at.Z)}") + (shot.Lens is { } l ? $" lens {N(l)}" : "")
                : $"{(shot.Size is { } s2 ? Words.Of(s2) + " " : "")}{Words.Of(shot.Angle)}";
            var camera = compilation.Cameras.FirstOrDefault(c => ReferenceEquals(c.Shot, shot));
            // The shoulder as solved: the line of action may have chosen it (DESIGN.md 5.2, point 3).
            if ((camera?.Over ?? shot.Over) is { } over)
                how += $" over {over}" + (camera?.Over is { ShoulderSaid: false, LeftShoulder: true } ? " (the line's side)" : "");
            yield return $"  shot {shot.Number}: {where}; {how}; look {look}" + (shot.Move is { } move ? $"; {Words.Of(move)}" : "") + (shot.Cross ? "; cross" : "");
            if (camera is not null)
            {
                string Pose(Cameras.CameraPose pose)
                {
                    var p = pose.Position;
                    double pitch = Math.Round(pose.Pitch, 1);
                    var a = pose.Aim;
                    return $"({N(p.X)}, {N(p.Y)}, {N(p.Z)}), {N((pose.Aim - p).Length)} m from what it frames, "
                        + $"{(pitch == 0 ? "level" : pitch > 0 ? $"looking up {N(pitch)}°" : $"looking down {N(-pitch)}°")}, {N(pose.FocalLength)} mm, "
                        + $"aiming at ({N(a.X)}, {N(a.Y)}, {N(a.Z)})";
                }
                yield return $"    camera at {Pose(camera.Start)}";
                if (camera.Moves)
                    yield return $"    ends at {Pose(camera.End)}";
                var line = compilation.LineOf(camera);
                if (line.HasLine)
                {
                    string Seen(int side) => side == 0 ? "on the line" : $"{line.A} on the {(side > 0 ? "left" : "right")} of {line.B}";
                    string seen = line.Status == Cameras.LineStatus.Unrelated ? "" : $" ({Seen(line.StartSide)}" + (line.EndSide != line.StartSide ? $", ending {Seen(line.EndSide)})" : ")");
                    yield return $"    line{(line.Written ? "" : " (inferred)")}: {PlanView.Describe(line)}{seen}";
                }
            }
            // The lines spoken while the shot plays (M3).
            foreach (var say in bound.Dialogue.Where(s => s.Start < shot.End - 1e-6 && s.End > shot.Start + 1e-6))
                yield return $"    {say.Name} says \"{say.Text}\" ({N(say.Start)}-{N(say.End)} s)";
        }
    }

    /// <summary>The set, the props and the cast as understood (M3), defaults included.</summary>
    private static IEnumerable<string> Scene(BoundFile bound)
    {
        var set = bound.Scene;
        string P(double x, double z) => $"({N(x)}, {N(z)})";
        // As `facing` writes it: front, back, stageLeft, stageRight, or left 30 / right 30 from the front.
        string Facing(double degrees)
        {
            double d = Math.Round(Math.IEEERemainder(degrees, 360), 1);
            return Math.Abs(d) < 0.05 ? "front" : Math.Abs(Math.Abs(d) - 180) < 0.05 ? "back" : Math.Abs(d - 90) < 0.05 ? "stageLeft"
                : Math.Abs(d + 90) < 0.05 ? "stageRight" : d > 0 ? $"left {N(d)}" : $"right {N(-d)}";
        }
        if (set.Room is { } room)
        {
            var parts = new List<string> { $"room {N(room.Width)}x{N(room.Depth)} height {N(room.Height)}" };
            if (room.Open.Count > 0)
                parts.Add("open " + string.Join(" ", room.Open.Select(w => w.ToString().ToLowerInvariant())));
            parts.AddRange(room.Openings.Select(o => $"{(o.Door ? "door" : "window")} {o.Wall.ToString().ToLowerInvariant()} at {N(o.At)} width {N(o.Width)}"
                + (o.Door ? $" height {N(o.Height)}" : $" height {N(o.Height)} sill {N(o.Sill)}")));
            yield return "  set: " + string.Join("; ", parts);
        }
        foreach (var s in set.Shapes)
            yield return $"  {s.Kind} {(s.Name == s.Kind ? "" : s.Name + " ")}at {P(s.Position.X, s.Position.Z)} facing {Facing(s.Yaw)}, {N(s.Width)}x{N(s.Depth)} height {N(s.Height)}"
                + (s.Kind is "chair" or "sofa" ? $" (seat {N(s.Top)})" : s.Top < s.Height ? "" : $" (top {N(s.Top)})");
        foreach (var p in set.Props)
        {
            string Where(Placement placement) => placement switch
            {
                FloorPlacement f => $"at {P(f.X, f.Z)}" + (f.Up > 0 ? $" up {N(f.Up)}" : ""),
                OnPlacement o => $"on {o.Shape.Name}",
                HeldPlacement h => $"held {h.Figure}.{h.Joint}",
                _ => "?",
            };
            string places = string.Join(", ", p.Placements.Select((x, i) => i == 0 ? Where(x) : $"from {N(x.From)} s {Where(x)}"));
            yield return $"  prop {p.Name} {(p.File is null ? "(a grey box)" : p.File)}: {N(p.Width)}x{N(p.Depth)} height {N(p.Height)}; {places}";
        }
        if (set.Backdrop is { } b)
            yield return $"  backdrop {b.File}" + (b.Turn != 0 ? $" turn {N(b.Turn)}" : "");
        foreach (var c in bound.Cast)
            yield return $"  cast {c.Name}: {c.File} (dancer {c.Dancer}) at {P(c.At.X, c.At.Z)} facing {Facing(c.Facing)}{(c.Seat is { } seat ? $" (so that they sit on the {seat})" : "")}, moving from {N(c.Starts)} s for {N(c.Length)} s{(c.Loop ? ", looping" : "")}";
    }

}
