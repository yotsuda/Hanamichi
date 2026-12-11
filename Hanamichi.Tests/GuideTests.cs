using System.Text.Json;
using Hanamichi.Core;
using Hanamichi.Core.Cameras;
using Hanamichi.Core.Output;
using Hanamichi.Core.Syntax;
using static Hanamichi.Tests.SceneTests;

namespace Hanamichi.Tests;

/// <summary>M4 (DESIGN.md 7): `style` and `describe`, the guides for a video model, the prompts, OpenTimelineIO.</summary>
public class GuideTests
{
    private const string Room = "room 6x5 height 2.4\nwindow north at 0 width 1.6\ntable at 0 -1.9\n";

    private const string Looks =
        "style \"a quiet film, warm light\"\n"
        + "describe room \"a small old apartment\"\n"
        + "describe hanako \"a young woman in a navy cardigan\"\n"
        + "describe taro \"a young man in a white shirt\"\n";

    private static HanamichiCompilation Scene(string shots, string looks = Looks) => Compile("title \"t\"\n" + Room + Cast + looks + shots);

    [Fact]
    public void Describe_and_style_are_bound()
    {
        var c = Scene("shot 1 wide 0s-3s look hanako taro\ndescribe shot 1 \"they meet\"\n");
        Assert.False(c.HasErrors, string.Join("\n", c.Diagnostics));
        var looks = c.Bound.Looks;
        Assert.Equal("a quiet film, warm light", looks.Style);
        Assert.Equal("a young woman in a navy cardigan", looks.Of["hanako"].Text);
        Assert.Equal("a small old apartment", looks.Room!.Text);
        Assert.Equal("they meet", looks.Shots[1]);
    }

    [Fact]
    public void Describe_says_what_does_not_add_up()
    {
        var c = Scene("shot 1 wide 0s-3s look hanako taro\n",
            "describe nobody \"x\"\ndescribe shot 9 \"x\"\ndescribe hanako \"a\"\ndescribe hanako \"b\"\ndescribe taro \"c\" picture \"missing.png\"\n");
        Assert.Contains(c.Diagnostics, d => d.Code == "HM1039" && d.Severity == DiagnosticSeverity.Error);
        Assert.Contains(c.Diagnostics, d => d.Code == "HM1041");
        Assert.Contains(c.Diagnostics, d => d.Code == "HM1040");
        Assert.Contains(c.Diagnostics, d => d.Code == "HM1002");
        Assert.Equal("a", c.Bound.Looks.Of["hanako"].Text);
        Assert.Null(c.Bound.Looks.Of["taro"].Picture);
    }

    [Fact]
    public void A_person_without_words_is_noted_only_once_the_file_speaks_of_looks()
    {
        var with = Scene("shot 1 wide 0s-3s look hanako taro\n", "describe hanako \"a\"\n");
        Assert.Contains(with.Diagnostics, d => d.Code == "HM1043" && d.Message.Contains("taro"));
        var without = Scene("shot 1 wide 0s-3s look hanako taro\n", "");
        Assert.DoesNotContain(without.Diagnostics, d => d.Code == "HM1043");
    }

    [Fact]
    public void Describe_needs_its_words()
    {
        var tree = SyntaxTree.Parse("describe hanako\nstyle\ndescribe shot \"x\"\n");
        Assert.Equal(3, tree.Diagnostics.Count(d => d.Code == "HM0002"));
    }

    private static (GuideRender Render, GuideFrame Frame, SolvedCamera Camera, int FrameIndex) Middle(HanamichiCompilation c, int shot, int width = 320, int height = 180)
    {
        var camera = c.Cameras.First(x => x.Shot.Number == shot);
        var render = new GuideRender(c.Bound.Dance!, c.Bound.Scene, width, height);
        int frame = (camera.FirstFrame + camera.LastFrame) / 2;
        return (render, render.Render(camera.PoseAt(frame), frame), camera, frame);
    }

    [Fact]
    public void The_prompt_carries_the_words_the_camera_and_who_speaks()
    {
        var c = Scene("shot 1 wide 0s-3s look hanako taro\nshot 2 medium 3s over taro look hanako\nsay hanako \"Hello.\" 3.5s-5s\n");
        var (render, frame, camera, _) = Middle(c, 1);
        var wide = GuidePrompt.Of(c, camera, render, frame).Prompt;
        Assert.StartsWith("Wide shot, eye level.", wide);
        Assert.Contains("A young woman in a navy cardigan and a young man in a white shirt, facing each other", wide);
        Assert.Contains("Setting: a small old apartment", wide);
        Assert.EndsWith("A quiet film, warm light.", wide);
        Assert.DoesNotContain("speaking", wide);

        (render, frame, camera, _) = Middle(c, 2);
        var over = GuidePrompt.Of(c, camera, render, frame).Prompt;
        Assert.StartsWith("Medium shot, eye level, over-the-shoulder shot. A young woman in a navy cardigan, facing the camera, speaking.", over);
        // the one in the foreground comes after the one looked at, so that the model does not give her his looks (DESIGN.md 7.5)
        Assert.Contains("In the foreground, seen from behind: a young man in a white shirt.", over);
        Assert.DoesNotContain("Hello", over);   // the words would be written on the picture
        Assert.Equal(1, CountOf(over, "a young woman in a navy cardigan"));
    }

    [Fact]
    public void The_prompt_says_what_of_the_room_is_behind_them_and_a_window_out_of_view_is_avoided()
    {
        // DESIGN.md 7.6: told of "a window" with only the pose, the model put one between two people.
        var c = Scene("shot 1 wide 0s-3s look hanako taro\nshot 2 medium 3s over hanako look taro\n");
        var (render, frame, camera, _) = Middle(c, 1);
        var wide = GuidePrompt.Of(c, camera, render, frame);
        Assert.Contains("In the background: the window.", wide.Prompt);
        Assert.Empty(wide.Avoid);

        (render, frame, camera, _) = Middle(c, 2);
        var over = GuidePrompt.Of(c, camera, render, frame);
        Assert.Contains("In the background: a plain wall.", over.Prompt);
        Assert.Equal(["window"], over.Avoid);
    }

    [Fact]
    public void A_letter_in_a_hand_is_held_by_its_edge_in_the_prompt()
    {
        var c = Compile("title \"t\"\n" + Cast + Looks + "prop letter held hanako.rightHand size 0.22x0.01 height 0.11\ndescribe letter \"a letter\"\nshot 1 insert 0s-2s look letter\n");
        var (render, frame, camera, _) = Middle(c, 1);
        Assert.Contains("Close on a letter, held by its edge between the thumb and fingertips of a young woman in a navy cardigan.", GuidePrompt.Of(c, camera, render, frame).Prompt);
    }

    private static int CountOf(string text, string part) => (text.Length - text.Replace(part, "", StringComparison.OrdinalIgnoreCase).Length) / part.Length;

    [Fact]
    public void A_person_fills_the_mask_and_the_depth_where_they_stand()
    {
        var c = Scene("shot 1 wide 0s-3s look hanako taro\n");
        var (render, g, camera, frameIndex) = Middle(c, 1);
        var pose = camera.PoseAt(frameIndex);
        var dance = c.Bound.Dance!;
        foreach (var name in new[] { "hanako", "taro" })
        {
            var chest = dance.Figures.First(f => f.Name == name).Joint(frameIndex, dance.JointIndex("chest"));
            var (x, y, depth) = GuideRender.Project(pose, chest, g.Width, g.Height);
            int i = (int)y * g.Width + (int)x;
            Assert.Equal(render.OwnerOf(name), g.Owner[i]);
            Assert.InRange(g.Depth[i], depth - 0.25, depth);   // the chest's surface, a little nearer than its middle
        }
        // The far wall is behind them, and the window in it shows nothing (the sky).
        var window = GuideRender.Project(pose, new Vec3(0, 1.5, -2.5), g.Width, g.Height);
        int w = (int)window.Y * g.Width + (int)window.X;
        Assert.Equal(0, g.Owner[w]);
        Assert.True(float.IsPositiveInfinity(g.Depth[w]));
        var wall = GuideRender.Project(pose, new Vec3(2.5, 1.5, -2.5), g.Width, g.Height);
        Assert.Equal(1, g.Owner[(int)wall.Y * g.Width + (int)wall.X]);
    }

    [Fact]
    public void The_pose_has_a_face_only_from_in_front()
    {
        // From in front of hanako (she faces +x toward taro) and from behind her.
        var front = Scene("shot 1 medium 0s-2s at 0.8 1.5 0.6 look hanako lens 35\n");
        var behind = Scene("shot 1 medium 0s-2s at -2.4 1.5 0 look hanako lens 35\n");
        int NosePixels(HanamichiCompilation c)
        {
            var (render, g, camera, f) = Middle(c, 1);
            var pose = camera.PoseAt(f);
            var picture = render.PosePicture(g, pose, f);
            // Round hanako's nose only (taro, facing her, shows his own to a camera behind her).
            var dance = c.Bound.Dance!;
            var nose = GuideRender.Project(pose, dance.Figures.First(x => x.Name == "hanako").Joint(f, dance.JointIndex("nose")), g.Width, g.Height);
            int n = 0;
            for (int y = Math.Max(0, (int)nose.Y - 6); y <= Math.Min(picture.Height - 1, (int)nose.Y + 6); y++)
                for (int x = Math.Max(0, (int)nose.X - 6); x <= Math.Min(picture.Width - 1, (int)nose.X + 6); x++)
                    if (picture.ColorAt(x, y) == 0xFF0000)   // the nose's colour (point 0)
                        n++;
            return n;
        }
        Assert.True(NosePixels(front) > 0);
        Assert.Equal(0, NosePixels(behind));
    }

    [Fact]
    public void A_shot_has_its_frames_at_the_guides_rate()
    {
        var c = Scene("shot 1 wide 0s-2s look hanako taro\nshot 2 medium 2s look hanako\n");
        var frames = Guides.FramesOf(c.Cameras[0], c.Bound.Dance!.Fps, 16);
        Assert.Equal(32, frames.Count);
        Assert.Equal(c.Cameras[0].FirstFrame, frames[0]);
        Assert.True(frames.Zip(frames.Skip(1)).All(p => p.Second >= p.First));
        Assert.True(frames[^1] <= c.Cameras[0].LastFrame);
    }

    [Fact]
    public void The_edit_is_OpenTimelineIO()
    {
        var c = Scene("shot 1 wide 0s-2s look hanako taro\nshot 2 medium 2s over taro look hanako\nsay hanako \"Hello.\" 2.5s-3.5s\n");
        string json = Guides.Otio(c, 16, n => Path.Combine(Path.GetTempPath(), $"shot{n:00}.mp4"));
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        Assert.Equal("Timeline.1", root.GetProperty("OTIO_SCHEMA").GetString());
        var track = root.GetProperty("tracks").GetProperty("children")[0];
        Assert.Equal("Video", track.GetProperty("kind").GetString());
        var clips = track.GetProperty("children").EnumerateArray().ToList();
        Assert.Equal(2, clips.Count);
        Assert.All(clips, clip => Assert.Equal("Clip.2", clip.GetProperty("OTIO_SCHEMA").GetString()));
        double Duration(JsonElement clip) => clip.GetProperty("source_range").GetProperty("duration").GetProperty("value").GetDouble();
        Assert.Equal(32, Duration(clips[0]));
        Assert.Equal(32, Duration(clips[1]));
        Assert.StartsWith("file:///", clips[1].GetProperty("media_references").GetProperty("DEFAULT_MEDIA").GetProperty("target_url").GetString());
        var marker = clips[1].GetProperty("markers")[0];
        Assert.Equal("Hello.", marker.GetProperty("comment").GetString());
        Assert.Equal(8, marker.GetProperty("marked_range").GetProperty("start_time").GetProperty("value").GetDouble());   // 0.5 s into the shot
    }

    [Fact]
    public void Guides_are_written_shot_by_shot()
    {
        var c = Scene("shot 1 wide 0s-1s look hanako taro\nshot 2 medium 1s over taro look hanako\n");
        string dir = Path.Combine(Path.GetTempPath(), "hanamichi-guides-" + Guid.NewGuid().ToString("N"));
        try
        {
            var shots = Guides.Write(c, dir, 160, 90, 8, [2]);
            Assert.Single(shots);
            Assert.Equal(8, shots[0].Frames);
            foreach (string kind in Guides.Kinds)
                Assert.Equal(8, Directory.GetFiles(Path.Combine(dir, "shot02", kind), "*.png").Length);
            Assert.True(File.Exists(Path.Combine(dir, "shot02", "first.png")));
            Assert.False(Directory.Exists(Path.Combine(dir, "shot01")));
            using var prompt = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "shot02", "prompt.json")));
            Assert.Equal(8, prompt.RootElement.GetProperty("frames").GetInt32());
            Assert.Contains("over-the-shoulder shot", prompt.RootElement.GetProperty("prompt").GetString());
            using var index = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "guides.json")));
            Assert.Equal(2, index.RootElement.GetProperty("shots").GetArrayLength());   // listed all the same
        }
        finally
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
    }
}
