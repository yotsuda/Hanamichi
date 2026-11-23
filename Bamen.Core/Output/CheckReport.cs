using System.Globalization;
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
        yield return $"  dance {bound.DanceFile}: {dance.Figures.Count} dancers ({string.Join(", ", dance.Figures.Select(f => f.Name))}), "
            + $"{bars} bars = {N(dance.TotalBeats)} beats = {N(dance.TotalSeconds)} s; {tempo}; {meter}"
            + (dance.Music is { } music ? $"; music {music}" : "");

        foreach (var shot in bound.Shots)
        {
            double startBeat = dance.BeatAt(shot.Start), endBeat = dance.BeatAt(shot.End);
            string where = $"{N(shot.Start)}-{N(shot.End)} s ({N(shot.Length)} s), beats {N(startBeat + 1)}-{N(endBeat)}";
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
        }
    }

}
