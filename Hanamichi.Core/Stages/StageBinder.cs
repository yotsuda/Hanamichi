using System.Globalization;
using Hanamichi.Core.Cameras;
using Hanamichi.Core.Dances;
using Hanamichi.Core.Semantics;
using Hanamichi.Core.Syntax;

namespace Hanamichi.Core.Stages;

/// <summary>
/// Gives the stage and its lights their meaning (M5, DESIGN.md 8.4): the deck, the floor, the screen, the haze, the trusses,
/// the fixtures spread along them, and the cues in seconds, worked into a <see cref="LightShow"/>. What does not add up is
/// said: HM1046 (the stage), HM1047 (trusses and fixtures), HM1048 (cues).
/// </summary>
public static class StageBinder
{
    private static string N(double value) => Math.Round(value, 2).ToString(CultureInfo.InvariantCulture);

    /// <summary>The deck, before the set is bound (the set's room and stairs depend on it); null when there is no `stage`.</summary>
    public static StageDeck? BindDeck(StageSceneSyntax stage, SceneSyntax scene, Action<string, DiagnosticSeverity, TextSpan, string> say)
    {
        foreach (var extra in stage.Stages.Skip(1))
            say("HM1046", DiagnosticSeverity.Error, extra.Span, "The scene already has a stage: one stage a file.");
        if (stage.Stages.Count == 0)
        {
            TextSpan? first = stage.Floors.Select(f => (TextSpan?)f.Span).Concat(stage.Screens.Select(s => (TextSpan?)s.Span)).Concat(stage.Hazes.Select(h => (TextSpan?)h.Span)).Concat(stage.Starcloths.Select(h => (TextSpan?)h.Span))
                .Concat(stage.Trusses.Select(t => (TextSpan?)t.Span)).Concat(stage.Fixtures.Select(f => (TextSpan?)f.Span)).Concat(stage.Cues.Select(c => (TextSpan?)c.Span))
                .OrderBy(s => s!.Value.Start).FirstOrDefault();
            if (first is { } span)
                say("HM1046", DiagnosticSeverity.Error, span, "There is no stage for this: write one first (stage 8x5 up 0.6). The floor, the screen, the haze, the starcloth, the trusses, the fixtures and the cues are a stage's.");
            return null;
        }
        var s = stage.Stages[0];
        foreach (var room in scene.Rooms)
            say("HM1046", DiagnosticSeverity.Error, room.Span, "The scene is on a stage: a room is not used with it (the stage has its back wall; `open` and windows are a room's).");
        if (s.Width <= 0 || s.Depth <= 0 || s.Up is < 0 || s.Height is <= 0)
        {
            say("HM1046", DiagnosticSeverity.Error, s.Span, "A stage is more than 0 m wide and deep, its floor 0 m or more above the audience's, its back wall more than 0 m high: stage 8x5 up 0.6 height 6.");
            return null;
        }
        return new StageDeck(s.Width, s.Depth, s.Up ?? 0.6, s.Height ?? 6, s.Span);
    }

    /// <summary>The stage and its lights; <paramref name="frames"/> is how many frames the show is worked out for.</summary>
    public static Stage Bind(StageSceneSyntax syntax, StageDeck deck, Dance? dance, string? folder, int frames, Action<string, DiagnosticSeverity, TextSpan, string> say)
    {
        // The floor, the screen and the haze.
        foreach (var extra in syntax.Floors.Skip(1))
            say("HM1046", DiagnosticSeverity.Error, extra.Span, "The stage already has a floor.");
        foreach (var extra in syntax.Screens.Skip(1))
            say("HM1046", DiagnosticSeverity.Error, extra.Span, "The stage already has a screen.");
        foreach (var extra in syntax.Hazes.Skip(1))
            say("HM1046", DiagnosticSeverity.Error, extra.Span, "The stage already has a haze.");
        foreach (var extra in syntax.Starcloths.Skip(1))
            say("HM1046", DiagnosticSeverity.Error, extra.Span, "The stage already has a starcloth.");
        var floor = new StageFloor(true, LightColours.Named["grey"], null);
        if (syntax.Floors.FirstOrDefault() is { } f)
            floor = new StageFloor(f.Finish?.Value != "matte", f.Colour is { } c ? LightColours.Of(c.Text) ?? floor.Colour : floor.Colour, f.Pattern?.Value);
        Vec3? starcloth = syntax.Starcloths.FirstOrDefault() is { } star
            ? star.Colour is { } sc0 ? LightColours.Of(sc0.Text) ?? new Vec3(1, 1, 1) : new Vec3(1, 1, 1)
            : null;
        StageScreen? screen = null;
        if (syntax.Screens.FirstOrDefault() is { } sc)
        {
            string? full = null;
            if (sc.File is { } file)
            {
                full = Path.GetFullPath(Path.Combine(folder ?? Directory.GetCurrentDirectory(), file.Value));
                if (!File.Exists(full))
                    say("HM1002", DiagnosticSeverity.Warning, file.Span, $"There is no file {full}: the screen shows its colour.");
                else if (!(full.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || full.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || full.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)))
                    say("HM1046", DiagnosticSeverity.Warning, file.Span, "The screen shows a picture (.png or .jpg); a video on it is not drawn yet.");
            }
            screen = new StageScreen(sc.File?.Value, full, sc.Colour is { } colour ? LightColours.Of(colour.Text) ?? new Vec3(1, 1, 1) : new Vec3(1, 1, 1), sc.Span);
        }
        double haze = 0;
        if (syntax.Hazes.FirstOrDefault() is { } h)
        {
            if (h.Percent is < 0 or > 100)
                say("HM1046", DiagnosticSeverity.Error, h.Span, "Haze is from 0% to 100%.");
            haze = Math.Clamp(h.Percent, 0, 100) / 100;
        }

        // The trusses and the fixtures.
        var trusses = new List<Truss>();
        foreach (var t in syntax.Trusses)
        {
            if (trusses.Any(x => x.Name == t.Name.Value))
            {
                say("HM1047", DiagnosticSeverity.Error, t.Name.Span, $"There is already a truss named '{t.Name.Value}'.");
                continue;
            }
            double width = t.Width ?? deck.Width + 1;
            if (width <= 0 || t.Up <= 0)
            {
                say("HM1047", DiagnosticSeverity.Error, t.Span, "A truss hangs more than 0 m above the stage's floor, and is more than 0 m long.");
                continue;
            }
            trusses.Add(new Truss(t.Name.Value, new Vec3(t.X, t.Up, t.Z), width, t.Span));
        }
        var groups = new List<FixtureGroup>();
        foreach (var fx in syntax.Fixtures)
        {
            string name = fx.Name.Value;
            if (groups.Any(g => g.Name == name) || trusses.Any(t => t.Name == name) || name is "all" or "screen" or "floor" or "blackout")
            {
                say("HM1047", DiagnosticSeverity.Error, fx.Name.Span, name is "all" or "screen" or "floor" or "blackout"
                    ? $"'{name}' is a word of the cues; give the fixtures another name."
                    : $"The name '{name}' is already used on the stage.");
                continue;
            }
            if (fx.Count < 1 || fx.Count > 64)
            {
                say("HM1047", DiagnosticSeverity.Error, fx.CountSpan ?? fx.Span, "A group has from 1 to 64 fixtures: x4.");
                continue;
            }
            var units = new List<FixtureUnit>();
            if (fx.On is { } on)
            {
                if (trusses.FirstOrDefault(t => t.Name == on.Value) is not { } truss)
                {
                    say("HM1047", DiagnosticSeverity.Error, on.Span, $"There is no truss named '{on.Value}'." + (trusses.Count > 0 ? $" The trusses: {string.Join(", ", trusses.Select(t => t.Name))}." : " Hang one first: truss front at 0 3.5 up 6."));
                    continue;
                }
                // Spread evenly along the truss, from stage right (−x), hanging a little under it.
                for (int i = 0; i < fx.Count; i++)
                {
                    double x = truss.Middle.X - truss.Width / 2 + (i + 0.5) * truss.Width / fx.Count;
                    units.Add(new FixtureUnit(name, i + 1, fx.Kind.Value, new Vec3(x, truss.Middle.Y - 0.25, truss.Middle.Z)));
                }
            }
            else if (fx.At is { } at)
            {
                if (fx.Count > 1)
                {
                    say("HM1047", DiagnosticSeverity.Error, fx.CountSpan ?? fx.Span, "Fixtures at one place are one: hang a group on a truss to spread it (fixture wash x4 wash on front).");
                    continue;
                }
                units.Add(new FixtureUnit(name, 1, fx.Kind.Value, new Vec3(at.X, at.Up, at.Z)));
            }
            groups.Add(new FixtureGroup(name, fx.Kind.Value, units, fx.Span));
        }
        var allUnits = groups.SelectMany(g => g.Units).ToList();

        // The cues.
        var cues = new List<BoundCue>();
        var steps = new List<LightStep>();
        var numbers = new Dictionary<int, CueSyntax>();
        var floorChanges = new List<(double Seconds, string Pattern)>();
        foreach (var cue in syntax.Cues)
        {
            if (numbers.ContainsKey(cue.Number.Value))
                say("HM1048", DiagnosticSeverity.Warning, cue.Number.Span, $"There is already a cue {cue.Number.Value}.");
            else
                numbers[cue.Number.Value] = cue;
            var starts = Starts(cue, dance, say);
            var changes = new List<LightChange>();
            foreach (var change in cue.Changes)
                if (change.Group.Value == "floor")
                {
                    // The floor's pattern changes; its colour and level are the screen's.
                    if (change.Pattern is not { } pattern || change.Level is not null || change.Colour is not null || change.Aim is not null || change.Effect is not null || change.Fade is not null)
                        say("HM1048", DiagnosticSeverity.Error, change.Span, $"A change of the floor names its pattern ({string.Join(", ", Syntax.Parser.FloorPatterns)}): floor hearts. Its colour, level and pulse are the screen's.");
                    else
                        foreach (double start in starts)
                            floorChanges.Add((start, pattern.Value));
                }
                else if (BindChange(change, cue, groups, allUnits, screen, dance, starts.FirstOrDefault(), say) is { } bound)
                    changes.Add(bound);
            if (starts.Count == 0)
                continue;
            cues.Add(new BoundCue(cue.Number.Value, starts, cue));
            foreach (double start in starts)
                steps.Add(new LightStep(start, changes));
        }
        var show = LightShow.Build(dance, deck, allUnits, steps, screen, frames);
        return new Stage(deck, floor, screen, haze, starcloth, trusses, groups, cues, show) { FloorChanges = floorChanges.OrderBy(x => x.Seconds).ToList() };
    }

    /// <summary>The seconds a cue begins at: one, or one for every time its section comes.</summary>
    private static List<double> Starts(CueSyntax cue, Dance? dance, Action<string, DiagnosticSeverity, TextSpan, string> say)
    {
        bool song = dance is not null && !dance.InSeconds;
        switch (cue.Time)
        {
            case SecondsLength at:
                return at.Length >= 0 ? [at.Length] : [];
            case SecondsRange range:
                return [range.From];
            case BarsTime or BeatsTime or SectionTime when !song:
                say("HM1028", DiagnosticSeverity.Error, cue.Time.Span, "`bars`, `beats` and the sections count the song of a `dance`; this scene has none: write seconds (cue 2 12.5s …).");
                return [];
            case BarsTime bars:
                return [dance!.SecondsAt(dance.BeatAtBar(bars.First))];
            case BeatsTime beats:
                return [dance!.SecondsAt(beats.First - 1)];
            case SectionTime section:
            {
                var found = dance!.SectionsNamed(section.Name.Value, section.Which);
                if (found.Count == 0)
                {
                    say("HM1045", DiagnosticSeverity.Error, section.Span, dance.SectionsNamed(section.Name.Value, null).Count is int k and > 0
                        ? $"{section.Name.Value} comes {k} time{(k == 1 ? "" : "s")} in the song: there is no {section.Name.Value}.{section.Which}."
                        : $"'{section.Name.Value}' is not a section of the song ({Binder.SectionList(dance)}).");
                    return [];
                }
                return found.Select(s => dance.SecondsAt(s.From)).ToList();
            }
            default:
                return [];
        }
    }

    private static LightChange? BindChange(LightChangeSyntax change, CueSyntax cue, List<FixtureGroup> groups, List<FixtureUnit> all, StageScreen? screen,
        Dance? dance, double cueStart, Action<string, DiagnosticSeverity, TextSpan, string> say)
    {
        string group = change.Group.Value;
        bool isScreen = group == "screen", blackout = group == "blackout";
        var units = new List<int>();
        if (blackout || group == "all")
        {
            units.AddRange(Enumerable.Range(0, all.Count));
        }
        else if (isScreen)
        {
            if (screen is null)
            {
                say("HM1048", DiagnosticSeverity.Error, change.Group.Span, "The stage has no screen: write one (screen back blue).");
                return null;
            }
        }
        else if (groups.FirstOrDefault(g => g.Name == group) is { } g)
        {
            if (change.Unit is { } n)
            {
                if (n > g.Units.Count)
                {
                    say("HM1048", DiagnosticSeverity.Error, change.Span, $"'{group}' has {g.Units.Count} fixture{(g.Units.Count == 1 ? "" : "s")}: there is no {group}.{n}.");
                    return null;
                }
                units.Add(all.IndexOf(g.Units[n - 1]));
            }
            else
            {
                units.AddRange(g.Units.Select(u => all.IndexOf(u)));
            }
        }
        else
        {
            say("HM1048", DiagnosticSeverity.Error, change.Group.Span, $"There are no fixtures named '{group}'." + (groups.Count > 0 ? $" The groups: {string.Join(", ", groups.Select(x => x.Name))}" : " Hang some first: fixture wash x4 wash on front") + (screen is not null ? "; and the screen." : "."));
            return null;
        }

        if (blackout)
        {
            if (change.Level is not null || change.Colour is not null || change.Aim is not null || change.Effect is not null || change.Pan is not null || change.Tilt is not null || change.Zoom is not null)
                say("HM1022", DiagnosticSeverity.Warning, change.Span, "A blackout puts every light and the screen out: only `fade` is used with it.");
            return new LightChange(units, screen is not null, 0, null, null, null, null, true, Fade(change, say));
        }

        double? level = null;
        if (change.Level is { } percent)
        {
            if (percent is < 0 or > 100)
                say("HM1048", DiagnosticSeverity.Error, change.Span, "A level is from 0% to 100%.");
            level = Math.Clamp(percent, 0, 100) / 100;
        }
        Vec3? colour = change.Colour is { } c ? LightColours.Of(c.Text) : null;

        if (isScreen && (change.Aim is not null || change.Pan is not null || change.Tilt is not null || change.Zoom is not null || change.Effect is { Kind.Value: "sweep" or "chase" }))
        {
            say("HM1048", DiagnosticSeverity.Error, change.Span, "The screen takes a level, a colour, `pulse` or `strobe`, `still` and `fade`: it does not point anywhere.");
            return null;
        }

        LightAim? aim = null;
        if (change.Aim is { } a)
        {
            if (change.Pan is not null || change.Tilt is not null)
                say("HM1048", DiagnosticSeverity.Error, change.Span, "A light points one way: `on` someone (or `at X Z`), or `pan` and `tilt`.");
            if (a.X is { } x && a.Z is { } z)
            {
                aim = new PointAim(new Vec3(x, 0, z));
            }
            else
            {
                var people = new List<(int, IReadOnlyList<int>)>();
                bool parts = false;
                foreach (var target in a.People)
                {
                    int index = dance is null ? -1 : dance.Figures.ToList().FindIndex(fg => fg.Name == target.Name.Value);
                    if (index < 0)
                    {
                        say("HM1007", DiagnosticSeverity.Error, target.Name.Span, dance is null
                            ? $"There is no one named '{target.Name.Value}'."
                            : $"There is no one named '{target.Name.Value}'. The people: {string.Join(", ", dance.Figures.Select(fg => fg.Name))}.");
                        continue;
                    }
                    IReadOnlyList<int> joints = Enumerable.Range(0, dance!.Joints.Count).ToList();
                    if (target.Part is { } part)
                    {
                        if (!Binder.Parts.TryGetValue(part.Value, out var names))
                        {
                            say("HM1008", DiagnosticSeverity.Error, part.Span, $"'{part.Value}' is not a part a light can be on: {string.Join(", ", Binder.Parts.Keys)}.");
                            continue;
                        }
                        joints = names.Select(dance.JointIndex).Where(j => j >= 0).ToList();
                        parts = true;
                    }
                    people.Add((index, joints));
                }
                if (people.Count == 0)
                    return null;
                aim = new PeopleAim(people, a.Size?.Value ?? (parts ? "face" : "auto"));
            }
        }
        else if (change.Pan is not null || change.Tilt is not null)
        {
            if (change.Tilt is > 135 or < -135)
                say("HM4003", DiagnosticSeverity.Warning, change.Span, "A hanging fixture tilts at most 135° from straight down.");
            aim = new PanTiltAim(change.Pan ?? 0, change.Tilt ?? 0);
        }

        if (change.Zoom is { } zoom && zoom is < 2 or > 120)
            say("HM1048", DiagnosticSeverity.Error, change.Span, "A beam is from 2° to 120° wide: zoom 15.");

        LightEffect? effect = null;
        if (change.Effect is { } e)
        {
            double period = Beats(e.Period, dance, cueStart);
            double delay = change.Delay is { } d ? Beats(d, dance, cueStart) : 0;
            var kinds = units.Select(u => all[u]).ToList();
            if (e.Kind.Value == "sweep" && kinds.Any(u => !u.Moves))
                say("HM1048", DiagnosticSeverity.Error, e.Span, $"A {kinds.First(u => !u.Moves).Kind} has no motors: only a moving head sweeps (and a followspot).");
            else if (e.Kind.Value == "chase" && units.Count < 2)
                say("HM1048", DiagnosticSeverity.Warning, e.Span, "A chase goes round several fixtures: this change names one.");
            if (period <= 0)
                say("HM1048", DiagnosticSeverity.Error, e.Period.Span, "An effect's length is more than 0.");
            else
                effect = new LightEffect(e.Kind.Value, period, delay);
        }
        else if (change.Delay is { } d)
        {
            say("HM1022", DiagnosticSeverity.Warning, d.Span, "`delay` staggers an effect from one fixture to the next: there is no effect here.");
        }
        return new LightChange(units, isScreen, level, colour, aim, change.Zoom, effect, change.Still, Fade(change, say));
    }

    private static double Fade(LightChangeSyntax change, Action<string, DiagnosticSeverity, TextSpan, string> say)
    {
        if (change.Fade is < 0)
            say("HM1048", DiagnosticSeverity.Error, change.Span, "A fade lasts 0 s or more.");
        return Math.Max(0, change.Fade ?? 0);
    }

    /// <summary>A length of the song in beats: a bar is as many beats as the meter has where the cue begins.</summary>
    private static double Beats(NoteLength length, Dance? dance, double seconds)
    {
        if (length.Beats is { } beats)
            return beats;
        int perBar = 4;
        if (dance is not null)
        {
            double beat = dance.BeatAt(seconds);
            perBar = dance.Meters.Last(m => m.Beat <= beat + 1e-9 || m == dance.Meters[0]).BeatsPerBar;
        }
        return (length.Bars ?? 1) * perBar;
    }
}
