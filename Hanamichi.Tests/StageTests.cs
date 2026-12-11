using Hanamichi.Core;
using Hanamichi.Core.Cameras;
using Hanamichi.Core.Dances;
using Hanamichi.Core.Stages;
using Hanamichi.Core.Syntax;

namespace Hanamichi.Tests;

/// <summary>M5 (DESIGN.md 8): the stage, the fixtures, the cues worked into light at every frame, and what is checked.</summary>
public class StageTests
{
    /// <summary>
    /// A song of 16 bars at 120 bpm (a bar is 2 s, the whole 32 s) at 10 frames a second: Intro, Chorus, Verse, Chorus, four
    /// bars each. a walks from x −1 to x 1 over the song; b stands at x 1.5. Both face the audience.
    /// </summary>
    internal static Dance Song(double bWalksTo = 1.5) =>
        new("song", 10, 64, [new TempoChange(0, 120)], [new MeterChange(0, 4)], SceneTests.Joints,
        [
            new DanceFigure("a", Enumerable.Range(0, 321).Select(f => SceneTests.Pose(-1 + 2 * f / 320.0, 0, 0)).ToList()),
            new DanceFigure("b", Enumerable.Range(0, 321).Select(f => SceneTests.Pose(1.5 + (bWalksTo - 1.5) * f / 320.0, 0, 0)).ToList()),
        ], "song.lys", SceneTests.Bones)
        {
            Sections = [new("Intro", 0, 16), new("Chorus", 16, 32), new("Verse", 32, 48), new("Chorus", 48, 64)],
        };

    private static HanamichiCompilation Compile(string text, Dance? dance = null) =>
        HanamichiCompilation.Compile(text, (_, _) => new DanceLoad(dance ?? Song(), null), Path.GetTempPath());

    private const string Rig = """
        dance "song.shosa"
        stage 8x5 up 0.6
        truss front at 0 3.5 up 6
        truss back at 0 -2.2 up 5.5
        fixture wash x4 wash on front
        fixture beam x2 moving on back
        fixture pin followspot at 0 12 up 4

        """;

    private static string[] Codes(HanamichiCompilation c, string prefix = "HM") =>
        c.Diagnostics.Where(d => d.Code.StartsWith(prefix) && !d.Code.StartsWith("HM2") && !d.Code.StartsWith("HM3") && d.Code != "HM1016").Select(d => d.Code).ToArray();

    [Fact]
    public void AStageAndItsLightsAreRead()
    {
        var c = Compile(Rig + """
            floor gloss black
            haze 30%
            cue 1 Intro wash 60% warm fade 2s; beam 80% magenta tilt 30 sweep 1bar delay 1/8; pin on a upper
            cue 2 Chorus blackout fade 0.5s
            cue 3 bars 9 wash.2 #ff8000 50%; screen off
            shot 1 wide bars 1-4 look a b
            """);
        Assert.Equal(["HM1048"], Codes(c));   // `screen off` without a screen
        var stage = c.Bound.Stage!;
        Assert.Equal((8, 5, 0.6), (stage.Deck.Width, stage.Deck.Depth, stage.Deck.Up));
        Assert.Equal(0.3, stage.Haze, 6);
        // Four washes spread along the 9 m front truss from stage right, hanging 0.25 m under it.
        var washes = stage.Groups.Single(g => g.Name == "wash").Units;
        Assert.Equal([-3.375, -1.125, 1.125, 3.375], washes.Select(u => u.Position.X));
        Assert.All(washes, u => Assert.Equal((5.75, 3.5), (u.Position.Y, u.Position.Z)));
        Assert.Equal("wash.2", washes[1].Label);
        // A section that comes twice begins its cue twice.
        Assert.Equal([0.0], stage.Cues[0].Starts);
        Assert.Equal([8.0, 24.0], stage.Cues[1].Starts);
        Assert.Equal([16.0], stage.Cues[2].Starts);
        // The room for the cameras: the back wall only.
        Assert.Equal(3, c.Bound.Scene.Room!.Open.Count);
    }

    [Fact]
    public void ACueHoldsUntilALaterOneChangesTheSameLight()
    {
        var c = Compile(Rig + """
            cue 1 bars 1 wash 60% blue; beam 50%
            cue 2 bars 3 wash red
            cue 3 bars 5 wash 20% fade 2s
            shot 1 wide bars 1-16 look a
            """);
        var show = c.Bound.Stage!.Show;
        int wash = 0, beam = 4;
        Assert.Equal(0.6, show.Look(wash, 10).Level, 6);
        Assert.Equal(LightColours.Named["blue"], show.Look(wash, 10).Colour);
        // Cue 2 changes the colour only: the level holds, and the beams are not touched.
        Assert.Equal(0.6, show.Look(wash, 50).Level, 6);
        Assert.Equal(LightColours.Named["red"], show.Look(wash, 50).Colour);
        Assert.Equal(0.5, show.Look(beam, 50).Level, 6);
        // Cue 3 fades over 2 s from 8 s: half way at 9 s, there at 10 s, and holds.
        Assert.InRange(show.Look(wash, 90).Level, 0.35, 0.45);
        Assert.Equal(0.2, show.Look(wash, 100).Level, 6);
        Assert.Equal(0.2, show.Look(wash, 300).Level, 6);
        // Before the first cue all is dark; a stage with no cue at all is lit plainly.
        Assert.Equal(0, show.Look(beam, 0).Level - 0.5, 6);   // cue 1 is at 0 s
        var plain = Compile(Rig + "shot 1 wide bars 1-16 look a\n").Bound.Stage!.Show;
        Assert.Equal(0.7, plain.Look(wash, 100).Level, 6);
    }

    [Fact]
    public void NamingAGroupLightsItWhenItWasOff()
    {
        var c = Compile(Rig + """
            cue 1 bars 1 beam magenta
            cue 2 bars 2 beam off
            cue 3 bars 3 beam blue
            shot 1 wide bars 1-16 look a
            """);
        var show = c.Bound.Stage!.Show;
        Assert.Equal(1, show.Look(4, 5).Level, 6);
        Assert.Equal(0, show.Look(4, 25).Level, 6);
        Assert.Equal(1, show.Look(4, 45).Level, 6);
    }

    [Fact]
    public void AMovingFixtureFollowsAndAFixedOneIsFocusedOnce()
    {
        var c = Compile(Rig + """
            cue 1 bars 1 beam on a; wash on a; pin on a
            shot 1 wide bars 1-16 look a
            """);
        var show = c.Bound.Stage!.Show;
        // a walks from x −1 to 1: the moving heads and the followspot go with her, the washes stay where she was.
        Assert.InRange(show.Look(4, 0).Aim.X, -1.1, -0.9);
        Assert.InRange(show.Look(4, 320).Aim.X, 0.9, 1.1);
        Assert.InRange(show.Look(6, 320).Aim.X, 0.9, 1.1);
        Assert.Equal(show.Look(0, 0).Aim, show.Look(0, 320).Aim);
        // A followspot takes the upper body when not told: a narrow beam; a moving head, the whole, and at most 18°.
        Assert.InRange(show.Look(6, 100).Angle, 2, 8);
        Assert.InRange(show.Look(4, 100).Angle, 8, 18);
    }

    [Fact]
    public void PanAndTiltPointAHangingFixture()
    {
        var c = Compile(Rig + """
            cue 1 bars 1 beam tilt 0; beam.2 pan 90 tilt 45
            shot 1 wide bars 1-16 look a
            """);
        var show = c.Bound.Stage!.Show;
        var one = show.Units[4];
        var down = show.Look(4, 10).Aim - one.Position;
        Assert.InRange(down.Normalized().Y, -1.0001, -0.9999);
        var (pan, tilt) = LightShow.PanTilt(show.Units[5].Position, show.Look(5, 10).Aim);
        Assert.Equal((90, 45), (Math.Round(pan), Math.Round(tilt)));
    }

    [Fact]
    public void EffectsGoOnTheBeat()
    {
        var c = Compile(Rig + """
            cue 1 bars 1 beam 100% chase 1/4; wash 100% pulse beat; pin on a sweep bar
            shot 1 wide bars 1-16 look a
            """);
        var show = c.Bound.Stage!.Show;
        // A chase of two on quarter notes (a beat is 0.5 s, 5 frames): one lit, then the other.
        Assert.Equal((1.0, 0.0), (show.Look(4, 1).Level, show.Look(5, 1).Level));
        Assert.Equal((0.0, 1.0), (show.Look(4, 6).Level, show.Look(5, 6).Level));
        // A pulse is full on the beat and dies away before the next.
        Assert.Equal(1, show.Look(0, 10).Level, 6);
        Assert.True(show.Look(0, 14).Level < 0.4);
        Assert.Empty(Codes(c, "HM4002"));   // two a second: under three
    }

    [Fact]
    public void FlashingFasterThanThreeASecondIsSaid()
    {
        var c = Compile(Rig + """
            cue 1 bars 1 wash 100% strobe 1/8
            cue 2 bars 9 wash still
            shot 1 wide bars 1-16 look a
            """);
        var d = c.Diagnostics.Where(x => x.Code == "HM4002").ToList();
        Assert.Single(d);                                   // once for the cue, not for every fixture
        Assert.Contains("cue 1", c.Tree.Text.Substring(d[0].Span.Start, d[0].Span.Length));
        Assert.Contains("WCAG", d[0].Message);
    }

    [Fact]
    public void ADarkSubjectAndAStepOffTheStageAreSaid()
    {
        var c = Compile(Rig + """
            cue 1 bars 1 pin on b
            shot 1 medium bars 1-8 look a
            shot 2 medium bars 9-16 look b
            """, Song(bWalksTo: 4.6));
        var dark = c.Diagnostics.Where(x => x.Code == "HM4001").ToList();
        Assert.Single(dark);
        Assert.StartsWith("a is in the dark", dark[0].Message);
        var off = c.Diagnostics.Single(x => x.Code == "HM4004");
        Assert.StartsWith("b steps off the stage", off.Message);
        Assert.Contains("stage-left edge", off.Message);
    }

    [Fact]
    public void WhatDoesNotAddUpIsSaid()
    {
        var noStage = HanamichiCompilation.Compile("dance \"d\"\nhaze 30%\ncue 1 bars 1 wash 50%\nshot 1 wide bars 1-4 look a\n", (_, _) => new DanceLoad(Song(), null));
        Assert.Contains("HM1046", noStage.Diagnostics.Select(d => d.Code));
        var c = Compile(Rig + """
            room 5x4
            fixture spots x2 spot at 0 3 up 5
            fixture more x2 wash on nowhere
            cue 1 bars 1 lamps 50%; wash sweep 1bar; beam.3 50%; pin on nobody
            cue 1 Bridge wash 50%
            shot 1 wide Chorus look a
            shot 2 wide Chorus.2 look a
            """);
        var codes = Codes(c);
        Assert.Contains("HM1046", codes);   // a room on a stage
        Assert.Equal(2, codes.Count(x => x == "HM1047"));   // two at one place; no such truss
        Assert.Equal(4, codes.Count(x => x == "HM1048"));   // no such group; a wash does not sweep; no beam.3; cue 1 twice
        Assert.Contains("HM1007", codes);   // no one named nobody
        Assert.Equal(2, codes.Count(x => x == "HM1045"));   // no section Bridge; Chorus comes twice
        Assert.Single(c.Bound.Shots);       // Chorus.2 is the second chorus
        Assert.Equal((24, 32), (c.Bound.Shots[0].Start, c.Bound.Shots[0].End));
    }

    [Fact]
    public void ACueTakesAMomentNotARange()
    {
        var c = Compile(Rig + "cue 1 bars 1-8 wash 50%\nshot 1 wide bars 1-16 look a\n");
        Assert.Equal(["HM0002"], Codes(c));
    }

    [Fact]
    public void AShotIsTimedByASection()
    {
        var c = Compile(Rig + "shot 1 wide Intro look a\nshot 2 close Chorus.1 look a\nshot 3 medium Verse look a\nshot 4 wide Chorus.2 look a b\n");
        Assert.Empty(Codes(c));
        Assert.Equal([(0.0, 8.0), (8.0, 16.0), (16.0, 24.0), (24.0, 32.0)], c.Bound.Shots.Select(s => (s.Start, s.End)));
    }

    [Fact]
    public void ALowCameraInFrontOfTheStageSeesOverItsEdge()
    {
        // A wide shot frames the feet: from below the stage's floor its front edge would hide them (DESIGN.md 8.6), so the
        // camera comes up to the stage's floor and looks up less, and HM2001 says it was the edge.
        var wide = Compile(Rig + "shot 1 wide low bars 1-2 look a b\n");
        var camera = wide.Cameras.Single();
        Assert.True(camera.Position.Z > 2.5);   // in front of the stage
        Assert.InRange(camera.Position.Y, -1e-3, 0.05);
        Assert.Contains(wide.Diagnostics, d => d.Code == "HM2001" && d.Message.Contains("stage's edge"));

        // A medium shot frames from the waist up: the edge does not stand in its way, and it looks up as much as it was told.
        var medium = Compile(Rig + "shot 1 medium low bars 1-2 look a b\n");
        Assert.DoesNotContain(medium.Diagnostics, d => d.Code == "HM2001");
        Assert.Equal(20, medium.Cameras.Single().Pitch, 6);
    }

    [Fact]
    public void ACueChangesTheFloorsPattern()
    {
        // Every time its section comes (both choruses); the floor keeps the screen's colour and level, so a level is an error.
        var c = Compile(Rig + "floor gloss black pattern stars\nscreen back blue\ncue 1 Chorus floor hearts; screen magenta\ncue 2 Verse floor rings\nshot 1 wide bars 1-2 look a\n");
        Assert.Empty(c.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Code + " " + d.Message));
        Assert.Equal([(8.0, "hearts"), (16.0, "rings"), (24.0, "hearts")], c.Bound.Stage!.FloorChanges);
        using var document = System.Text.Json.JsonDocument.Parse(Hanamichi.Core.Output.PreviewJson.Write(c));
        var changes = document.RootElement.GetProperty("stage").GetProperty("floor").GetProperty("changes");
        Assert.Equal(3, changes.GetArrayLength());
        Assert.Equal("rings", changes[1][1].GetString());

        Assert.Contains("HM1048", Compile(Rig + "cue 1 bars 1 floor hearts 50%\nshot 1 wide bars 1-2 look a\n").Diagnostics.Select(d => d.Code));
        Assert.Contains("HM1048", Compile(Rig + "cue 1 bars 1 floor\nshot 1 wide bars 1-2 look a\n").Diagnostics.Select(d => d.Code));
        Assert.Contains("HM1047", Compile(Rig + "fixture floor x2 led on front\nshot 1 wide bars 1-2 look a\n").Diagnostics.Select(d => d.Code));
    }

    [Fact]
    public void TheFloorsPatternAndTheStarclothAreRead()
    {
        var c = Compile(Rig + "floor gloss black pattern rings\nstarcloth warm\nscreen back blue\nshot 1 wide bars 1-2 look a\n");
        Assert.Empty(Codes(c));
        var stage = c.Bound.Stage!;
        Assert.Equal("rings", stage.Floor.Pattern);
        Assert.Equal(LightColours.Named["warm"], stage.Starcloth);
        Assert.Contains("pattern rings", string.Join("\n", Hanamichi.Core.Output.CheckReport.Summary(c, "x.hana")));

        using var document = System.Text.Json.JsonDocument.Parse(Hanamichi.Core.Output.PreviewJson.Write(c));
        var json = document.RootElement.GetProperty("stage");
        Assert.Equal("rings", json.GetProperty("floor").GetProperty("pattern").GetString());
        Assert.True(json.TryGetProperty("starcloth", out _));
        // The song's beat at every frame: 120 bpm at 10 frames a second is 0.2 of a beat a frame.
        var beats = json.GetProperty("beats");
        Assert.Equal(0.2, beats[1].GetDouble() - beats[0].GetDouble(), 3);

        // The bar at every frame: 4 beats a bar, so a fifth of a beat a frame is a twentieth of a bar.
        var bars = json.GetProperty("bars");
        Assert.Equal(0.05, bars[1].GetDouble() - bars[0].GetDouble(), 3);
        Assert.Equal(2.0, bars[40].GetDouble(), 3);   // 4 s in: the third bar begins

        Assert.Contains("HM0002", Compile(Rig + "floor gloss black pattern clouds\nshot 1 wide bars 1-2 look a\n").Diagnostics.Select(d => d.Code));
        Assert.Contains("HM1046", Compile(Rig + "starcloth\nstarcloth\nshot 1 wide bars 1-2 look a\n").Diagnostics.Select(d => d.Code));
    }

    [Fact]
    public void StairsGoDownFromTheStage()
    {
        var c = Compile(Rig + "stairs at 0 2.5\nriser at 0 -2 size 4x0.8 height 0.3\nshot 1 wide bars 1-2 look a\n");
        var stairs = c.Bound.Scene.Shapes.Single(s => s.Kind == "stairs");
        Assert.Equal(2, stairs.Boxes.Count);                          // 0.6 m in steps of 0.2: two steps, the third is the floor
        Assert.All(stairs.Boxes, b => Assert.True(b.Centre.Z > 2.5));
        Assert.Equal(-0.2, stairs.Boxes[0].Centre.Y + stairs.Boxes[0].HalfY, 6);   // the first step's top
        var noStage = SceneTests.Compile("dance \"d\"\nstairs at 0 2\nshot 1 wide 1s look a\n");
        Assert.Contains("HM1046", noStage.Diagnostics.Select(d => d.Code));
    }

    [Fact]
    public void ThePreviewHasTheStageAndEveryFixturesFrames()
    {
        var c = Compile(Rig + "screen back blue\ncue 1 bars 1 wash 50% red; screen 50%\nshot 1 wide bars 1-16 look a\n");
        using var json = System.Text.Json.JsonDocument.Parse(Hanamichi.Core.Output.PreviewJson.Write(c));
        var stage = json.RootElement.GetProperty("stage");
        Assert.Equal(8, stage.GetProperty("width").GetDouble());
        var fixtures = stage.GetProperty("fixtures");
        Assert.Equal(7, fixtures.GetArrayLength());
        var wash = fixtures[0];
        Assert.Equal("wash.1", wash.GetProperty("label").GetString());
        Assert.Equal(321 * 8, wash.GetProperty("frames").GetArrayLength());
        Assert.Equal(0.5, wash.GetProperty("frames")[8 * 10].GetDouble());
        Assert.Equal(321 * 4, stage.GetProperty("screen").GetProperty("frames").GetArrayLength());
        Assert.False(json.RootElement.GetProperty("set").TryGetProperty("room", out _));   // the stage draws its own
    }
}
