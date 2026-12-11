using System.Globalization;
using Hanamichi.Core.Cameras;
using Hanamichi.Core.Semantics;
using Hanamichi.Core.Syntax;

namespace Hanamichi.Core.Stages;

/// <summary>
/// What the lights and the stage are checked for (M5, DESIGN.md 8.3, HM4xxx), as warnings: a shot of someone in the dark
/// (HM4001), lights flashing more than three times a second (HM4002), a dancer past the stage's edge (HM4004). (HM4003, a
/// tilt a fixture cannot reach, is said where the cue is bound.)
/// </summary>
public static class StageChecks
{
    private static string N(double value) => Math.Round(value, 1).ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Light on a point below this is dark: a sum of the beams that take it in, each its level times its colour's brightness
    /// times its kind's (<see cref="LightShow.Brightness"/>); a white wash at full on a face is 0.5.
    /// </summary>
    public const double Dark = 0.2;

    /// <summary>More flashes than this in any second is HM4002 (the limit of broadcasters' guidelines and WCAG 2.3.1).</summary>
    public const int FlashesPerSecond = 3;

    public static void Check(BoundFile bound, List<Diagnostic> diagnostics)
    {
        if (bound.Stage is not { } stage)
            return;
        void Say(string code, TextSpan span, string message) => diagnostics.Add(new Diagnostic(code, DiagnosticSeverity.Warning, span, message));
        Darkness(bound, stage, Say);
        Flashes(bound, stage, Say);
        Edges(bound, stage, Say);
    }

    /// <summary>How much light falls on a point at a frame: every beam that takes it in, by its level and its colour's brightness.</summary>
    public static double LightOn(Stage stage, Vec3 point, int frame)
    {
        var show = stage.Show;
        double sum = 0;
        for (int u = 0; u < show.Units.Count; u++)
        {
            var look = show.Look(u, frame);
            if (look.Level <= 0)
                continue;
            var from = show.Units[u].Position;
            var axis = (look.Aim - from).Normalized();
            var to = (point - from).Normalized();
            double off = Math.Acos(Math.Clamp(axis.Dot(to), -1, 1)) * 180 / Math.PI, half = look.Angle / 2;
            double inside = off <= half * 0.8 ? 1 : off >= half * 1.15 ? 0 : (half * 1.15 - off) / (half * 0.35);
            sum += look.Level * LightColours.Luma(look.Colour) * inside * LightShow.Brightness(show.Units[u].Kind);
        }
        return sum;
    }

    private static void Darkness(BoundFile bound, Stage stage, Action<string, TextSpan, string> say)
    {
        if (bound.Dance is not { } dance || stage.Show.Units.Count == 0)
            return;
        foreach (var shot in bound.Shots)
        {
            var (first, last) = dance.FramesOf(shot.Start, shot.End);
            foreach (var target in shot.Look.Where(t => !t.IsThing).GroupBy(t => t.Figure).Select(g => g.First()))
            {
                var figure = dance.Figures.FirstOrDefault(f => f.Name == target.Figure);
                if (figure is null || target.Joints.Count == 0)
                    continue;
                int dark = 0, count = 0, firstDark = -1;
                for (int f = first; f <= last; f += 2)
                {
                    var point = target.Joints.Aggregate(Vec3.Zero, (a, j) => a + figure.Joint(f, j)) * (1.0 / target.Joints.Count);
                    count++;
                    if (LightOn(stage, point, f) < Dark)
                    {
                        dark++;
                        if (firstDark < 0)
                            firstDark = f;
                    }
                }
                if (count > 0 && dark * 2 > count)
                {
                    double seconds = dark * 2 / dance.Fps;
                    say("HM4001", target.Span, $"{target.Figure} is in the dark for {N(Math.Min(seconds, shot.Length))} s of this shot (from {N(firstDark / dance.Fps)} s): light them (a cue: pin on {target.Figure}), or film someone in the light.");
                }
            }
        }
    }

    private static void Flashes(BoundFile bound, Stage stage, Action<string, TextSpan, string> say)
    {
        var show = stage.Show;
        double fps = show.Fps;
        var tracks = new List<(string Name, Func<int, double> Level)>();
        for (int u = 0; u < show.Units.Count; u++)
        {
            int unit = u;
            tracks.Add((show.Units[u].Label, f => show.Look(unit, f).Level));
        }
        if (stage.Screen is not null)
            tracks.Add(("the screen", f => show.Screen(f).Level));
        var said = new HashSet<CueSyntax>();
        foreach (var (name, level) in tracks)
        {
            var edges = new List<int>();
            bool high = false;
            double peak = 0, low = level(0);
            for (int f = 1; f < show.Frames; f++)
            {
                double v = level(f);
                if (!high)
                {
                    low = Math.Min(low, v);
                    if (v - low >= 0.3)
                    {
                        edges.Add(f);
                        high = true;
                        peak = v;
                    }
                }
                else
                {
                    peak = Math.Max(peak, v);
                    if (v <= peak - 0.3)
                    {
                        high = false;
                        low = v;
                    }
                }
            }
            int window = (int)Math.Round(fps);
            for (int i = 0, j = 0; i < edges.Count; i++)
            {
                while (edges[i] - edges[j] >= window)
                    j++;
                int count = i - j + 1;
                if (count <= FlashesPerSecond)
                    continue;
                double seconds = edges[j] / fps;
                // Said on the cue that set it going, once a cue.
                var cue = stage.Cues.SelectMany(c => c.Starts.Select(s => (Start: s, Cue: c))).Where(x => x.Start <= seconds + 1e-6).OrderBy(x => x.Start).LastOrDefault().Cue;
                var span = cue?.Syntax.Span ?? stage.Deck.Span;
                if (cue is not null && !said.Add(cue.Syntax))
                    break;
                double rate = edges.Count(e => e >= edges[j] && e < edges[j] + window * 4) / 4.0;
                say("HM4002", span, $"The lights flash more than {FlashesPerSecond} times a second from {N(seconds)} s ({name}, about {N(Math.Max(rate, count))} a second): flashing that fast can bring on seizures in people with photosensitive epilepsy, and broadcasters and the web (WCAG 2.3.1) keep under {FlashesPerSecond}. Slow it (strobe 1/2, pulse beat).");
                break;
            }
        }
    }

    private static void Edges(BoundFile bound, Stage stage, Action<string, TextSpan, string> say)
    {
        if (bound.Dance is not { } dance)
            return;
        var deck = stage.Deck;
        var feet = new[] { "leftAnkle", "leftToe", "rightAnkle", "rightToe" }.Select(dance.JointIndex).Where(j => j >= 0).ToList();
        if (feet.Count == 0)
            return;
        foreach (var figure in dance.Figures)
        {
            double worst = 0;
            int at = -1;
            string edge = "";
            for (int f = 0; f < figure.Frames.Count; f++)
            {
                foreach (int j in feet)
                {
                    var p = figure.Joint(f, j);
                    double past = Math.Max(Math.Max(p.X - deck.Width / 2, -deck.Width / 2 - p.X), Math.Max(p.Z - deck.Depth / 2, -deck.Depth / 2 - p.Z));
                    if (past > 0.02 && at < 0)
                        at = f;
                    if (past > worst + 1e-9)
                    {
                        worst = past;
                        edge = p.Z - deck.Depth / 2 >= past - 1e-9 ? "front" : -deck.Depth / 2 - p.Z >= past - 1e-9 ? "back" : p.X > 0 ? "stage-left" : "stage-right";
                    }
                }
            }
            if (at >= 0)
                say("HM4004", deck.Span, $"{figure.Name} steps off the stage from {N(at / dance.Fps)} s (up to {Math.Round(worst, 2).ToString(CultureInfo.InvariantCulture)} m past its {edge} edge): make the stage bigger, or move them in the Shosa file.");
        }
    }
}
