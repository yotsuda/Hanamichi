using System.Text.Json;
using Hanamichi.Core.Cameras;

namespace Hanamichi.Core.Output;

/// <summary>
/// What `hanamichi guides` writes (M4, DESIGN.md 7.3): for each shot a folder <c>shotNN</c> with the guides for a video model
/// as numbered PNGs (<c>depth/</c>, <c>pose/</c>, <c>lines/</c>, <c>mask/</c>), the first frame as the sheet draws it
/// (<c>first.png</c>) and <c>prompt.json</c> (the words, the pictures of who is in it, the time and the files); and
/// <c>guides.json</c> listing the shots. The CLI makes MP4s of the PNGs when ffmpeg is there.
/// </summary>
public static class Guides
{
    public static readonly string[] Kinds = ["depth", "pose", "lines", "mask"];

    /// <summary>A shot's folder and how many frames each guide has.</summary>
    public sealed record GuideShot(int Number, string Folder, int Frames);

    /// <summary>The shot's frames at <paramref name="fps"/>: the dance's frame for each (the nearest, inside the shot).</summary>
    public static IReadOnlyList<int> FramesOf(SolvedCamera camera, double danceFps, double fps)
    {
        var shot = camera.Shot;
        int count = Math.Max(1, (int)Math.Round(shot.Length * fps));
        return Enumerable.Range(0, count)
            .Select(k => Math.Clamp((int)Math.Round((shot.Start + k / fps) * danceFps), camera.FirstFrame, camera.LastFrame))
            .ToList();
    }

    public static string FolderName(int shot) => $"shot{shot:00}";

    public static IReadOnlyList<GuideShot> Write(HanamichiCompilation compilation, string directory, int width, int height, double fps, IReadOnlyCollection<int>? only = null)
    {
        var bound = compilation.Bound;
        var result = new List<GuideShot>();
        if (bound.Dance is not { } dance)
            return result;
        Directory.CreateDirectory(directory);
        var render = new GuideRender(dance, bound.Scene, width, height);
        var colors = render.MaskColors();
        var prompts = new List<(SolvedCamera Camera, GuidePrompt.Words Words)>();
        foreach (var camera in compilation.Cameras)
        {
            if (only is { Count: > 0 } && !only.Contains(camera.Shot.Number))
            {
                // Not drawn this time, but listed in guides.json all the same (its folder may be there from before).
                int middle = (camera.FirstFrame + camera.LastFrame) / 2;
                prompts.Add((camera, GuidePrompt.Of(compilation, camera, render, render.Render(camera.PoseAt(middle), middle))));
                continue;
            }
            string folder = Path.Combine(directory, FolderName(camera.Shot.Number));
            foreach (string kind in Kinds)
            {
                string sub = Path.Combine(folder, kind);
                if (Directory.Exists(sub))
                    foreach (var old in Directory.GetFiles(sub, "*.png"))
                        File.Delete(old);
                Directory.CreateDirectory(sub);
            }
            var frames = FramesOf(camera, dance.Fps, fps);
            // Near and far from the first, middle and last frames, so the depth is the same scale all through the shot.
            int[] probes = [frames[0], frames[frames.Count / 2], frames[^1]];
            var probed = probes.Select(f => render.Render(camera.PoseAt(f), f)).ToList();
            var (near, far) = GuideRender.DepthRange(probed);
            for (int k = 0; k < frames.Count; k++)
            {
                int frame = frames[k];
                var pose = camera.PoseAt(frame);
                var g = render.Render(pose, frame);
                string name = $"{k + 1:0000}.png";
                GuideRender.DepthPicture(g, near, far).SavePng(Path.Combine(folder, "depth", name));
                render.PosePicture(g, pose, frame).SavePng(Path.Combine(folder, "pose", name));
                GuideRender.LinesPicture(g).SavePng(Path.Combine(folder, "lines", name));
                render.MaskPicture(g).SavePng(Path.Combine(folder, "mask", name));
            }
            StoryboardSheet.Still(compilation, camera, frames[0], width, height).SavePng(Path.Combine(folder, "first.png"));
            var words = GuidePrompt.Of(compilation, camera, render, probed[1]);
            prompts.Add((camera, words));
            File.WriteAllText(Path.Combine(folder, "prompt.json"), PromptJson(compilation, camera, words, frames.Count, width, height, fps, near, far, colors) + Environment.NewLine);
            result.Add(new GuideShot(camera.Shot.Number, folder, frames.Count));
        }
        File.WriteAllText(Path.Combine(directory, "guides.json"), IndexJson(compilation, prompts, width, height, fps) + Environment.NewLine);
        return result;
    }

    private static double R(double v) => Math.Round(v, 3);

    private static Utf8JsonWriter Writer(Stream stream) =>
        new(stream, new JsonWriterOptions { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    private static string PromptJson(HanamichiCompilation compilation, SolvedCamera camera, GuidePrompt.Words words, int frames, int width, int height, double fps,
        double near, double far, IReadOnlyDictionary<string, uint> colors)
    {
        var bound = compilation.Bound;
        var shot = camera.Shot;
        using var stream = new MemoryStream();
        using (var w = Writer(stream))
        {
            w.WriteStartObject();
            w.WriteNumber("shot", shot.Number);
            w.WriteNumber("start", R(shot.Start));
            w.WriteNumber("end", R(shot.End));
            w.WriteNumber("seconds", R(shot.Length));
            w.WriteNumber("fps", fps);
            w.WriteNumber("frames", frames);
            w.WriteStartArray("size");
            w.WriteNumberValue(width);
            w.WriteNumberValue(height);
            w.WriteEndArray();
            w.WriteString("prompt", words.Prompt);
            w.WriteString("camera", words.Camera);
            // What is not in the picture and should not be drawn: for the model's negative prompt.
            w.WriteStartArray("avoid");
            foreach (var word in words.Avoid)
                w.WriteStringValue(word);
            w.WriteEndArray();
            // The pictures of the people in the picture who have one (the reference images a model may take).
            w.WriteStartArray("pictures");
            foreach (var (name, _) in words.Seen)
            {
                if (bound.Looks.Of.TryGetValue(name, out var d) && d.Picture is { } picture)
                {
                    w.WriteStartObject();
                    w.WriteString("name", name);
                    w.WriteString("file", picture);
                    w.WriteEndObject();
                }
            }
            w.WriteEndArray();
            w.WriteStartArray("seen");
            foreach (var (name, share) in words.Seen)
            {
                w.WriteStartObject();
                w.WriteString("name", name);
                w.WriteNumber("share", share);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteStartArray("says");
            foreach (var say in bound.Dialogue.Where(s => s.Start < shot.End - 1e-6 && s.End > shot.Start + 1e-6))
            {
                w.WriteStartObject();
                w.WriteString("name", say.Name);
                w.WriteString("text", say.Text);
                w.WriteNumber("start", R(Math.Max(0, say.Start - shot.Start)));
                w.WriteNumber("end", R(Math.Min(shot.Length, say.End - shot.Start)));
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteStartObject("guides");
            foreach (string kind in Kinds)
                w.WriteString(kind, kind + "/%04d.png");
            w.WriteString("first", "first.png");
            w.WriteEndObject();
            w.WriteStartObject("depth");
            w.WriteNumber("near", R(near));
            w.WriteNumber("far", R(far));
            w.WriteString("encoding", "inverse depth, white near");
            w.WriteEndObject();
            w.WriteStartObject("mask");
            foreach (var (name, color) in colors)
                w.WriteString(name, $"#{color:x6}");
            w.WriteEndObject();
            w.WriteEndObject();
        }
        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    private static string IndexJson(HanamichiCompilation compilation, List<(SolvedCamera Camera, GuidePrompt.Words Words)> prompts, int width, int height, double fps)
    {
        var bound = compilation.Bound;
        using var stream = new MemoryStream();
        using (var w = Writer(stream))
        {
            w.WriteStartObject();
            if (bound.Title is { } title)
                w.WriteString("title", title);
            if (bound.Looks.Style is { } style)
                w.WriteString("style", style);
            w.WriteNumber("fps", fps);
            w.WriteStartArray("size");
            w.WriteNumberValue(width);
            w.WriteNumberValue(height);
            w.WriteEndArray();
            w.WriteStartArray("shots");
            foreach (var (camera, words) in prompts)
            {
                w.WriteStartObject();
                w.WriteNumber("shot", camera.Shot.Number);
                w.WriteString("folder", FolderName(camera.Shot.Number));
                w.WriteNumber("start", R(camera.Shot.Start));
                w.WriteNumber("end", R(camera.Shot.End));
                w.WriteString("camera", words.Camera);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    // ---- OpenTimelineIO (DESIGN.md 7.3): the JSON written directly, no library.

    /// <summary>
    /// The edit as an OpenTimelineIO timeline: one video track, a clip for each shot (its length in frames at
    /// <paramref name="fps"/>), each clip's media the file <paramref name="mediaOf"/> gives for the shot, and the lines
    /// spoken as markers on the clips.
    /// </summary>
    public static string Otio(HanamichiCompilation compilation, double fps, Func<int, string> mediaOf)
    {
        var bound = compilation.Bound;
        using var stream = new MemoryStream();
        using (var w = Writer(stream))
        {
            void Time(string name, double frames)
            {
                w.WriteStartObject(name);
                w.WriteString("OTIO_SCHEMA", "RationalTime.1");
                w.WriteNumber("rate", fps);
                w.WriteNumber("value", frames);
                w.WriteEndObject();
            }
            void Range(string name, double start, double duration)
            {
                w.WriteStartObject(name);
                w.WriteString("OTIO_SCHEMA", "TimeRange.1");
                Time("start_time", start);
                Time("duration", duration);
                w.WriteEndObject();
            }
            void Empty()
            {
                w.WriteStartArray("effects");
                w.WriteEndArray();
            }

            w.WriteStartObject();
            w.WriteString("OTIO_SCHEMA", "Timeline.1");
            w.WriteString("name", bound.Title ?? "hanamichi");
            w.WriteStartObject("metadata");
            w.WriteStartObject("hanamichi");
            if (bound.Looks.Style is { } style)
                w.WriteString("style", style);
            w.WriteEndObject();
            w.WriteEndObject();
            w.WriteNull("global_start_time");
            w.WriteStartObject("tracks");
            w.WriteString("OTIO_SCHEMA", "Stack.1");
            w.WriteString("name", "tracks");
            w.WriteNull("source_range");
            Empty();
            w.WriteStartArray("markers");
            w.WriteEndArray();
            w.WriteStartObject("metadata");
            w.WriteEndObject();
            w.WriteStartArray("children");
            w.WriteStartObject();
            w.WriteString("OTIO_SCHEMA", "Track.1");
            w.WriteString("name", "Shots");
            w.WriteString("kind", "Video");
            w.WriteNull("source_range");
            Empty();
            w.WriteStartArray("markers");
            w.WriteEndArray();
            w.WriteStartObject("metadata");
            w.WriteEndObject();
            w.WriteStartArray("children");
            double at = 0;
            foreach (var camera in compilation.Cameras)
            {
                var shot = camera.Shot;
                double start = Math.Round(shot.Start * fps), end = Math.Round(shot.End * fps);
                if (start > at)
                {
                    // Nothing is shot here (HM1013): a gap keeps the clips at their times.
                    w.WriteStartObject();
                    w.WriteString("OTIO_SCHEMA", "Gap.1");
                    w.WriteString("name", "");
                    Range("source_range", 0, start - at);
                    Empty();
                    w.WriteStartArray("markers");
                    w.WriteEndArray();
                    w.WriteStartObject("metadata");
                    w.WriteEndObject();
                    w.WriteEndObject();
                }
                double length = Math.Max(1, end - Math.Max(start, at));
                at = Math.Max(start, at) + length;
                w.WriteStartObject();
                w.WriteString("OTIO_SCHEMA", "Clip.2");
                w.WriteString("name", $"shot {shot.Number}");
                Range("source_range", 0, length);
                w.WriteStartObject("media_references");
                w.WriteStartObject("DEFAULT_MEDIA");
                w.WriteString("OTIO_SCHEMA", "ExternalReference.1");
                w.WriteString("name", $"shot {shot.Number}");
                w.WriteString("target_url", new Uri(Path.GetFullPath(mediaOf(shot.Number))).AbsoluteUri);
                Range("available_range", 0, length);
                w.WriteStartObject("metadata");
                w.WriteEndObject();
                w.WriteEndObject();
                w.WriteEndObject();
                w.WriteString("active_media_reference_key", "DEFAULT_MEDIA");
                Empty();
                w.WriteStartArray("markers");
                foreach (var say in bound.Dialogue.Where(s => s.Start < shot.End - 1e-6 && s.End > shot.Start + 1e-6))
                {
                    double from = Math.Round((Math.Max(say.Start, shot.Start) - shot.Start) * fps);
                    double to = Math.Round((Math.Min(say.End, shot.End) - shot.Start) * fps);
                    w.WriteStartObject();
                    w.WriteString("OTIO_SCHEMA", "Marker.2");
                    w.WriteString("name", say.Name);
                    Range("marked_range", from, Math.Max(1, to - from));
                    w.WriteString("color", "YELLOW");
                    w.WriteString("comment", say.Text);
                    w.WriteStartObject("metadata");
                    w.WriteEndObject();
                    w.WriteEndObject();
                }
                w.WriteEndArray();
                w.WriteStartObject("metadata");
                w.WriteStartObject("hanamichi");
                w.WriteNumber("shot", shot.Number);
                w.WriteNumber("start", R(shot.Start));
                w.WriteNumber("end", R(shot.End));
                w.WriteEndObject();
                w.WriteEndObject();
                w.WriteBoolean("enabled", true);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
            w.WriteEndArray();
            w.WriteEndObject();
            w.WriteEndObject();
        }
        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }
}
