using Hanamichi.Core;
using Hanamichi.Core.Cameras;
using Hanamichi.Core.Dances;
using Hanamichi.Core.Output;
using Hanamichi.Core.Scenes;
using Hanamichi.Core.Syntax;

namespace Hanamichi.Tests;

/// <summary>M3 (DESIGN.md 6): the room, the set pieces and props, the cast one by one, the lines spoken.</summary>
public class SceneTests
{
    internal static readonly string[] Joints =
    [
        "pelvis", "waist", "chest", "head", "nose",
        "leftShoulder", "leftElbow", "leftHand", "rightShoulder", "rightElbow", "rightHand",
        "leftHip", "leftKnee", "leftAnkle", "leftToe", "rightHip", "rightKnee", "rightAnkle", "rightToe",
    ];

    // A 1.7 m figure standing, facing +z, as Shosa's rig has it (x is its left).
    internal static readonly double[][] Standing =
    [
        [0, 0.96, 0], [0, 1.21, 0], [0, 1.46, 0], [0, 1.70, 0], [0, 1.70, 0.12],
        [0.19, 1.43, 0], [0.21, 1.15, 0], [0.22, 0.86, 0], [-0.19, 1.43, 0], [-0.21, 1.15, 0], [-0.22, 0.86, 0],
        [0.10, 0.96, 0], [0.10, 0.53, 0], [0.10, 0.08, 0], [0.10, 0, 0.17], [-0.10, 0.96, 0], [-0.10, 0.53, 0], [-0.10, 0.08, 0], [-0.10, 0, 0.17],
    ];

    internal static readonly DanceBone[] Bones =
    [
        new(0, 1, 'c'), new(1, 2, 'c'), new(2, 3, 'c'), new(3, 4, 'c'), new(2, 5, 'c'), new(5, 6, 'l'), new(6, 7, 'l'),
        new(2, 8, 'c'), new(8, 9, 'r'), new(9, 10, 'r'), new(0, 11, 'l'), new(11, 12, 'l'), new(12, 13, 'l'), new(13, 14, 'l'),
        new(0, 15, 'r'), new(15, 16, 'r'), new(16, 17, 'r'), new(17, 18, 'r'),
    ];

    /// <summary>The standing figure at (x, z), turned <paramref name="degrees"/> from +z toward +x, its right hand <paramref name="reach"/> m forward.</summary>
    internal static float[] Pose(double x, double z, double degrees, double reach = 0)
    {
        double a = degrees * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
        var frame = new float[Joints.Length * 3];
        for (int j = 0; j < Joints.Length; j++)
        {
            var (px, py, pz) = (Standing[j][0], Standing[j][1], Standing[j][2]);
            if (j == 10)
                (py, pz) = (py + reach * 0.4, pz + reach);
            frame[j * 3] = (float)(x + px * c + pz * s);
            frame[j * 3 + 1] = (float)py;
            frame[j * 3 + 2] = (float)(z - px * s + pz * c);
        }
        return frame;
    }

    /// <summary>
    /// talk.shosa as a test has it: 6 s at 10 frames a second (61 frames); a at the origin facing +z, its right hand going
    /// forward from 2 s to 3 s; b 1 m to stage left (+x) of it, facing +z too.
    /// </summary>
    internal static Dance Talk() =>
        new("talk", 10, 6, [new TempoChange(0, 60)], [new MeterChange(0, 4)], Joints,
        [
            new DanceFigure("a", Enumerable.Range(0, 61).Select(f => Pose(0, 0, 0, Math.Clamp((f - 20) / 10.0, 0, 1) * 0.4)).ToList()),
            new DanceFigure("b", Enumerable.Range(0, 61).Select(f => Pose(1, 0, 0)).ToList()),
        ], null, Bones);

    internal static HanamichiCompilation Compile(string text) =>
        HanamichiCompilation.Compile(text, (_, _) => new DanceLoad(Talk(), null), Path.GetTempPath());

    internal const string Cast = "cast hanako \"talk.shosa\" dancer a at -0.5 0 facing taro\ncast taro \"talk.shosa\" dancer b at 0.5 0 facing hanako\n";

    private static Vec3 Hips(Dance dance, string name, int frame) => dance.Figures.First(f => f.Name == name).Joint(frame, 0);

    [Fact]
    public void TheSceneStatementsParse()
    {
        var tree = SyntaxTree.Parse("""
            room 5x4 height 2.4
            open south
            window north at 0 width 1.6
            door east at -1
            table at 0 -0.9 size 1.2x0.7
            box crate at 2 1 height 0.4
            prop letter "letter.glb" held hanako.rightHand
            put letter on table at 6.2s
            backdrop "dusk.png" turn 90
            cast hanako "talk.shosa" dancer a at -0.6 0 facing left 30 starts 2s loop
            say hanako "Hello." shot 2
            """);
        Assert.Empty(tree.Diagnostics);
        var s = tree.Scene;
        Assert.Equal((5, 4, 2.4), (s.Rooms[0].Width, s.Rooms[0].Depth, s.Rooms[0].Height!.Value));
        Assert.Equal(WallSide.South, s.Opens[0].Wall.Value);
        Assert.True(s.Openings[1].Door);
        Assert.Equal((1.2, 0.7), s.Things[0].Clauses.Size!.Value);
        Assert.Equal("crate", s.Things[1].Name!.Value.Value);
        Assert.Equal("rightHand", s.Things[2].Clauses.Place!.Joint!.Value.Value);
        Assert.Equal(6.2, s.Puts[0].Time.Value);
        Assert.Equal("table", s.Puts[0].Place.On!.Value.Value);
        Assert.Equal(90, s.Backdrops[0].Turn);
        Assert.Equal(30, s.Casts[0].Clauses.Facing!.Degrees);
        Assert.True(s.Casts[0].Clauses.Loop);
        Assert.Equal(2, s.Casts[0].Clauses.Starts);
        Assert.Equal(2, s.Says[0].Shot!.Value.Value);
    }

    [Fact]
    public void ACastIsMovedToWhereItStandsAndTurnedToFaceTheOther()
    {
        var c = Compile(Cast + "shot 1 wide 0s-6s look hanako taro\n");
        Assert.DoesNotContain(c.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        var dance = c.Bound.Dance!;
        Assert.True(dance.InSeconds);
        Assert.Equal(["hanako", "taro"], dance.Figures.Select(f => f.Name));
        var h = Hips(dance, "hanako", 0);
        var t = Hips(dance, "taro", 0);
        Assert.Equal(-0.5, h.X, 3);
        Assert.Equal(0.5, t.X, 3);
        // Hanako faces taro (+x): her nose is on the +x side of her head.
        var figure = dance.Figures[0];
        Assert.True(figure.Joint(0, 4).X - figure.Joint(0, 3).X > 0.1);
        Assert.Equal(90, c.Bound.Cast[0].Facing, 3);
        Assert.Equal(-90, c.Bound.Cast[1].Facing, 3);
    }

    [Fact]
    public void ACastStartsLateAndLoopsOrStands()
    {
        // Hanako's hand goes out from 2 s to 3 s of her file; starting at 2 s, it goes out from 4 s to 5 s of the scene.
        var c = Compile("cast hanako \"talk.shosa\" dancer a starts 2s\nshot 1 wide 0s-10s look hanako\n");
        var hand = c.Bound.Dance!.Figures[0];
        Assert.Equal(hand.Joint(0, 10).Z, hand.Joint(40, 10).Z, 3);
        Assert.True(hand.Joint(50, 10).Z > hand.Joint(40, 10).Z + 0.3);
        // Her movement (6 s) ends at 8 s, before the scene (10 s): she stands, and HM1027 says so; `loop` goes round.
        Assert.Contains(c.Diagnostics, d => d.Code == "HM1027");
        var looped = Compile("cast hanako \"talk.shosa\" dancer a loop\nshot 1 wide 0s-10s look hanako\n");
        Assert.DoesNotContain(looped.Diagnostics, d => d.Code == "HM1027");
        var again = looped.Bound.Dance!.Figures[0];
        Assert.Equal(again.Joint(25, 10).Z, again.Joint(85, 10).Z, 3);
    }

    [Fact]
    public void ACastNeedsItsDancerNamedWhenTheFileHasSeveral()
    {
        var c = Compile("cast hanako \"talk.shosa\"\nshot 1 wide 2s look hanako\n");
        Assert.Contains(c.Diagnostics, d => d.Code == "HM1030");
    }

    [Fact]
    public void BarsNeedASong()
    {
        var c = Compile(Cast + "shot 1 wide bars 1-2 look hanako\n");
        Assert.Contains(c.Diagnostics, d => d.Code == "HM1028");
    }

    [Fact]
    public void AnInsertLooksAtAPropHeldInAHandAndFillsThePicture()
    {
        var c = Compile(Cast + "prop letter held hanako.rightHand size 0.22x0.01 height 0.11\nshot 1 insert 0s-2s look letter\n");
        Assert.DoesNotContain(c.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        var camera = Assert.Single(c.Cameras);
        var letter = c.Bound.Scene.PropBox(c.Bound.Scene.Props.Single(), c.Bound.Dance, camera.FirstFrame).Centre;
        var (x, y, depth) = camera.Project(letter);
        Assert.True(depth > 0.3 && Math.Abs(x) < 0.3 && Math.Abs(y) < 0.3);
        Assert.True((camera.Aim - camera.Position).Length < 1.5);
    }

    [Fact]
    public void AnInsertOfAWholePersonIsAnError()
    {
        var c = Compile(Cast + "shot 1 insert 2s look hanako\n");
        Assert.Contains(c.Diagnostics, d => d.Code == "HM1029");
    }

    [Fact]
    public void APropChangesHandsAtAPut()
    {
        var c = Compile(Cast + "prop letter held hanako.rightHand\nput letter held taro.rightHand at 3s\nshot 1 wide 0s-6s look hanako taro\n");
        var set = c.Bound.Scene;
        var dance = c.Bound.Dance!;
        var letter = set.Props.Single();
        Assert.True(set.PropBox(letter, dance, 10).Contains(Hand.Of(dance, dance.Figures[0], 10, 10)!.Value.Grip, 1e-6));
        Assert.True(set.PropBox(letter, dance, 40).Contains(Hand.Of(dance, dance.Figures[1], 10, 40)!.Value.Grip, 1e-6));
    }

    [Fact]
    public void AHeldPropIsPinchedByItsEdgeAndLiesBeyondTheHand()
    {
        // DESIGN.md 7.6: its middle at the wrist read to a video model as a fist pressed on the letter's face.
        var c = Compile(Cast + "prop letter held hanako.rightHand size 0.22x0.01 height 0.11\nshot 1 wide 0s-6s look hanako taro\n");
        var set = c.Bound.Scene;
        var dance = c.Bound.Dance!;
        var letter = set.Props.Single();
        foreach (int frame in new[] { 10, 40 })   // the arm down, then held out
        {
            var hand = Hand.Of(dance, dance.Figures[0], 10, frame)!.Value;
            var box = set.PropBox(letter, dance, frame);
            Assert.True(box.Contains(hand.Grip, 1e-6));
            Assert.False(box.Contains(hand.Grip - hand.Along * (2 * Hand.GripDepth)));
            Assert.True((box.Centre - hand.Wrist).Dot(hand.Along) > Hand.GripReach + 0.04);
        }
        // Held out, its long side lies along the forearm; hanging, it hangs below the hand.
        var held = Hand.Of(dance, dance.Figures[0], 10, 40)!.Value;
        Assert.True(Math.Abs(set.PropBox(letter, dance, 40).Across.Dot(held.Along.Flat.Normalized())) > 0.9);
        var hanging = Hand.Of(dance, dance.Figures[0], 10, 10)!.Value;
        Assert.True(set.PropBox(letter, dance, 10).Centre.Y < hanging.Grip.Y - 0.04);
    }

    [Fact]
    public void TheCameraIsSolvedInsideTheRoom()
    {
        // A wide shot of two from the front wants to stand 4 m back; the south wall is 1.5 m away.
        var c = Compile("room 6x3\n" + Cast + "shot 1 wide 0s-3s look hanako taro\n");
        var camera = Assert.Single(c.Cameras);
        Assert.True(camera.Position.Z <= 1.5 - Room.WallRoom + 1e-6);
        Assert.True(camera.FocalLength < 35);
        Assert.Contains(c.Diagnostics, d => d.Code == "HM2005");
        // Open, the same wall is no wall: the camera stands where it would.
        var open = Compile("room 6x3\nopen south\n" + Cast + "shot 1 wide 0s-3s look hanako taro\n");
        Assert.True(Assert.Single(open.Cameras).Position.Z > 1.5);
        Assert.DoesNotContain(open.Diagnostics, d => d.Code == "HM2005");
    }

    [Fact]
    public void ACameraPlacedByHandOutsideTheWallsIsTold()
    {
        var c = Compile("room 6x3\n" + Cast + "shot 1 0s-3s at 0 1.5 4 look hanako\n");
        Assert.Contains(c.Diagnostics, d => d.Code == "HM3009");
        Assert.Equal(4, Assert.Single(c.Cameras).Position.Z, 6);
    }

    [Fact]
    public void AFollowingCameraStopsAtTheWallWhenItsSubjectWalksOut()
    {
        // w walks east from the middle through the east wall (x = 3) and on to x = 4.
        var walk = new Dance("walk", 10, 6, [new TempoChange(0, 60)], [new MeterChange(0, 4)], Joints,
            [new DanceFigure("w", Enumerable.Range(0, 61).Select(f => Pose(4.0 * f / 60, 0, 0)).ToList())], null, Bones);
        var c = HanamichiCompilation.Compile("room 6x3\ncast w \"walk.shosa\" dancer w\nshot 1 medium 0s-6s look w follow\n",
            (_, _) => new DanceLoad(walk, null), Path.GetTempPath());
        var camera = Assert.Single(c.Cameras);
        var bm3009 = Assert.Single(c.Diagnostics, d => d.Code == "HM3009");
        Assert.Contains("stops at its last place inside", bm3009.Message);
        // Every pose stands inside the walls; at the end it still aims at w, from where it stopped.
        Assert.All(camera.Poses, p => Assert.True(Math.Abs(p.Position.X) <= 3 - Room.WallRoom + 1e-6 && p.Position.Z <= 1.5 - Room.WallRoom + 1e-6));
        Assert.True(camera.Poses[^1].Aim.X > 3.5);
        Assert.DoesNotContain(c.Diagnostics, d => d.Code == "HM3003" && d.Message.Contains("or `follow`"));
    }

    [Fact]
    public void SomeoneInsideASetPieceIsTold()
    {
        var c = Compile(Cast + "table at 0.5 0\nshot 1 wide 0s-3s look hanako\n");
        Assert.Contains(c.Diagnostics, d => d.Code == "HM1025" && d.Message.Contains("taro"));
    }

    [Fact]
    public void ASetPieceInTheWayIsTold()
    {
        // A shelf between hanako and the camera in front of her.
        var c = Compile("cast hanako \"talk.shosa\" dancer a\nshelf at 0 1.4 size 1x0.4 height 2\nshot 1 medium 0s-3s look hanako\n");
        Assert.Contains(c.Diagnostics, d => d.Code == "HM3004" && d.Message.Contains("the shelf"));
    }

    [Fact]
    public void LinesAreTimedAndTheirReadingChecked()
    {
        var c = Compile(Cast + "shot 1 wide 0s-3s look hanako taro\nshot 2 medium 3s look taro\n"
            + "say hanako \"ずっと渡せなかった、本当にごめんなさい。\" 0.5s-1.5s\nsay hanako \"Hi.\" 1s-2s\nsay taro \"Thank you.\" shot 2\n");
        var says = c.Bound.Dialogue;
        Assert.Equal(3, says.Count);
        Assert.Equal((3, 6), (says[2].Start, says[2].End));
        Assert.Contains(c.Diagnostics, d => d.Code == "HM3010");   // 17 characters in 1 s
        Assert.Contains(c.Diagnostics, d => d.Code == "HM1026");   // hanako again before she has finished
        Assert.Contains(CheckReport.Summary(c, "t.hana"), l => l.Contains("taro says \"Thank you.\""));
    }

    [Fact]
    public void AThingIsNamedAndLookedAtButHasNoParts()
    {
        var c = Compile(Cast + "table at 0 -1.5\nshot 1 wide 0s-3s look table.top\nshot 2 medium 3s look ghost\n");
        Assert.Contains(c.Diagnostics, d => d.Code == "HM1008");
        Assert.Contains(c.Diagnostics, d => d.Code == "HM1007" && d.Message.Contains("the things: table"));
    }

    [Fact]
    public void TheBoxOfAGltfModelIsReadThroughItsNodes()
    {
        string json = """
            {"asset":{"version":"2.0"},"scene":0,"scenes":[{"nodes":[0]}],
             "nodes":[{"translation":[1,0,0],"scale":[2,2,2],"children":[1]},{"mesh":0,"translation":[0,0.5,0]}],
             "meshes":[{"primitives":[{"attributes":{"POSITION":0}}]}],
             "accessors":[{"min":[-0.5,-0.5,-0.5],"max":[0.5,0.5,0.5],"count":8,"type":"VEC3","componentType":5126}]}
            """;
        var bounds = GltfBounds.FromJson(json, out string? problem);
        Assert.Null(problem);
        Assert.Equal(new Vec3(0, 0, -1), bounds!.Value.Min);
        Assert.Equal(new Vec3(2, 2, 1), bounds.Value.Max);
    }

    [Fact]
    public void ABuiltInPieceStandsOnTheFloorFacingTheWayItSays()
    {
        var chair = SetPieces.Build("chair", "chair", new Vec3(1, 0, 2), 90, null, null, null, default);
        Assert.Equal(0.45, chair.Top, 6);
        Assert.All(chair.Boxes, b => Assert.True(b.Corners().Min(p => p.Y) > -1e-9));
        // Facing +x, the back is on the −x side.
        var back = chair.Boxes[^1];
        Assert.True(back.Centre.X < 1);
    }

    [Fact]
    public void TheSheetDrawsTheSetAndTheLines()
    {
        var bare = Compile(Cast + "shot 1 wide 0s-3s look hanako taro\n");
        var set = Compile("room 6x5\nwindow north at 0 width 1.6\ntable at 0 -1.8\n" + Cast + "shot 1 wide 0s-3s look hanako taro\nsay hanako \"Hello.\" 1s-2s\n");
        var a = StoryboardSheet.Render(bare);
        var b = StoryboardSheet.Render(set);
        Assert.True(b.Height > a.Height);   // the line spoken has a row
        Assert.NotNull(PlanView.Render(set));
        Assert.Contains("\"set\"", PreviewJson.Write(set));
        Assert.Contains("\"says\"", PreviewJson.Write(set));
    }

    /// <summary>The standing figure sat down (Shosa's `sit(0.45m)`): the body 0.42 m lower and 0.45 m back, the knees and feet where they stood.</summary>
    private static float[] Seated(double x, double z, double degrees)
    {
        var frame = Pose(x, z, degrees);
        double a = degrees * Math.PI / 180;
        int[] legs = [12, 13, 14, 16, 17, 18];
        for (int j = 0; j < Joints.Length; j++)
        {
            if (legs.Contains(j))
                continue;
            frame[j * 3] -= (float)(0.45 * Math.Sin(a));
            frame[j * 3 + 1] -= 0.42f;
            frame[j * 3 + 2] -= (float)(0.45 * Math.Cos(a));
            if (j is 7 or 10)
            {
                // The hands on the thighs, as Shosa rests an arm that is not written.
                frame[j * 3] += (float)(0.25 * Math.Sin(a));
                frame[j * 3 + 1] += 0.2f;
                frame[j * 3 + 2] += (float)(0.25 * Math.Cos(a));
            }
        }
        return frame;
    }

    /// <summary>
    /// sit.shosa as a test has it: `s` stands at (2, 0) facing +x and is down on a 0.45 m seat from 2 s; `t` sits from
    /// the first frame; `u` only stands.
    /// </summary>
    private static Dance Sitting() =>
        new("sit", 10, 6, [new TempoChange(0, 60)], [new MeterChange(0, 4)], Joints,
        [
            new DanceFigure("s", Enumerable.Range(0, 61).Select(f => f < 20 ? Pose(2, 0, 90) : Seated(2, 0, 90)).ToList()),
            new DanceFigure("t", Enumerable.Range(0, 61).Select(_ => Seated(-2, 0, 0)).ToList()),
            new DanceFigure("u", Enumerable.Range(0, 61).Select(_ => Pose(0, 2, 0)).ToList()),
        ], null, Bones);

    private static HanamichiCompilation CompileSitting(string text) =>
        HanamichiCompilation.Compile(text, (_, _) => new DanceLoad(Sitting(), null), Path.GetTempPath());

    [Fact]
    public void SomeoneCastOnAChairSitsOnItFacingTheWayItFaces()
    {
        var c = CompileSitting("chair at 1 1 facing stageLeft\ncast s \"sit.shosa\" dancer s on chair\nshot 1 wide 0s-6s look s\n");
        Assert.Empty(c.Diagnostics.Where(d => d.Severity >= DiagnosticSeverity.Warning).Select(d => $"{d.Code}: {d.Message}"));
        var hips = Hips(c.Bound.Dance!, "s", 40);
        Assert.Equal(1, hips.X, 2);
        Assert.Equal(1, hips.Z, 2);
        Assert.Equal(0.54, hips.Y, 2);
        // Before they sit they stand 0.45 m in front of the seat (the chair faces +x), facing the way it faces.
        var standing = Hips(c.Bound.Dance!, "s", 0);
        Assert.Equal(1.45, standing.X, 2);
        Assert.Equal(1, standing.Z, 2);
        var cast = Assert.Single(c.Bound.Cast);
        Assert.Equal(90, cast.Facing, 1);
        Assert.Equal("chair", cast.Seat);
        Assert.Contains("(so that they sit on the chair)", string.Join("\n", CheckReport.Summary(c, "x.hana")));
    }

    [Fact]
    public void OnASofaTheHipsAreNearItsFrontAndLeftOrRightOfItsMiddle()
    {
        // Facing +z, the sitter's left is +x. Sitting from the first frame is sitting too.
        var c = CompileSitting("sofa at 0 0 facing front height 0.9\ncast t \"sit.shosa\" dancer t on sofa left\ncast s \"sit.shosa\" dancer s on sofa right\nshot 1 wide 0s-6s look s t\n");
        Assert.DoesNotContain(c.Diagnostics, d => d.Severity >= DiagnosticSeverity.Error);
        var left = Hips(c.Bound.Dance!, "t", 0);
        Assert.Equal(Casting.SeatSide, left.X, 2);
        Assert.Equal(0.425 - Casting.SeatFromEdge, left.Z, 0.005);
        Assert.Equal(-Casting.SeatSide, Hips(c.Bound.Dance!, "s", 40).X, 2);
        Assert.DoesNotContain(c.Diagnostics, d => d.Code == "HM1025");
    }

    [Fact]
    public void ASeatThatCannotBeIsTold()
    {
        // Never sits; sits on another height than the piece's; faces somewhere else; a prop on one side.
        Assert.Contains(CompileSitting("chair\ncast u \"sit.shosa\" dancer u on chair\n").Diagnostics, d => d.Code == "HM1044" && d.Severity == DiagnosticSeverity.Error);
        Assert.Contains(CompileSitting("table\ncast s \"sit.shosa\" dancer s on table\n").Diagnostics, d => d.Code == "HM1044" && d.Message.Contains("sit(0.72m)"));
        Assert.Contains(CompileSitting("chair\ncast s \"sit.shosa\" dancer s on chair left\n").Diagnostics, d => d.Code == "HM1044" && d.Message.Contains("seats one"));
        Assert.Contains(CompileSitting("chair\ncast s \"sit.shosa\" dancer s on chair facing front\n").Diagnostics, d => d.Code == "HM1033");
        Assert.Contains(CompileSitting("cast s \"sit.shosa\" dancer s on bench\n").Diagnostics, d => d.Code == "HM1007");
        Assert.Contains(CompileSitting("table\nprop cup \"cup.glb\" on table left\n").Diagnostics, d => d.Code == "HM0003");
    }
}
