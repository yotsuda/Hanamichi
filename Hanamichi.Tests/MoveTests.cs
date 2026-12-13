using System.Text.Json;
using Hanamichi.Core;
using Hanamichi.Core.Cameras;
using Hanamichi.Core.Dances;
using Hanamichi.Core.Syntax;

namespace Hanamichi.Tests;

/// <summary>M1 (DESIGN.md 4): moving cameras, a camera placed by hand, a shot over a shoulder, and HM2003.</summary>
public class MoveTests
{
    private static readonly string[] Joints =
    [
        "pelvis", "waist", "chest", "head", "nose",
        "leftShoulder", "leftElbow", "leftHand", "rightShoulder", "rightElbow", "rightHand",
        "leftHip", "leftKnee", "leftAnkle", "leftToe", "rightHip", "rightKnee", "rightAnkle", "rightToe",
    ];

    // A 1.7 m figure standing, facing +z, as Shosa's rig has it (x is its left).
    private static readonly double[][] Standing =
    [
        [0, 0.96, 0], [0, 1.21, 0], [0, 1.46, 0], [0, 1.70, 0], [0, 1.70, 0.12],
        [0.19, 1.43, 0], [0.21, 1.15, 0], [0.22, 0.86, 0], [-0.19, 1.43, 0], [-0.21, 1.15, 0], [-0.22, 0.86, 0],
        [0.10, 0.96, 0], [0.10, 0.53, 0], [0.10, 0.08, 0], [0.10, 0, 0.17], [-0.10, 0.96, 0], [-0.10, 0.53, 0], [-0.10, 0.08, 0], [-0.10, 0, 0.17],
    ];

    /// <summary>The standing figure at (x, z), turned <paramref name="degrees"/> from +z toward +x.</summary>
    private static float[] Pose(double x, double z, double degrees = 0)
    {
        double a = degrees * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
        var frame = new float[Joints.Length * 3];
        for (int j = 0; j < Joints.Length; j++)
        {
            var (px, py, pz) = (Standing[j][0], Standing[j][1], Standing[j][2]);
            frame[j * 3] = (float)(x + px * c + pz * s);
            frame[j * 3 + 1] = (float)py;
            frame[j * 3 + 2] = (float)(z - px * s + pz * c);
        }
        return frame;
    }

    /// <summary>16 beats at 120 bpm (8 s) at 10 frames a second.</summary>
    private static Dance Dance(params (string Name, Func<int, float[]> At)[] figures) =>
        new("", 10, 16, [new TempoChange(0, 120)], [new MeterChange(0, 4)], Joints,
            figures.Select(f => new DanceFigure(f.Name, Enumerable.Range(0, 81).Select(f.At).ToList())).ToList(), null, []);

    private static readonly Dance Still = Dance(("alice", _ => Pose(0, 0)), ("bob", _ => Pose(0, 3, 180)));

    /// <summary>alice walks from x = -3 to x = 3 over the 8 s.</summary>
    private static readonly Dance Walking = Dance(("alice", f => Pose(-3 + 6 * f / 80.0, 0)));

    private static HanamichiCompilation Compile(string shots, Dance dance) =>
        HanamichiCompilation.Compile("dance \"d.shosa\"\n" + shots, (_, _) => new DanceLoad(dance, null));

    private static Vec3 Joint(Dance dance, string figure, int frame, string joint) =>
        dance.Figures.First(f => f.Name == figure).Joint(frame, Array.IndexOf(Joints, joint));

    private static void NoErrors(HanamichiCompilation c) =>
        Assert.False(c.HasErrors, string.Join("\n", c.Diagnostics.Select(d => $"{d.Code} {d.Message}")));

    [Fact]
    public void EveryMovementIsWritten()
    {
        foreach (string clause in new[]
        {
            "dolly in", "dolly out", "dolly in to close", "dolly out 0.5m", "truck left", "truck right 1m", "crane up", "crane down to low",
            "crane up 1m", "pan", "pan left 30", "tilt", "tilt up 15", "orbit left", "orbit right 45", "follow",
            "track left", "track right 3m", "zoom in", "zoom out to wide", "pan to bob",
        })
        {
            var tree = SyntaxTree.Parse($"shot 1 medium 2s look alice {clause}");
            Assert.Empty(tree.Diagnostics);
            Assert.NotNull(tree.Shots[0].Move);
        }
        var shot = SyntaxTree.Parse("shot 1 medium 2s at -3 1.5 4m lens 85mm over bob.left look alice").Shots[0];
        Assert.Equal((-3, 1.5, 4), (shot.At!.X, shot.At.Y, shot.At.Z));
        Assert.Equal(85, shot.Lens!.Value.Value);
        Assert.Equal("left", shot.Over!.Shoulder!.Value.Value);
        Assert.Single(shot.Look);   // `look` stops at the clause words
    }

    [Theory]
    [InlineData("shot 1 medium 2s look alice dolly")]
    [InlineData("shot 1 medium 2s look alice dolly in 0.5")]
    [InlineData("shot 1 medium 2s look alice pan 30")]
    [InlineData("shot 1 medium 2s look alice pan left")]
    [InlineData("shot 1 medium 2s look alice orbit 90")]
    [InlineData("shot 1 medium 2s look alice orbit left 1m")]
    [InlineData("shot 1 medium 2s look alice follow pan")]
    [InlineData("shot 1 medium 2s look alice at 1 2")]
    public void AMovementWrittenWrongIsAnError(string line) =>
        Assert.Contains(SyntaxTree.Parse(line).Diagnostics, d => d.Severity == DiagnosticSeverity.Error);

    [Theory]
    [InlineData("shot 1 close 2s look alice dolly in", "HM1017")]
    [InlineData("shot 1 wide 2s look alice dolly out", "HM1017")]
    [InlineData("shot 1 medium 2s look alice dolly in to wide", "HM1018")]
    [InlineData("shot 1 high 2s medium look alice crane up", "HM1017")]
    [InlineData("shot 1 medium 2s look alice crane up to low", "HM1018")]
    [InlineData("shot 1 medium 2s at 1 1 5 look alice dolly in", "HM1021")]
    [InlineData("shot 1 medium 2s over bob look alice pan", "HM1021")]
    [InlineData("shot 1 medium 2s over nobody look alice", "HM1007")]
    [InlineData("shot 1 medium 2s over bob.knee look alice", "HM1019")]
    [InlineData("shot 1 medium 2s over bob look bob", "HM1020")]
    [InlineData("shot 1 medium 2s lens 2 look alice", "HM1023")]
    [InlineData("shot 1 medium 2s look alice orbit left 400", "HM1012")]
    public void ClausesThatDoNotGoTogetherAreErrors(string line, string code)
    {
        var c = Compile(line, Still);
        Assert.Contains(c.Diagnostics, d => d.Code == code && d.Severity == DiagnosticSeverity.Error);
        Assert.Empty(c.Cameras);
    }

    [Fact]
    public void AHandPlacedCameraNeedsNoSize()
    {
        var c = Compile("shot 1 2s at 2 1.5 5 look alice", Still);
        NoErrors(c);
        var camera = Assert.Single(c.Cameras);
        Assert.Equal(new Vec3(2, 1.5, 5), camera.Position);
        Assert.Equal(50, camera.FocalLength);
        Assert.False(camera.Moves);
        // It looks at alice: her chest is near the middle of the picture.
        var (x, y, _) = camera.Project(Joint(Still, "alice", 0, "chest"));
        Assert.InRange(Math.Abs(x), 0, 0.2);
        Assert.InRange(Math.Abs(y), 0, 0.4);

        var withLens = Compile("shot 1 2s at 2 1.5 5 lens 85 look alice from left", Still);
        Assert.Contains(withLens.Diagnostics, d => d.Code == "HM1022");
        Assert.Equal(85, withLens.Cameras[0].FocalLength);
    }

    [Fact]
    public void ADollyInRollsAlongItsHeadingToTheNextSize()
    {
        var c = Compile("shot 1 wide bars 1-4 look alice dolly in", Still);
        NoErrors(c);
        var camera = c.Cameras[0];
        Assert.True(camera.Moves);
        Assert.Equal(camera.LastFrame - camera.FirstFrame + 1, camera.Poses.Count);

        // It begins as the fixed wide camera, keeps its height, heading and lens, and ends nearer.
        var fixedWide = Compile("shot 1 wide bars 1-4 look alice", Still).Cameras[0];
        Assert.True((camera.Start.Position - fixedWide.Position).Length < 1e-9);
        Assert.Equal(camera.Start.Position.Y, camera.End.Position.Y, 6);
        Assert.True((camera.Start.Forward - camera.End.Forward).Length < 1e-9);
        Assert.Equal(camera.Start.FocalLength, camera.End.FocalLength);
        var chest = Joint(Still, "alice", 0, "chest");
        Assert.True((chest - camera.End.Position).Length < (chest - camera.Start.Position).Length - 0.5);

        // Eased: still at both ends, quickest in the middle.
        double Step(int i) => (camera.Poses[i + 1].Position - camera.Poses[i].Position).Length;
        int mid = camera.Poses.Count / 2;
        Assert.True(Step(0) < Step(mid) / 5);
        Assert.True(Step(camera.Poses.Count - 2) < Step(mid) / 5);

        var metre = Compile("shot 1 wide bars 1-4 look alice dolly out 1m", Still).Cameras[0];
        Assert.Equal(1, (metre.End.Position - metre.Start.Position).Length, 6);
        Assert.True((metre.End.Position - metre.Start.Position).Dot(metre.Start.Forward) < 0);
    }

    [Fact]
    public void ATruckAndACraneMoveSidewaysAndUp()
    {
        var truck = Compile("shot 1 medium bars 1-4 look alice truck left 1m", Still).Cameras[0];
        var moved = truck.End.Position - truck.Start.Position;
        Assert.Equal(-1, moved.Dot(truck.Start.Right), 6);
        Assert.True((truck.Start.Forward - truck.End.Forward).Length < 1e-9);

        var crane = Compile("shot 1 medium bars 1-4 look alice crane up", Still).Cameras[0];
        Assert.True(crane.End.Position.Y > crane.Start.Position.Y + 0.5);
        Assert.InRange(crane.End.Pitch, -31, -29);   // it ends at the high angle
    }

    /// <summary>alice and carol side by side, 2.5 m apart, facing the audience.</summary>
    private static readonly Dance Pair = Dance(("alice", _ => Pose(-1.25, 0)), ("carol", _ => Pose(1.25, 0)));

    [Fact]
    public void ATrackGoesPastTurningToKeepTheSubject()
    {
        // DESIGN.md 8.8: 2 m to the camera's right, the fixed camera in the middle of it, always aiming at alice, the lens
        // the same all the way.
        var c = Compile("shot 1 medium bars 1-4 look alice track right 2m", Still);
        NoErrors(c);
        var camera = c.Cameras[0];
        Assert.Equal(2, (camera.End.Position - camera.Start.Position).Length, 3);
        Assert.True((camera.End.Position - camera.Start.Position).Dot(camera.Start.Right) > 0);   // to its right
        Assert.All(camera.Poses, p => Assert.Equal(camera.Start.FocalLength, p.FocalLength, 9));
        foreach (var pose in camera.Poses)
            Assert.InRange(pose.Project(Joint(Still, "alice", 0, "chest")).X, -0.2, 0.2);
        Assert.DoesNotContain(c.Diagnostics, d => d.Code == "HM3003");
        // Without an amount, as far as the camera stands from her: a bold move.
        var bold = Compile("shot 1 medium bars 1-4 look alice track left", Still).Cameras[0];
        Assert.True((bold.End.Position - bold.Start.Position).Length >= 1.5);
    }

    [Fact]
    public void AZoomChangesTheLensWhereTheCameraStands()
    {
        var c = Compile("shot 1 wide bars 1-4 look alice zoom in to close", Still);
        NoErrors(c);
        var camera = c.Cameras[0];
        Assert.All(camera.Poses, p => Assert.True((p.Position - camera.Start.Position).Length < 1e-9));
        Assert.True(camera.End.FocalLength > camera.Start.FocalLength * 2.5);
        Assert.InRange(camera.End.Project(Joint(Still, "alice", 0, "head")).Y, -0.6, 0.9);   // her face fills the close shot
        Assert.DoesNotContain(c.Diagnostics, d => d.Code == "HM3003");   // the feet leave on purpose
        Assert.Contains("HM1017", Compile("shot 1 close bars 1-4 look alice zoom in", Still).Diagnostics.Select(d => d.Code));
        Assert.Contains("HM1018", Compile("shot 1 medium bars 1-4 look alice zoom in to wide", Still).Diagnostics.Select(d => d.Code));
    }

    [Fact]
    public void APanToTurnsFromOneToTheOther()
    {
        // DESIGN.md 8.8, 8.9: from far off on a long lens it holds on alice on a third of the picture, turns to carol and
        // holds on her on the other third; the picture is just wide enough that the other stays in it all the while.
        var c = Compile("shot 1 medium bars 1-4 look alice pan to carol", Pair);
        NoErrors(c);
        var camera = c.Cameras[0];
        Assert.All(camera.Poses, p => Assert.True((p.Position - camera.Start.Position).Length < 1e-9));
        Assert.True(camera.Start.FocalLength >= CameraSolver.PanToLens);
        double aliceAt = camera.Start.Project(Joint(Pair, "alice", 0, "chest")).X;
        double carolAt = camera.Start.Project(Joint(Pair, "carol", 0, "chest")).X;
        double carolEnd = camera.End.Project(Joint(Pair, "carol", 0, "chest")).X;
        // Each on a third, on its own side: not in the very middle, with half a picture of empty room beside.
        Assert.InRange(Math.Abs(aliceAt), 0.2, 0.5);
        Assert.InRange(Math.Abs(carolEnd), 0.2, 0.5);
        Assert.True(aliceAt * carolAt < 0 && carolEnd * carolAt > 0);
        foreach (var pose in camera.Poses)
            foreach (var who in new[] { "alice", "carol" })
                Assert.InRange(pose.Project(Joint(Pair, who, 0, "chest")).X, -1, 1);   // both in the picture throughout
        Assert.InRange(Math.Abs(carolAt), 0.6, 0.85);   // at the edge at first, with no room past her
        Assert.DoesNotContain(c.Diagnostics, d => d.Code == "HM3003");
        Assert.Contains("HM1007", Compile("shot 1 medium bars 1-4 look alice pan to nobody", Pair).Diagnostics.Select(d => d.Code));
    }

    [Fact]
    public void AnOrbitGoesRoundAtTheSameDistance()
    {
        var c = Compile("shot 1 medium bars 1-4 look alice orbit left", Still);
        NoErrors(c);
        var camera = c.Cameras[0];
        var pivot = camera.Start.Aim;
        foreach (var pose in camera.Poses)
            Assert.Equal((camera.Start.Position - pivot).Flat.Length, (pose.Position - pivot).Flat.Length, 6);
        // 90° round, toward the camera's own left; alice stays in the middle.
        double turned = Math.Acos(camera.Start.Forward.Flat.Normalized().Dot(camera.End.Forward.Flat.Normalized())) * 180 / Math.PI;
        Assert.Equal(90, turned, 3);
        Assert.True((camera.Poses[1].Position - camera.Start.Position).Dot(camera.Start.Right) < 0);
        var (x, _, _) = camera.End.Project(Joint(Still, "alice", 80, "chest"));
        Assert.InRange(Math.Abs(x), 0, 0.15);
    }

    [Fact]
    public void FollowKeepsAWalkingFigureCloseWhereAFixedCameraIsToldOfIt()
    {
        var fixedClose = Compile("shot 1 close bars 1-4 look alice.face", Walking);
        var warning = Assert.Single(fixedClose.Diagnostics, d => d.Code == "HM2003");
        Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);

        var c = Compile("shot 1 close bars 1-4 look alice.face follow", Walking);
        NoErrors(c);
        Assert.DoesNotContain(c.Diagnostics, d => d.Code == "HM2003");
        var camera = c.Cameras[0];
        double distance = (camera.Start.Aim - camera.Start.Position).Length;
        for (int f = camera.FirstFrame; f <= camera.LastFrame; f++)
        {
            var pose = camera.PoseAt(f);
            Assert.Equal(distance, (pose.Aim - pose.Position).Length, 6);
            // The face is in the picture at every frame, near the middle across.
            var (x, y, depth) = pose.Project(Joint(Walking, "alice", f, "head"));
            Assert.True(depth > 0);
            Assert.InRange(Math.Abs(x), 0, 0.3);
            Assert.InRange(Math.Abs(y), 0, 0.92);
        }
        // Close: far nearer than the fixed camera, which stands back to keep the whole walk in.
        Assert.True(distance < (fixedClose.Cameras[0].Aim - fixedClose.Cameras[0].Position).Length / 2);
    }

    [Fact]
    public void APanStandsStillAndTurnsAfterTheFigure()
    {
        var c = Compile("shot 1 medium bars 1-4 look alice pan", Walking);
        NoErrors(c);
        var camera = c.Cameras[0];
        Assert.True(camera.Moves);
        foreach (var pose in camera.Poses)
        {
            Assert.True((pose.Position - camera.Start.Position).Length < 1e-9);
            Assert.Equal(0, pose.Pitch, 6);   // eye: the pan keeps it level
        }
        for (int f = camera.FirstFrame; f <= camera.LastFrame; f += 10)
        {
            var (x, _, _) = camera.PoseAt(f).Project(Joint(Walking, "alice", f, "chest"));
            Assert.InRange(Math.Abs(x), 0, 0.35);
        }

        var by = Compile("shot 1 medium bars 1-4 look alice pan left 30", Still).Cameras[0];
        double yaw = CameraPose.Yaw(by.End.Forward) - CameraPose.Yaw(by.Start.Forward);
        Assert.Equal(30, yaw * 180 / Math.PI, 3);   // left is a positive heading
    }

    [Fact]
    public void OverAShoulderPutsTheNearHeadAtTheEdge()
    {
        // alice at the origin facing +z, bob 3 m in front of her facing her.
        foreach (var (line, near) in new[] { ("over bob", -1), ("over bob.left", 1) })
        {
            var c = Compile($"shot 1 medium bars 1-4 look alice {line}", Still);
            NoErrors(c);
            var camera = c.Cameras[0];
            Assert.False(camera.Moves);
            Assert.True(camera.Position.Z > 3);   // behind bob
            var (ax, ay, ad) = camera.Project(Joint(Still, "alice", 0, "head"));
            var (bx, _, bd) = camera.Project(Joint(Still, "bob", 0, "head"));
            Assert.True(ad > 0 && bd > 0);
            Assert.InRange(ax * -near, 0.1, 0.6);   // alice a little off the middle, away from bob
            Assert.InRange(Math.Abs(ay), 0, 0.9);
            Assert.True(bx * near > 0.6);   // bob's head toward the near edge
        }
    }

    [Fact]
    public void TheJsonCarriesAPoseForEveryFrameOfAMovingShot()
    {
        var c = Compile("shot 1 medium bars 1-2 look alice orbit left\nshot 2 medium bars 3-4 look alice", Still);
        using var preview = JsonDocument.Parse(Hanamichi.Core.Output.PreviewJson.Write(c));
        var shots = preview.RootElement.GetProperty("shots");
        var moving = shots[0];
        Assert.Equal(c.Cameras[0].FirstFrame, moving.GetProperty("firstFrame").GetInt32());
        Assert.Equal(c.Cameras[0].Poses.Count, moving.GetProperty("frames").GetArrayLength());
        Assert.Equal(10, moving.GetProperty("frames")[0].GetArrayLength());
        Assert.Contains("orbit left", moving.GetProperty("label").GetString());
        Assert.False(shots[1].TryGetProperty("frames", out _));

        using var cameras = JsonDocument.Parse(Hanamichi.Core.Output.CamerasJson.Write(c));
        var first = cameras.RootElement.GetProperty("shots")[0];
        Assert.Equal("orbit left", first.GetProperty("move").GetString());
        Assert.Equal(c.Cameras[0].Poses.Count, first.GetProperty("frames").GetArrayLength());
    }

    [Fact]
    public void FromTheSideARowOfDancersIsFilmedFromAThreeQuarterView()
    {
        // Three in a row across the stage, facing the audience: from the left they stand one behind another.
        var row = Dance(("alice", _ => Pose(0, 0)), ("bob", _ => Pose(-1.6, 0)), ("carol", _ => Pose(1.6, 0)));
        var front = Compile("shot 1 wide bars 1-4 look alice bob carol", row);
        Assert.DoesNotContain(front.Diagnostics, d => d.Code == "HM2004");
        Assert.True(front.Cameras[0].Position.Z > 3 && Math.Abs(front.Cameras[0].Position.X) < 0.5);

        var side = Compile("shot 1 wide bars 1-4 look alice bob carol from left", row);
        NoErrors(side);
        Assert.Contains(side.Diagnostics, d => d.Code == "HM2004" && d.Severity == DiagnosticSeverity.Info);
        // Still on the left (+x), but turned toward the front (+z), and the three apart across the picture.
        var camera = side.Cameras[0];
        double degrees = Math.Atan2(camera.Position.X, camera.Position.Z) * 180 / Math.PI;
        Assert.InRange(degrees, 45, 85);
        var xs = new[] { "bob", "alice", "carol" }.Select(n => camera.Project(Joint(row, n, 0, "chest")).X).Order().ToArray();
        Assert.True(xs[1] - xs[0] > 0.15 && xs[2] - xs[1] > 0.15);
    }

    [Fact]
    public void TheComparisonPairsTheShotsByNumber()
    {
        var words = Compile("shot 1 wide bars 1-2 look alice\nshot 2 medium bars 3-4 look alice", Still);
        var hand = Compile("shot 1 bars 1-2 at 0 1.5 6 look alice\nshot 3 bars 5-6 at 2 1.5 6 look alice", Still);
        var one = Hanamichi.Core.Output.StoryboardSheet.Render(words);
        var both = Hanamichi.Core.Output.StoryboardSheet.Compare(words, "words", hand, "hand");
        // Shots 1 (both), 2 (words only) and 3 (hand only): four rows, two more than the words' sheet.
        int row = (both.Height - one.Height) / 2;
        Assert.True(row > 200);
        Assert.Equal(one.Height + 2 * row, both.Height);
        Assert.Equal(one.Width, both.Width);
    }

    [Fact]
    public void TheGrammarForAgentsNamesEveryWordOfTheLanguage()
    {
        string folder = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(folder, "Hanamichi.slnx")))
            folder = Path.GetDirectoryName(folder)!;
        string grammar = File.ReadAllText(Path.Combine(folder, "docs", "GRAMMAR_FOR_LLM.md"));
        var words = new[] { "title", "dance", "shot", "bars", "beats", "look", "from", "over", "at", "lens", "to", "in", "out", "up", "down", "line", "none", "cross",
                // M3 (DESIGN.md 6): the room, the set, the cast, the lines
                "room", "height", "open", "window", "door", "width", "sill", "north", "south", "east", "west", "prop", "put", "on", "held",
                "facing", "size", "backdrop", "turn", "cast", "dancer", "starts", "loop", "say", "front", "stageLeft", "stageRight",
                // M4 (DESIGN.md 7): the words for how things look
                "style", "describe", "picture",
                // How the film ends (DESIGN.md 8.10)
                "ending", "hold",
                // M5 (DESIGN.md 8): the stage and its lights
                "stage", "floor", "gloss", "matte", "screen", "back", "haze", "truss", "fixture", "cue", "all", "blackout",
                "off", "pan", "tilt", "zoom", "still", "delay", "fade", "upper", "full", "beat", "bar", "2bars" }
            .Concat(Parser.FixtureKinds).Concat(Parser.EffectKinds).Concat(Hanamichi.Core.Stages.LightColours.Named.Keys)
            .Concat(Parser.ShapeKinds)
            .Concat(Parser.Moves.Keys).Concat(Parser.Sides.Keys).Concat(Hanamichi.Core.Semantics.Binder.Parts.Keys)
            .Concat(Enum.GetNames<ShotSize>().Concat(Enum.GetNames<ShotAngle>()).Select(n => n.ToLowerInvariant()));
        // The code in the file: `spans` and ``` blocks; every word of the language is somewhere in it.
        string code = string.Join("\n", System.Text.RegularExpressions.Regex.Matches(grammar, "```.*?```|`[^`\n]+`",
            System.Text.RegularExpressions.RegexOptions.Singleline).Select(m => m.Value));
        foreach (string word in words)
            Assert.Matches($@"(?<![\w-]){System.Text.RegularExpressions.Regex.Escape(word)}(?![\w-])", code);
    }

    [Fact]
    public void EaseIsStillAtBothEnds()
    {
        Assert.Equal(0, CameraSolver.Ease(0));
        Assert.Equal(1, CameraSolver.Ease(1));
        Assert.Equal(0.5, CameraSolver.Ease(0.5));
    }
}
