using System.Text.Json;
using System.Text.Json.Nodes;
using Hanamichi.Core.Scenes;

namespace Hanamichi.Core.Dances;

/// <summary>A character's body as its VRM file makes it, standing at rest: the hips and head bones' heights and the top of the highest mesh.</summary>
public readonly record struct CharacterBody(double Hips, double Head, double Top);

/// <summary>
/// The characters the dancers are dressed in (`dancer alice humanoid "girl.vrm" height 150cm` in the Shosa file,
/// DESIGN.md 8.5). The preview draws a dressed dancer at the character's size: its hips at the character's own height,
/// its path scaled to the character's legs from where it stands at the start. The clip's joints are the figure's Shosa
/// solved on (about 1.75 m): the cameras, the checks and the drawings would frame a body taller than the one seen.
/// <see cref="Dress"/> scales the joints the same way, so everything in Core sees the body the preview draws.
/// </summary>
public static class Characters
{
    /// <summary>The hips and the top of a VRM file's character (VRM 1.0 or 0.x), in its own metres, or null and why.</summary>
    public static CharacterBody? Read(string path, out string? problem)
    {
        if (GltfBounds.ReadJson(path, out problem) is not { } json)
            return null;
        try
        {
            using var document = JsonDocument.Parse(json);
            return FromJson(document.RootElement, out problem);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException or ArgumentOutOfRangeException)
        {
            problem = ex.Message;
            return null;
        }
    }

    internal static CharacterBody? FromJson(JsonElement root, out string? problem)
    {
        problem = null;
        var world = GltfBounds.WorldMatrices(root);
        double? Height(string name)
        {
            int? node = null;
            if (root.TryGetProperty("extensions", out var extensions))
            {
                if (extensions.TryGetProperty("VRMC_vrm", out var vrm1) && vrm1.TryGetProperty("humanoid", out var h1)
                    && h1.TryGetProperty("humanBones", out var bones1) && bones1.TryGetProperty(name, out var bone1) && bone1.TryGetProperty("node", out var node1))
                    node = node1.GetInt32();
                else if (extensions.TryGetProperty("VRM", out var vrm0) && vrm0.TryGetProperty("humanoid", out var h0)
                    && h0.TryGetProperty("humanBones", out var bones0) && bones0.ValueKind == JsonValueKind.Array)
                    foreach (var bone in bones0.EnumerateArray())
                        if (bone.TryGetProperty("bone", out var b) && b.GetString() == name && bone.TryGetProperty("node", out var node0))
                            node = node0.GetInt32();
            }
            return node is >= 0 && node < world.Length && world[node.Value] is { } matrix ? GltfBounds.Transform(matrix, 0, 0, 0).Y : null;
        }
        if (Height("hips") is not { } hips || Height("head") is not { } head)
        {
            problem = "it is not a VRM model (it names no hips or head bone in its scene).";
            return null;
        }
        if (GltfBounds.BoundsOf(root) is not { } bounds)
        {
            problem = "it has no mesh with POSITION min and max.";
            return null;
        }
        return new CharacterBody(hips, head, bounds.Max.Y);
    }

    /// <summary>The character's size in the picture: what its file is scaled by (to <c>height</c>, when the dancer line gives one; else 1).</summary>
    public static double Size(CharacterBody body, double? height) => height is > 0 && body.Top > 0.05 ? height.Value / body.Top : 1;

    /// <summary>
    /// How much a dressed figure's legs and path are scaled, as the preview scales them (characters.js `place`): the
    /// character's hips over the clip's <c>hipsHeight</c>.
    /// </summary>
    public static double Legs(CharacterBody body, double? height, double? clipHips) =>
        body.Hips * Size(body, height) / (clipHips is > 0 ? clipHips.Value : 1);

    /// <summary>
    /// How much a dressed figure's trunk, arms and head are scaled about its pelvis: from the hips to the middle of the
    /// character's head (half way from the head bone to the top of its hair, which the solver's head joint stands for) over
    /// the clip figure's own pelvis-to-head length. A character's proportions are its own (a large head, long legs): one
    /// scale for all put the head of the dancer in the song 22 cm above the one seen.
    /// </summary>
    public static double Upper(CharacterBody body, double? height, double clipUpper) =>
        clipUpper > 0.1 ? ((body.Head + body.Top) / 2 - body.Hips) * Size(body, height) / clipUpper : Legs(body, height, null);

    /// <summary>The joints that hang from the hips down (scaled as the legs); the rest is scaled as the upper body.</summary>
    private static bool IsLeg(string joint) =>
        joint.Contains("Hip") || joint.Contains("Knee") || joint.Contains("Ankle") || joint.Contains("Toe") || joint.Contains("Heel") || joint.Contains("Foot");

    /// <summary>
    /// The dance with each dressed figure's joints scaled to its character (see the class): the pelvis's height by
    /// <see cref="Legs"/> and its path on the floor by the same from where it is at the first frame (as the preview puts
    /// the hips); the legs by <see cref="Legs"/> and everything above by <see cref="Upper"/>, about the pelvis. A figure
    /// whose character cannot be read is left as it is (the preview draws it as the clip's figure then).
    /// <paramref name="folder"/> is the Shosa file's folder, which the model paths are relative to.
    /// </summary>
    public static Dance Dress(Dance dance, string? folder)
    {
        int pelvis = dance.JointIndex("pelvis"), head = dance.JointIndex("head");
        if (dance.ClipJson is not { } clip || pelvis < 0)
            return dance;
        var legJoint = dance.Joints.Select(IsLeg).ToArray();
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(clip);
        }
        catch (JsonException)
        {
            return dance;
        }
        double? clipHips = root?["hipsHeight"] is JsonValue hv && hv.TryGetValue(out double hh) ? hh : null;
        var models = new Dictionary<string, (string File, double? Height)>();
        if (root?["figures"] is JsonArray figures)
            foreach (var f in figures)
                if (f?["name"]?.GetValue<string>() is { } name && f["model"] is JsonValue mv && mv.TryGetValue(out string? model) && model is { Length: > 0 })
                    models.TryAdd(name, (model, f["modelHeight"] is JsonValue h && h.TryGetValue(out double height) ? height : null));
        if (models.Count == 0)
            return dance;

        var bodies = new Dictionary<string, CharacterBody?>();
        bool changed = false;
        var dressed = new List<DanceFigure>(dance.Figures.Count);
        foreach (var figure in dance.Figures)
        {
            if (!models.TryGetValue(figure.Name, out var m) || figure.Frames.Count == 0)
            {
                dressed.Add(figure);
                continue;
            }
            string path = Path.GetFullPath(Path.Combine(folder ?? Directory.GetCurrentDirectory(), m.File));
            if (!bodies.TryGetValue(path, out var body))
                bodies[path] = body = Read(path, out _);
            if (body is not { } b)
            {
                dressed.Add(figure);
                continue;
            }
            // The clip figure's pelvis to head, as long as it is ever (standing straight).
            double clipUpper = 0;
            if (head >= 0)
                for (int f = 0; f < figure.Frames.Count; f++)
                    clipUpper = Math.Max(clipUpper, (figure.Joint(f, head) - figure.Joint(f, pelvis)).Length);
            double legs = Legs(b, m.Height, clipHips), upper = Upper(b, m.Height, clipUpper);
            if (Math.Abs(legs - 1) < 1e-6 && Math.Abs(upper - 1) < 1e-6)
            {
                dressed.Add(figure);
                continue;
            }
            float x0 = figure.Frames[0][pelvis * 3], z0 = figure.Frames[0][pelvis * 3 + 2];
            var frames = new List<float[]>(figure.Frames.Count);
            foreach (var frame in figure.Frames)
            {
                double px = frame[pelvis * 3], py = frame[pelvis * 3 + 1], pz = frame[pelvis * 3 + 2];
                double qx = x0 + (px - x0) * legs, qy = py * legs, qz = z0 + (pz - z0) * legs;
                var r = new float[frame.Length];
                for (int j = 0; j * 3 + 2 < frame.Length; j++)
                {
                    double k = j < legJoint.Length && legJoint[j] ? legs : upper;
                    r[j * 3] = (float)(qx + (frame[j * 3] - px) * k);
                    r[j * 3 + 1] = (float)(qy + (frame[j * 3 + 1] - py) * k);
                    r[j * 3 + 2] = (float)(qz + (frame[j * 3 + 2] - pz) * k);
                }
                frames.Add(r);
            }
            dressed.Add(new DanceFigure(figure.Name, frames));
            changed = true;
        }
        return changed ? dance.WithFigures(dressed) : dance;
    }
}
