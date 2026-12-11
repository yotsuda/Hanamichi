using System.Text.Json;
using Hanamichi.Core;
using Hanamichi.Core.Cameras;
using Hanamichi.Core.Dances;
using Hanamichi.Core.Output;
using Hanamichi.Core.Syntax;

namespace Hanamichi.Tests;

/// <summary>M2 (DESIGN.md 5): the line of action, the other checks of film grammar, and the plan.</summary>
public class LineTests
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

    private static readonly DanceBone[] Bones =
    [
        new(0, 1, 'c'), new(1, 2, 'c'), new(2, 3, 'c'), new(2, 5, 'l'), new(5, 6, 'l'), new(6, 7, 'l'), new(2, 8, 'r'), new(8, 9, 'r'), new(9, 10, 'r'),
        new(0, 11, 'l'), new(11, 12, 'l'), new(12, 13, 'l'), new(0, 15, 'r'), new(15, 16, 'r'), new(16, 17, 'r'),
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

    /// <summary>16 beats at 120 bpm (8 s) at 10 frames a second; with a song when <paramref name="music"/> is given.</summary>
    private static Dance Dance(string? music, params (string Name, Func<int, float[]> At)[] figures) =>
        new("", 10, 16, [new TempoChange(0, 120)], [new MeterChange(0, 4)], Joints,
            figures.Select(f => new DanceFigure(f.Name, Enumerable.Range(0, 81).Select(f.At).ToList())).ToList(), music, Bones);

    /// <summary>alice and bob side by side facing the audience, alice on the left of the picture (x = -1), bob at x = 1.</summary>
    private static readonly Dance Pair = Dance(null, ("alice", _ => Pose(-1, 0)), ("bob", _ => Pose(1, 0)));

    /// <summary>alice and bob face each other across the stage: alice at x = -1 facing +x, bob at x = 1 facing -x.</summary>
    private static readonly Dance Facing = Dance(null, ("alice", _ => Pose(-1, 0, 90)), ("bob", _ => Pose(1, 0, -90)));

    private static HanamichiCompilation Compile(string shots, Dance dance) =>
        HanamichiCompilation.Compile("dance \"d.shosa\"\n" + shots, (_, _) => new DanceLoad(dance, null));

    private static string[] Film(HanamichiCompilation c) => c.Diagnostics.Where(d => d.Code.StartsWith("HM3")).Select(d => d.Code).ToArray();

    private static void NoErrors(HanamichiCompilation c) =>
        Assert.False(c.HasErrors, string.Join("\n", c.Diagnostics.Select(d => $"{d.Code} {d.Message}")));

    [Fact]
    public void LineAndCrossAreWritten()
    {
        var tree = SyntaxTree.Parse("line alice bob\nshot 1 medium 2s look alice cross\nline none\n");
        Assert.Empty(tree.Diagnostics);
        Assert.Equal(2, tree.Lines.Count);
        Assert.Equal(("alice", "bob"), (tree.Lines[0].A!.Value.Value, tree.Lines[0].B!.Value.Value));
        Assert.Null(tree.Lines[1].A);
        Assert.NotNull(tree.Shots[0].Cross);
        Assert.Single(tree.Shots[0].Look);   // `look` stops at `cross`
        Assert.Contains(SyntaxTree.Parse("line alice\n").Diagnostics, d => d.Code == "HM0002");
        Assert.Contains(Compile("line alice dave\nshot 1 wide 2s look alice", Pair).Diagnostics, d => d.Code == "HM1007");
        Assert.Contains(Compile("line alice alice\nshot 1 wide 2s look alice", Pair).Diagnostics, d => d.Code == "HM1024");
    }

    [Fact]
    public void ASideIsWhereTheFirstDancerIsOnTheLeft()
    {
        var a = new Vec3(0, 1, 0);
        var b = new Vec3(1, 1, 0);
        Assert.Equal(1, LineOfAction.SideOf(a, b, new Vec3(0.5, 1.5, 5)));    // from the audience A is on the left
        Assert.Equal(-1, LineOfAction.SideOf(a, b, new Vec3(0.5, 1.5, -5)));  // from upstage on the right
        Assert.Equal(0, LineOfAction.SideOf(a, b, new Vec3(-4, 1.5, 0.05)));  // on the line, beyond A
        Assert.Equal(0, LineOfAction.SideOf(a, b, new Vec3(0.5, 1.5, 0.1)));  // on the line, between them
    }

    [Fact]
    public void ACutAcrossTheLineIsTold()
    {
        var c = Compile("""
            shot 1 wide   bars 1   look alice bob
            shot 2 medium bars 2   look bob from back
            shot 3 close  bars 3   look alice
            """, Pair);
        NoErrors(c);
        Assert.Equal(["HM3001", "HM3001"], Film(c));   // into the back, and back out of it
        Assert.Equal([LineStatus.First, LineStatus.Crossed, LineStatus.Crossed], c.Lines.Select(l => l.Status));
        Assert.Contains("shot 1 saw alice on the left of bob", c.Diagnostics.First(d => d.Code == "HM3001").Message);
    }

    [Fact]
    public void CrossSaysTheCrossingIsMeant()
    {
        var c = Compile("""
            shot 1 wide   bars 1   look alice bob
            shot 2 medium bars 2   look bob from back cross
            shot 3 medium bars 3   look alice from back
            """, Pair);
        Assert.Empty(Film(c));
        Assert.Equal([LineStatus.First, LineStatus.CrossedOnPurpose, LineStatus.Kept], c.Lines.Select(l => l.Status));
        // `cross` where nothing crosses is a slip.
        Assert.Equal(["HM3008"], Film(Compile("shot 1 wide bars 1 look alice bob\nshot 2 close bars 2 look bob cross", Pair)));
        Assert.Equal(["HM3008"], Film(Compile("shot 1 wide bars 1 look alice cross", Pair)));
    }

    [Fact]
    public void AShotOnTheLineLetsTheNextTakeEitherSide()
    {
        var c = Compile("""
            shot 1 wide   bars 1   look alice bob
            shot 2 medium bars 2   at -7 1.5 0  look alice
            shot 3 medium bars 3   look bob from back
            """, Pair);
        Assert.Empty(Film(c));
        Assert.Equal([LineStatus.First, LineStatus.Neutral, LineStatus.First], c.Lines.Select(l => l.Status));
    }

    [Fact]
    public void AWrittenLineHoldsAndNoneTakesItAway()
    {
        // Written: carol's two-shot with alice does not draw another line, and the alice-bob line is crossed.
        var trio = Dance(null, ("alice", _ => Pose(-1, 0)), ("bob", _ => Pose(1, 0)), ("carol", _ => Pose(0, -2)));
        var written = Compile("""
            line alice bob
            shot 1 wide   bars 1   look alice bob
            shot 2 wide   bars 2   look alice carol from back
            """, trio);
        Assert.Equal(["HM3001"], Film(written));
        Assert.All(written.Lines, l => Assert.Equal("alice-bob", l.Name));
        // Inferred: alice and carol draw their own line, so nothing is crossed.
        var inferred = Compile("shot 1 wide bars 1 look alice bob\nshot 2 wide bars 2 look alice carol from back", trio);
        Assert.Empty(Film(inferred));
        Assert.Equal("alice-carol", inferred.Lines[1].Name);
        var none = Compile("line none\nshot 1 wide bars 1 look alice bob\nshot 2 medium bars 2 look bob from back", trio);
        Assert.Empty(Film(none));
        Assert.All(none.Lines, l => Assert.Equal(LineStatus.None, l.Status));
    }

    [Fact]
    public void TheShoulderNotSaidKeepsToTheLine()
    {
        // Facing each other across x: from the audience (+z) alice is on the left. Bob's right shoulder is upstage.
        var kept = Compile("shot 1 wide bars 1 look alice bob\nshot 2 medium bars 2 look alice over bob", Facing);
        NoErrors(kept);
        Assert.Empty(Film(kept));
        var camera = kept.Cameras[1];
        Assert.True(camera.Over!.LeftShoulder);
        Assert.True(camera.Position.Z > 0.1, $"{camera.Position}");
        Assert.Contains("over bob.left", string.Join("\n", CheckReport.Summary(kept, "x")));
        // Said, it is kept, and the cut is across.
        var said = Compile("shot 1 wide bars 1 look alice bob\nshot 2 medium bars 2 look alice over bob.right", Facing);
        Assert.Equal(["HM3001"], Film(said));
        Assert.False(said.Cameras[1].Over!.LeftShoulder);
    }

    [Fact]
    public void AJumpCutIsTold()
    {
        var alice = Dance(null, ("alice", _ => Pose(0, 0)));
        Assert.Equal(["HM3002"], Film(Compile("shot 1 medium bars 1 look alice\nshot 2 medium bars 2 look alice", alice)));
        Assert.Empty(Film(Compile("shot 1 medium bars 1 look alice\nshot 2 close bars 2 look alice", alice)));
        Assert.Empty(Film(Compile("shot 1 medium bars 1 look alice\nshot 2 medium bars 2 look alice from left", alice)));
    }

    [Fact]
    public void LeavingThePictureIsTold()
    {
        // alice walks across; a camera placed by hand close with a long lens loses her.
        var walking = Dance(null, ("alice", f => Pose(-3 + 6 * f / 80.0, 0)));
        var c = Compile("shot 1 medium bars 1-4 at 0 1.5 3 lens 85 look alice", walking);
        Assert.Equal(["HM3003"], Film(c));
        Assert.Empty(Film(Compile("shot 1 medium bars 1-4 look alice follow", walking)));
    }

    [Fact]
    public void SomeoneInTheWayIsTold()
    {
        // bob stands between the audience and alice.
        var row = Dance(null, ("alice", _ => Pose(0, 0)), ("bob", _ => Pose(0, 1.5)));
        var c = Compile("shot 1 medium bars 1 look alice", row);
        Assert.Equal(["HM3004"], Film(c));
        Assert.Contains("bob stands in front of alice", c.Diagnostics.First(d => d.Code == "HM3004").Message);
        Assert.Empty(Film(Compile("shot 1 medium bars 1 look alice from left", row)));
        // Over bob's shoulder he is meant to be in front.
        Assert.DoesNotContain("HM3004", Film(Compile("shot 1 medium bars 1 look alice over bob", row)));
    }

    [Fact]
    public void ACameraInsideADancerIsTold()
    {
        var c = Compile("shot 1 medium bars 1 at 1 1.4 0 look alice", Pair);
        Assert.Contains("HM3005", Film(c));
    }

    [Fact]
    public void AWalkThatTurnsAboutAcrossACutIsTold()
    {
        // alice faces the audience and walks to her left (+x): to the right of a picture from the front, to the left from the back.
        var walking = Dance(null, ("alice", f => Pose(-3 + 6 * f / 80.0, 0)));
        var c = Compile("shot 1 medium bars 1-2 look alice follow\nshot 2 medium bars 3-4 look alice from back follow", walking);
        Assert.Contains("HM3006", Film(c));
        Assert.DoesNotContain("HM3006", Film(Compile("shot 1 medium bars 1-2 look alice follow\nshot 2 medium bars 3-4 look alice from back follow cross", walking)));
    }

    [Fact]
    public void ACutBetweenBeatsIsInformation()
    {
        var song = Dance("song.lys", ("alice", _ => Pose(0, 0)));
        var c = Compile("shot 1 wide 1.3s look alice\nshot 2 close 2s look alice", song);
        var d = Assert.Single(c.Diagnostics, d => d.Code == "HM3007");
        Assert.Equal(DiagnosticSeverity.Info, d.Severity);
        Assert.Contains("1.5 s", d.Message);   // the beat nearest 1.3 s at 120 bpm
        Assert.Empty(Film(Compile("shot 1 wide 1.5s look alice\nshot 2 close 2s look alice", song)));
        Assert.Empty(Film(Compile("shot 1 wide 1.3s look alice\nshot 2 close 2s look alice", Dance(null, ("alice", _ => Pose(0, 0))))));
    }

    [Fact]
    public void ThePlanAndThePreviewShowACrossing()
    {
        var c = Compile("shot 1 wide bars 1 look alice bob\nshot 2 medium bars 2 look bob from back", Pair);
        var plan = PlanView.Render(c);
        bool red = false;
        for (int y = 0; y < plan.Height && !red; y++)
            for (int x = 0; x < plan.Width && !red; x++)
                red = plan.ColorAt(x, y) == PlanView.Crossed;
        Assert.True(red);
        Assert.True(StoryboardSheet.Render(c).Width > PlanView.Render(c).Width / 2);

        using var json = JsonDocument.Parse(PreviewJson.Write(c));
        var shots = json.RootElement.GetProperty("shots");
        Assert.Equal("first", shots[0].GetProperty("line").GetProperty("status").GetString());
        var second = shots[1].GetProperty("line");
        Assert.Equal("crossed", second.GetProperty("status").GetString());
        Assert.Equal(1, second.GetProperty("against").GetInt32());
        Assert.Equal("HM3001", shots[1].GetProperty("problems")[0].GetString());
        Assert.Equal("bob", shots[1].GetProperty("look")[0].GetString());
    }
}
