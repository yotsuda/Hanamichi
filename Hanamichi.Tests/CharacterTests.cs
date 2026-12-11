using System.Text;
using Hanamichi.Core;
using Hanamichi.Core.Dances;

namespace Hanamichi.Tests;

/// <summary>Dressed dancers framed at their characters' size (DESIGN.md 8.5, ROADMAP 26).</summary>
public class CharacterTests
{
    private static readonly string[] Joints =
    [
        "pelvis", "waist", "chest", "head", "nose",
        "leftShoulder", "leftElbow", "leftHand", "rightShoulder", "rightElbow", "rightHand",
        "leftHip", "leftKnee", "leftAnkle", "leftToe", "rightHip", "rightKnee", "rightAnkle", "rightToe",
    ];

    // Shosa's 1.7 m figure standing, facing +z (the hips at 0.96, the head's middle at 1.70).
    private static readonly double[][] Standing =
    [
        [0, 0.96, 0], [0, 1.21, 0], [0, 1.46, 0], [0, 1.70, 0], [0, 1.70, 0.12],
        [0.19, 1.43, 0], [0.21, 1.15, 0], [0.22, 0.86, 0], [-0.19, 1.43, 0], [-0.21, 1.15, 0], [-0.22, 0.86, 0],
        [0.10, 0.96, 0], [0.10, 0.53, 0], [0.10, 0.08, 0], [0.10, 0, 0.17], [-0.10, 0.96, 0], [-0.10, 0.53, 0], [-0.10, 0.08, 0], [-0.10, 0, 0.17],
    ];

    /// <summary>
    /// A character 2 units tall in its own file (scaled to `height` by the dancer line): hips at 1, head bone at 1.6,
    /// written as VRM 1.0 or 0.x. The head hangs from the hips; the mesh is under a node of its own.
    /// </summary>
    private static string Vrm(bool zero)
    {
        string bones = zero
            ? """ "VRM":{"humanoid":{"humanBones":[{"bone":"hips","node":1},{"bone":"head","node":2}]}} """
            : """ "VRMC_vrm":{"humanoid":{"humanBones":{"hips":{"node":1},"head":{"node":2}}}} """;
        return """
            {"asset":{"version":"2.0"},"scene":0,"scenes":[{"nodes":[0]}],
             "nodes":[{"children":[1,3]},{"translation":[0,1,0],"children":[2]},{"translation":[0,0.6,0]},{"mesh":0}],
             "meshes":[{"primitives":[{"attributes":{"POSITION":0}}]}],
             "accessors":[{"componentType":5126,"count":3,"type":"VEC3","min":[-0.4,0,-0.2],"max":[0.4,2,0.2]}],
             "extensions":{
            """ + bones + "}}";
    }

    /// <summary>The JSON as a .glb: its chunk, then a binary chunk Core does not read.</summary>
    private static byte[] Glb(string json)
    {
        var text = Encoding.UTF8.GetBytes(json);
        int padded = (text.Length + 3) / 4 * 4;
        var bin = new byte[64];
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        w.Write(0x46546C67u);
        w.Write(2u);
        w.Write((uint)(12 + 8 + padded + 8 + bin.Length));
        w.Write((uint)padded);
        w.Write(0x4E4F534Au);
        w.Write(text);
        for (int i = text.Length; i < padded; i++)
            w.Write((byte)' ');
        w.Write((uint)bin.Length);
        w.Write(0x004E4942u);
        w.Write(bin);
        return stream.ToArray();
    }

    private static string Folder()
    {
        string folder = Path.Combine(Path.GetTempPath(), "hanamichi-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AVrmFileGivesItsHipsHeadAndTop(bool zero)
    {
        string folder = Folder();
        string path = Path.Combine(folder, "girl.vrm");
        File.WriteAllBytes(path, Glb(Vrm(zero)));
        var body = Characters.Read(path, out string? problem);
        Assert.Null(problem);
        Assert.Equal(1, body!.Value.Hips, 6);
        Assert.Equal(1.6, body.Value.Head, 6);
        Assert.Equal(2, body.Value.Top, 6);
    }

    [Fact]
    public void AGlbThatIsNoVrmSaysSo()
    {
        string folder = Folder();
        string path = Path.Combine(folder, "box.glb");
        File.WriteAllBytes(path, Glb("""{"asset":{"version":"2.0"},"nodes":[{"mesh":0}],"meshes":[{"primitives":[{"attributes":{"POSITION":0}}]}],"accessors":[{"min":[0,0,0],"max":[1,1,1]}]}"""));
        Assert.Null(Characters.Read(path, out string? problem));
        Assert.Contains("not a VRM", problem);
    }

    /// <summary>One dancer who walks 1 m to stage left over 8 s, dressed in girl.vrm at 1.5 m when <paramref name="model"/> is given.</summary>
    private static Dance Walking(string folder, string? model)
    {
        var frames = Enumerable.Range(0, 81).Select(f =>
        {
            var frame = new float[Joints.Length * 3];
            for (int j = 0; j < Joints.Length; j++)
            {
                frame[j * 3] = (float)(Standing[j][0] + f / 80.0);
                frame[j * 3 + 1] = (float)Standing[j][1];
                frame[j * 3 + 2] = (float)Standing[j][2];
            }
            return frame;
        }).ToList();
        string dressed = model is null ? "" : $$""","model":"{{model}}","modelHeight":1.5""";
        return new Dance("", 10, 16, [new TempoChange(0, 120)], [new MeterChange(0, 4)], Joints, [new DanceFigure("alice", frames)], null)
        {
            ClipJson = $$"""{"fps":10,"hipsHeight":0.96,"figures":[{"name":"alice"{{dressed}}}]}""",
            File = Path.Combine(folder, "d.shosa"),
        };
    }

    private static HanamichiCompilation Compile(Dance dance, string shots = "shot 1 close 8s look alice\n") =>
        HanamichiCompilation.Compile("dance \"d.shosa\"\n" + shots, (_, _) => new DanceLoad(dance, null), Path.GetTempPath());

    [Fact]
    public void ADressedDancerIsFramedAtTheCharactersSize()
    {
        string folder = Folder();
        File.WriteAllBytes(Path.Combine(folder, "models-girl.vrm"), Glb(Vrm(zero: false)));
        var c = Compile(Walking(folder, "models-girl.vrm"));
        var figure = c.Bound.Dance!.Figures[0];
        // Drawn 1.5 m tall (the file is 2): the hips at 0.75, so the legs and the path are 0.75 / 0.96 of the clip's.
        double legs = 0.75 / 0.96;
        Assert.Equal(0.75, figure.Joint(0, 0).Y, 3);
        Assert.Equal(legs, figure.Joint(80, 0).X - figure.Joint(0, 0).X, 3);
        Assert.Equal(0.08 * legs, figure.Joint(0, 13).Y, 3);   // the ankle
        // The head's middle half way from the head bone (1.2) to the top of the hair (1.5).
        Assert.Equal(1.35, figure.Joint(0, 3).Y, 3);
        // The close shot aims at the character's head, not at the clip figure's 1.70.
        double dressedAim = c.Cameras[0].Poses[0].Aim.Y, plainAim = Compile(Walking(folder, null)).Cameras[0].Poses[0].Aim.Y;
        Assert.InRange(dressedAim, 1.2, 1.5);
        Assert.InRange(plainAim - dressedAim, 0.25, 0.45);
    }

    [Fact]
    public void ADancerWhoseCharacterIsNotThereIsFramedAsTheClipHasThem()
    {
        string folder = Folder();
        var dance = Walking(folder, "missing.vrm");
        var c = Compile(dance);
        Assert.Same(dance.Figures[0], c.Bound.Dance!.Figures[0]);
        var plain = Walking(folder, null);
        Assert.Same(plain.Figures[0], Compile(plain).Bound.Dance!.Figures[0]);
    }
}
