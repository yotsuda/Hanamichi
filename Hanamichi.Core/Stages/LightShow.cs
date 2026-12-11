using Hanamichi.Core.Cameras;
using Hanamichi.Core.Dances;
using Hanamichi.Core.Semantics;

namespace Hanamichi.Core.Stages;

/// <summary>What a fixture gives at a moment: its level (0 to 1), colour, the point it aims at and its beam's width (degrees, the whole cone).</summary>
public readonly record struct LightLook(double Level, Vec3 Colour, Vec3 Aim, double Angle)
{
    public static LightLook Mix(LightLook a, LightLook b, double k) => new(
        a.Level + (b.Level - a.Level) * k, a.Colour + (b.Colour - a.Colour) * k, a.Aim + (b.Aim - a.Aim) * k, a.Angle + (b.Angle - a.Angle) * k);
}

/// <summary>Where a group points, resolved: at people (followed by a fixture that moves), at a place, by pan and tilt, or where it rests.</summary>
public abstract record LightAim;

/// <summary>`on zundamon upper`: the people (each a dancer and the joints meant), and how much of them the beam takes.</summary>
public sealed record PeopleAim(IReadOnlyList<(int Figure, IReadOnlyList<int> Joints)> People, string Size) : LightAim;

/// <summary>`at 0 1`, or someone a fixture that does not move was focused on when the cue began: a place, and the beam's width there when fitted.</summary>
public sealed record PointAim(Vec3 Point, double? Angle = null) : LightAim;

/// <summary>`pan 30 tilt 60`: degrees, tilt from straight down, pan round from the audience (+z) toward stage left (+x).</summary>
public sealed record PanTiltAim(double Pan, double Tilt) : LightAim;

/// <summary>An effect on the beat: its kind and period in beats; for a chase, which of how many this unit is.</summary>
public sealed record LightEffect(string Kind, double Period, double Delay);

/// <summary>
/// One change, resolved, for some units (or the screen): the values a cue sets; null is "as it was". A change that names a
/// group without a level lights it when it was off (DESIGN.md 8.4).
/// </summary>
public sealed record LightChange(IReadOnlyList<int> Units, bool Screen, double? Level, Vec3? Colour, LightAim? Aim, double? Zoom, LightEffect? Effect, bool Still, double Fade);

/// <summary>A moment the lights change: the second, and the changes in the order written.</summary>
public sealed record LightStep(double Seconds, IReadOnlyList<LightChange> Changes);

/// <summary>
/// What every fixture and the screen do at every frame of the dance (M5, DESIGN.md 8.4): the cues worked through in time,
/// each change holding until a later one changes the same values (as a lighting desk tracks), with fades and the effects on
/// the song's beat. Moving fixtures follow the people they are on from frame to frame; the others are focused on them once,
/// when the cue begins. Worked out once here, so that the preview, `hanamichi cues` and the checks see the same light.
/// </summary>
public sealed class LightShow
{
    /// <summary>How far a sweep swings each way, in degrees of pan.</summary>
    public const double SweepDegrees = 30;

    /// <summary>
    /// How much light a fixture of each kind at full puts on what it is aimed at, wherever it hangs (the preview scales each
    /// light's intensity by its distance to give this; the checks count with it). About 1 is a face well lit (DESIGN.md 8.3).
    /// </summary>
    public static double Brightness(string kind) => kind switch
    {
        "wash" => 0.5,
        "spot" => 0.8,
        "moving" => 0.6,
        "strobe" => 1.2,
        "led" => 0.5,
        _ => 0.9,   // followspot
    };

    /// <summary>The beam's width of each kind when it is not zoomed or fitted to someone (degrees, the whole cone).</summary>
    public static double DefaultAngle(string kind) => kind switch
    {
        "wash" => 40,
        "spot" => 20,
        "moving" => 10,
        "strobe" => 70,
        "led" => 60,
        _ => 8,   // followspot
    };

    private readonly LightLook[][] _looks;
    private readonly (double Level, Vec3 Colour)[] _screen;
    private readonly double[] _beats, _bars;

    public LightShow(double fps, IReadOnlyList<FixtureUnit> units, LightLook[][] looks, (double Level, Vec3 Colour)[] screen, double[] beats, double[] bars)
    {
        Fps = fps;
        Units = units;
        _looks = looks;
        _screen = screen;
        _beats = beats;
        _bars = bars;
    }

    /// <summary>The song's bar (from 0) at a frame, with how far into it: 2.5 is halfway through the third bar.</summary>
    public double BarAt(int frame) => _bars[Math.Clamp(frame, 0, Frames - 1)];

    /// <summary>The song's beat (counted from 0) at a frame: what moves on the beat moves with the song, its tempo changes too.</summary>
    public double BeatAt(int frame) => _beats[Math.Clamp(frame, 0, Frames - 1)];

    public double Fps { get; }
    public IReadOnlyList<FixtureUnit> Units { get; }
    public int Frames => _screen.Length;

    public LightLook Look(int unit, int frame) => _looks[unit][Math.Clamp(frame, 0, Frames - 1)];

    public (double Level, Vec3 Colour) Screen(int frame) => _screen[Math.Clamp(frame, 0, Frames - 1)];

    /// <summary>Pan and tilt (degrees) of a fixture at a place aiming at a point: tilt from straight down, pan from the audience toward stage left.</summary>
    public static (double Pan, double Tilt) PanTilt(Vec3 from, Vec3 to)
    {
        var d = (to - from).Normalized();
        return (Math.Atan2(d.X, d.Z) * 180 / Math.PI, Math.Acos(Math.Clamp(-d.Y, -1, 1)) * 180 / Math.PI);
    }

    /// <summary>The direction of a pan and tilt (the inverse of <see cref="PanTilt"/>).</summary>
    public static Vec3 Direction(double pan, double tilt)
    {
        double p = pan * Math.PI / 180, t = tilt * Math.PI / 180;
        return new Vec3(Math.Sin(t) * Math.Sin(p), -Math.Cos(t), Math.Sin(t) * Math.Cos(p));
    }

    private sealed class UnitState
    {
        public double Level;
        public Vec3 Colour = new(1, 1, 1);
        public LightAim? Aim;
        public double? Zoom;
        public LightEffect? Effect;
        public int Index, Count = 1;   // its place among the units its effect was given to (a chase goes round them)
    }

    /// <summary>Works the steps through every frame (<paramref name="frames"/> of the dance at its fps).</summary>
    public static LightShow Build(Dance? dance, StageDeck deck, IReadOnlyList<FixtureUnit> units, IReadOnlyList<LightStep> steps, StageScreen? screen, int frames)
    {
        double fps = dance?.Fps ?? 30;
        frames = Math.Max(1, frames);
        var ordered = steps.OrderBy(s => s.Seconds).ToList();
        bool anyCue = ordered.Count > 0;
        var looks = new LightLook[units.Count][];
        var states = units.Select(u => new UnitState
        {
            // Without a cue the stage is lit plainly so that it reads; with cues it is dark until the first.
            Level = anyCue ? 0 : 0.7,
            Colour = u.Kind == "wash" && !anyCue ? LightColours.Named["warm"] : new Vec3(1, 1, 1),
        }).ToArray();
        var fades = new (int Start, int Length, LightLook From)[units.Count];
        for (int u = 0; u < units.Count; u++)
        {
            looks[u] = new LightLook[frames];
            fades[u] = (0, 0, default);
        }
        var screenLooks = new (double, Vec3)[frames];
        var beats = new double[frames];
        var bars = new double[frames];
        int bar = 0;
        double screenLevel = screen is null ? 0 : 1;
        var screenColour = screen?.Colour ?? new Vec3(1, 1, 1);
        LightEffect? screenEffect = null;
        (int Start, int Length, double Level, Vec3 Colour) screenFade = (0, 0, screenLevel, screenColour);

        int next = 0;
        for (int f = 0; f < frames; f++)
        {
            double seconds = f / fps;
            while (next < ordered.Count && ordered[next].Seconds <= seconds + 1e-9)
            {
                var step = ordered[next++];
                foreach (var change in step.Changes)
                {
                    int fadeFrames = (int)Math.Round(change.Fade * fps);
                    if (change.Screen)
                    {
                        var (wasLevel, wasColour) = f > 0 ? screenLooks[f - 1] : (screenLevel, screenColour);
                        screenFade = (f, fadeFrames, wasLevel, wasColour);
                        screenLevel = change.Level ?? (screenLevel <= 0 ? 1 : screenLevel);
                        if (change.Colour is { } sc)
                            screenColour = sc;
                        if (change.Still)
                            screenEffect = null;
                        if (change.Effect is { } se)
                            screenEffect = se;
                    }
                    for (int k = 0; k < change.Units.Count; k++)
                    {
                        int u = change.Units[k];
                        var s = states[u];
                        var from = f > 0 ? looks[u][f - 1] : Resolve(dance, deck, units[u], s, f);
                        fades[u] = (f, fadeFrames, from);
                        s.Level = change.Level ?? (s.Level <= 0 ? 1 : s.Level);
                        if (change.Colour is { } c)
                            s.Colour = c;
                        if (change.Aim is { } written)
                        {
                            // How much of them, when not said: a followspot takes the upper body, the rest the whole.
                            var aim = written is PeopleAim { Size: "auto" } auto ? auto with { Size = units[u].Kind == "followspot" ? "upper" : "full" } : written;
                            // A fixture without motors is focused once: on where the people are as the cue begins.
                            s.Aim = aim is PeopleAim people && !units[u].Moves ? Fix(dance, units[u], people, f) : aim;
                        }
                        if (change.Zoom is { } z)
                            s.Zoom = z;
                        if (change.Still)
                            s.Effect = null;
                        if (change.Effect is { } e)
                        {
                            s.Effect = e;
                            s.Index = k;
                            s.Count = change.Units.Count;
                        }
                    }
                }
            }

            double beat = dance?.BeatAt(seconds) ?? seconds * 2;
            double beatsPerFrame = (dance?.BeatAt(seconds + 1 / fps) ?? (seconds + 1 / fps) * 2) - beat;
            beats[f] = beat;
            if (dance is not null)
            {
                // The bar, from 0, and how far into it: what flashes on the bar's first beat.
                while (dance.BeatAtBar(bar + 2) <= beat + 1e-9)
                    bar++;
                double from = dance.BeatAtBar(bar + 1), to = dance.BeatAtBar(bar + 2);
                bars[f] = bar + (beat - from) / Math.Max(1e-9, to - from);
            }
            else
                bars[f] = beat / 4;
            for (int u = 0; u < units.Count; u++)
            {
                var s = states[u];
                var look = Resolve(dance, deck, units[u], s, f);
                look = Apply(look, units[u], s, beat, beatsPerFrame);
                var (start, length, from) = fades[u];
                if (length > 0 && f - start < length)
                    look = LightLook.Mix(from, look, Smooth((f - start + 1) / (double)length));
                looks[u][f] = look;
            }

            double level = screenLevel;
            if (screenEffect is { Period: > 0 } fx)
                level *= Pulse(fx.Kind, beat / fx.Period, beatsPerFrame / fx.Period);
            var colour = screenColour;
            if (screenFade.Length > 0 && f - screenFade.Start < screenFade.Length)
            {
                double k = Smooth((f - screenFade.Start + 1) / (double)screenFade.Length);
                level = screenFade.Level + (level - screenFade.Level) * k;
                colour = screenFade.Colour + (colour - screenFade.Colour) * k;
            }
            screenLooks[f] = (level, colour);
        }
        return new LightShow(fps, units, looks, screenLooks, beats, bars);
    }

    private static double Smooth(double k)
    {
        k = Math.Clamp(k, 0, 1);
        return k * k * (3 - 2 * k);
    }

    /// <summary>
    /// A level's factor under a pulse or a strobe at a phase (in periods). <paramref name="frameShare"/> is a frame's share
    /// of the period: a strobe's flash is a fifth of the period, but at least a frame (a shorter one would not be seen).
    /// </summary>
    private static double Pulse(string kind, double phase, double frameShare)
    {
        double frac = phase - Math.Floor(phase);
        if (kind == "strobe")
            return frac < Math.Max(0.2, frameShare * 1.01) ? 1 : 0;
        return 0.2 + 0.8 * (1 - frac) * (1 - frac);   // pulse: on the beat, dying away
    }

    /// <summary>The effect of a unit on its look at a beat: a sweep swings the aim, a pulse or a strobe the level, a chase goes round the units.</summary>
    private static LightLook Apply(LightLook look, FixtureUnit unit, UnitState s, double beat, double beatsPerFrame)
    {
        if (s.Effect is not { } e || e.Period <= 0)
            return look;
        double phase = beat / e.Period + s.Index * e.Delay / e.Period;
        switch (e.Kind)
        {
            case "sweep":
            {
                double swing = SweepDegrees * Math.Sin(2 * Math.PI * phase) * Math.PI / 180;
                var d = look.Aim - unit.Position;
                var turned = new Vec3(d.X * Math.Cos(swing) + d.Z * Math.Sin(swing), d.Y, -d.X * Math.Sin(swing) + d.Z * Math.Cos(swing));
                return look with { Aim = unit.Position + turned };
            }
            case "chase":
            {
                int lit = (int)Math.Floor(beat / e.Period) % Math.Max(1, s.Count);
                return look with { Level = lit == s.Index ? look.Level : 0 };
            }
            default:
                return look with { Level = look.Level * Pulse(e.Kind, phase, beatsPerFrame / e.Period) };
        }
    }

    /// <summary>Someone a fixture without motors is focused on, at a frame: the place and the beam's width, held from then on.</summary>
    private static PointAim Fix(Dance? dance, FixtureUnit unit, PeopleAim people, int frame)
    {
        var (centre, radius) = Target(dance, people, frame);
        return new PointAim(centre, unit.Kind is "wash" or "strobe" or "led" ? null : FitAngle(unit, centre, radius));
    }

    /// <summary>
    /// The beam's width that takes in a radius at a point. A moving head keeps to a beam (at most 18°, its zoom's widest):
    /// on two people it lights their middle, not a wash over both (DESIGN.md 8.4).
    /// </summary>
    private static double FitAngle(FixtureUnit unit, Vec3 to, double radius)
    {
        double distance = Math.Max(0.5, (to - unit.Position).Length);
        double angle = 2 * Math.Atan(radius / distance) * 180 / Math.PI;
        return Math.Clamp(angle, 2, unit.Kind == "moving" ? 18 : 120);
    }

    /// <summary>Where the people of an aim are at a frame, and how wide the beam must be there (its radius, in metres).</summary>
    public static (Vec3 Centre, double Radius) Target(Dance? dance, PeopleAim aim, int frame)
    {
        if (dance is null || aim.People.Count == 0)
            return (new Vec3(0, 1, 0), 1);
        var parts = new List<(Vec3 Centre, double Radius)>();
        int pelvis = dance.JointIndex("pelvis");
        foreach (var (figureIndex, joints) in aim.People)
        {
            var figure = dance.Figures[figureIndex];
            IEnumerable<int> chosen = joints;
            if (aim.Size == "upper" && pelvis >= 0 && joints.Count == dance.Joints.Count)
            {
                double hips = figure.Joint(frame, pelvis).Y;
                chosen = joints.Where(j => figure.Joint(frame, j).Y >= hips - 0.05);
            }
            var points = chosen.Select(j => figure.Joint(frame, j)).ToList();
            if (points.Count == 0)
                continue;
            var min = new Vec3(points.Min(p => p.X), points.Min(p => p.Y), points.Min(p => p.Z));
            var max = new Vec3(points.Max(p => p.X), points.Max(p => p.Y), points.Max(p => p.Z));
            var centre = (min + max) * 0.5;
            double half = Math.Max(Math.Max(max.X - min.X, max.Y - min.Y), max.Z - min.Z) / 2;
            double radius = aim.Size switch
            {
                "face" => Math.Max(0.25, half + 0.12),
                "upper" => Math.Max(0.45, half + 0.15),
                _ => Math.Max(0.6, half + 0.25),
            };
            parts.Add((centre, radius));
        }
        if (parts.Count == 0)
            return (new Vec3(0, 1, 0), 1);
        var middle = parts.Aggregate(Vec3.Zero, (a, p) => a + p.Centre) * (1.0 / parts.Count);
        return (middle, parts.Max(p => (p.Centre - middle).Length + p.Radius));
    }

    /// <summary>Where a fixture rests when nothing aims it: straight down over the stage; from beyond it, at the middle of the stage, 1 m up.</summary>
    public static Vec3 RestAim(StageDeck deck, FixtureUnit unit)
    {
        var p = unit.Position;
        if (Math.Abs(p.X) <= deck.Width / 2 + 0.5 && Math.Abs(p.Z) <= deck.Depth / 2)
            return new Vec3(p.X, 0, p.Z);
        return new Vec3(p.X * 0.6, 1, 0);
    }

    private static LightLook Resolve(Dance? dance, StageDeck deck, FixtureUnit unit, UnitState s, int frame)
    {
        Vec3 aim;
        double? fitted = null;
        switch (s.Aim)
        {
            case PeopleAim people:
            {
                var (centre, radius) = Target(dance, people, frame);
                aim = centre;
                if (unit.Kind is not ("wash" or "strobe" or "led"))
                    fitted = FitAngle(unit, centre, radius);
                break;
            }
            case PointAim point:
                aim = point.Point;
                fitted = point.Angle;
                break;
            case PanTiltAim pt:
            {
                var d = Direction(pt.Pan, pt.Tilt);
                double reach = d.Y < -0.05 ? unit.Position.Y / -d.Y : 10;
                aim = unit.Position + d * Math.Min(reach, 30);
                break;
            }
            default:
                aim = RestAim(deck, unit);
                break;
        }
        double angle = s.Zoom ?? fitted ?? DefaultAngle(unit.Kind);
        return new LightLook(s.Level, s.Colour, aim, angle);
    }
}
