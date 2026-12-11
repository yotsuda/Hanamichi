using System.Text;
using System.Text.Json;
using Hanamichi.Core.Stages;

namespace Hanamichi.Core.Output;

/// <summary>
/// What `hanamichi cues` writes (M5, DESIGN.md 8.3): the stage's fixtures, its cues with the seconds each begins, and what every
/// fixture gives at every frame as a lighting desk would send it — level, colour, pan, tilt (degrees, as `pan` and `tilt`
/// count) and zoom — and the screen's level and colour. The seed of driving real lights (Art-Net, DMX, a desk's show file)
/// from the same text; nothing here is particular to one desk.
/// </summary>
public static class CuesJson
{
    public static string Write(HanamichiCompilation compilation)
    {
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = false, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            w.WriteStartObject();
            if (compilation.Bound.Stage is not { } stage)
            {
                w.WriteNull("stage");
                w.WriteEndObject();
                w.Flush();
                return Encoding.UTF8.GetString(stream.ToArray());
            }
            var show = stage.Show;
            w.WriteNumber("fps", show.Fps);
            w.WriteNumber("frames", show.Frames);
            w.WriteString("order", "each frame: [level 0-1, red, green, blue 0-1, pan, tilt, zoom (degrees)]; tilt from straight down, pan from the audience (+z) toward stage left (+x)");
            w.WriteStartArray("cues");
            foreach (var cue in stage.Cues)
            {
                w.WriteStartObject();
                w.WriteNumber("cue", cue.Number);
                w.WriteStartArray("starts");
                foreach (double s in cue.Starts)
                    w.WriteNumberValue(Math.Round(s, 4));
                w.WriteEndArray();
                w.WriteString("text", compilation.Tree.Text.Substring(cue.Syntax.Span.Start, cue.Syntax.Span.Length));
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteStartArray("fixtures");
            for (int u = 0; u < show.Units.Count; u++)
            {
                var unit = show.Units[u];
                w.WriteStartObject();
                w.WriteString("fixture", unit.Label);
                w.WriteString("group", unit.Group);
                w.WriteString("kind", unit.Kind);
                w.WriteStartArray("position");
                w.WriteNumberValue(Math.Round(unit.Position.X, 4));
                w.WriteNumberValue(Math.Round(unit.Position.Y, 4));
                w.WriteNumberValue(Math.Round(unit.Position.Z, 4));
                w.WriteEndArray();
                w.WriteStartArray("frames");
                for (int f = 0; f < show.Frames; f++)
                {
                    var look = show.Look(u, f);
                    var (pan, tilt) = LightShow.PanTilt(unit.Position, look.Aim);
                    w.WriteStartArray();
                    w.WriteNumberValue(Math.Round(look.Level, 3));
                    w.WriteNumberValue(Math.Round(look.Colour.X, 3));
                    w.WriteNumberValue(Math.Round(look.Colour.Y, 3));
                    w.WriteNumberValue(Math.Round(look.Colour.Z, 3));
                    w.WriteNumberValue(Math.Round(pan, 2));
                    w.WriteNumberValue(Math.Round(tilt, 2));
                    w.WriteNumberValue(Math.Round(look.Angle, 2));
                    w.WriteEndArray();
                }
                w.WriteEndArray();
                w.WriteEndObject();
            }
            w.WriteEndArray();
            if (stage.Screen is not null)
            {
                w.WriteStartArray("screen");
                for (int f = 0; f < show.Frames; f++)
                {
                    var (level, colour) = show.Screen(f);
                    w.WriteStartArray();
                    w.WriteNumberValue(Math.Round(level, 3));
                    w.WriteNumberValue(Math.Round(colour.X, 3));
                    w.WriteNumberValue(Math.Round(colour.Y, 3));
                    w.WriteNumberValue(Math.Round(colour.Z, 3));
                    w.WriteEndArray();
                }
                w.WriteEndArray();
            }
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }
}
