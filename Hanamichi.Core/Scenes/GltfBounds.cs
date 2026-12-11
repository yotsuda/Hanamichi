using System.Text;
using System.Text.Json;
using Hanamichi.Core.Cameras;

namespace Hanamichi.Core.Scenes;

/// <summary>
/// The box round a glTF model (DESIGN.md 6.3): Core reads only the JSON of a .glb (or a .gltf) — each mesh's POSITION
/// min and max, through the transforms of the nodes above it — and not the triangles. Enough to hit, hide, frame and
/// draw a prop as a box; the preview draws the model itself.
/// </summary>
public static class GltfBounds
{
    /// <summary>The least and greatest corner of the model, in its own metres (y up), or why it cannot be read.</summary>
    public static (Vec3 Min, Vec3 Max)? Read(string path, out string? problem) =>
        ReadJson(path, out problem) is { } json ? FromJson(json, out problem) : null;

    /// <summary>
    /// The JSON of a .glb (its first chunk; the binary after it is not read: a character's file is tens of megabytes)
    /// or of a .gltf, or null and why.
    /// </summary>
    internal static string? ReadJson(string path, out string? problem)
    {
        problem = null;
        try
        {
            using var stream = File.OpenRead(path);
            var header = new byte[20];
            int got = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
            if (got >= 20 && BitConverter.ToUInt32(header, 0) == 0x46546C67)   // "glTF"
            {
                int length = BitConverter.ToInt32(header, 12);
                if (BitConverter.ToUInt32(header, 16) != 0x4E4F534A)   // "JSON"
                {
                    problem = "its first chunk is not JSON.";
                    return null;
                }
                if (length <= 0 || length > stream.Length - 20)
                {
                    problem = "its JSON chunk is cut short.";
                    return null;
                }
                var chunk = new byte[length];
                stream.ReadExactly(chunk);
                return Encoding.UTF8.GetString(chunk);
            }
            stream.Position = 0;
            using var reader = new StreamReader(stream, Encoding.UTF8);
            return reader.ReadToEnd();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or EndOfStreamException)
        {
            problem = ex.Message;
            return null;
        }
    }

    public static (Vec3 Min, Vec3 Max)? FromJson(string json, out string? problem)
    {
        problem = null;
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var bounds = BoundsOf(root);
            if (bounds is null)
                problem = "it has no mesh with POSITION min and max.";
            return bounds;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException or ArgumentOutOfRangeException)
        {
            problem = ex.Message;
            return null;
        }
    }

    /// <summary>The box round every mesh of the scene, at rest, or null when no mesh has POSITION min and max.</summary>
    internal static (Vec3 Min, Vec3 Max)? BoundsOf(JsonElement root)
    {
        var nodes = root.TryGetProperty("nodes", out var n) ? n.EnumerateArray().ToList() : [];
        var meshes = root.TryGetProperty("meshes", out var m) ? m.EnumerateArray().ToList() : [];
        var accessors = root.TryGetProperty("accessors", out var a) ? a.EnumerateArray().ToList() : [];
        var world = WorldMatrices(root);
        var min = new Vec3(double.MaxValue, double.MaxValue, double.MaxValue);
        var max = new Vec3(double.MinValue, double.MinValue, double.MinValue);
        bool any = false;
        for (int index = 0; index < nodes.Count; index++)
        {
            var node = nodes[index];
            if (world[index] is not { } matrix || !node.TryGetProperty("mesh", out var meshIndex) || meshIndex.GetInt32() >= meshes.Count
                || !meshes[meshIndex.GetInt32()].TryGetProperty("primitives", out var primitives))
                continue;
            foreach (var primitive in primitives.EnumerateArray())
            {
                if (!primitive.TryGetProperty("attributes", out var attributes) || !attributes.TryGetProperty("POSITION", out var position))
                    continue;
                var accessor = accessors[position.GetInt32()];
                if (!accessor.TryGetProperty("min", out var lo) || !accessor.TryGetProperty("max", out var hi))
                    continue;
                double[] l = lo.EnumerateArray().Select(v => v.GetDouble()).ToArray(), h = hi.EnumerateArray().Select(v => v.GetDouble()).ToArray();
                foreach (double x in new[] { l[0], h[0] })
                    foreach (double y in new[] { l[1], h[1] })
                        foreach (double z in new[] { l[2], h[2] })
                        {
                            var p = Transform(matrix, x, y, z);
                            min = new Vec3(Math.Min(min.X, p.X), Math.Min(min.Y, p.Y), Math.Min(min.Z, p.Z));
                            max = new Vec3(Math.Max(max.X, p.X), Math.Max(max.Y, p.Y), Math.Max(max.Z, p.Z));
                            any = true;
                        }
            }
        }
        return any ? (min, max) : null;
    }

    /// <summary>
    /// Every node's transform to the scene (null for a node not in the scene shown): the scene's roots and what hangs from
    /// them, or every node no other holds when the file names no scene.
    /// </summary>
    internal static double[]?[] WorldMatrices(JsonElement root)
    {
        var nodes = root.TryGetProperty("nodes", out var n) ? n.EnumerateArray().ToList() : [];
        List<int> roots;
        if (root.TryGetProperty("scenes", out var scenes) && scenes.GetArrayLength() > 0)
        {
            int scene = root.TryGetProperty("scene", out var s) ? s.GetInt32() : 0;
            roots = scenes[scene].TryGetProperty("nodes", out var rn) ? rn.EnumerateArray().Select(x => x.GetInt32()).ToList() : [];
        }
        else
        {
            var children = nodes.SelectMany(x => x.TryGetProperty("children", out var c) ? c.EnumerateArray().Select(y => y.GetInt32()) : []).ToHashSet();
            roots = Enumerable.Range(0, nodes.Count).Where(i => !children.Contains(i)).ToList();
        }
        var world = new double[]?[nodes.Count];
        void Visit(int index, double[] parent, int depth)
        {
            if (index < 0 || index >= nodes.Count || depth > 64 || world[index] is not null)
                return;
            var matrix = Multiply(parent, Local(nodes[index]));
            world[index] = matrix;
            if (nodes[index].TryGetProperty("children", out var children))
                foreach (var child in children.EnumerateArray())
                    Visit(child.GetInt32(), matrix, depth + 1);
        }
        foreach (int r in roots)
            Visit(r, Identity(), 0);
        return world;
    }

    // Matrices are column-major, as glTF writes them: element (row r, column c) is at [c * 4 + r].
    private static double[] Identity() => [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1];

    private static double[] Multiply(double[] a, double[] b)
    {
        var m = new double[16];
        for (int c = 0; c < 4; c++)
            for (int r = 0; r < 4; r++)
            {
                double sum = 0;
                for (int k = 0; k < 4; k++)
                    sum += a[k * 4 + r] * b[c * 4 + k];
                m[c * 4 + r] = sum;
            }
        return m;
    }

    internal static Vec3 Transform(double[] m, double x, double y, double z) =>
        new(m[0] * x + m[4] * y + m[8] * z + m[12], m[1] * x + m[5] * y + m[9] * z + m[13], m[2] * x + m[6] * y + m[10] * z + m[14]);

    private static double[] Local(JsonElement node)
    {
        if (node.TryGetProperty("matrix", out var matrix))
            return matrix.EnumerateArray().Select(v => v.GetDouble()).ToArray();
        double[] t = node.TryGetProperty("translation", out var tr) ? tr.EnumerateArray().Select(v => v.GetDouble()).ToArray() : [0, 0, 0];
        double[] q = node.TryGetProperty("rotation", out var ro) ? ro.EnumerateArray().Select(v => v.GetDouble()).ToArray() : [0, 0, 0, 1];
        double[] s = node.TryGetProperty("scale", out var sc) ? sc.EnumerateArray().Select(v => v.GetDouble()).ToArray() : [1, 1, 1];
        double x = q[0], y = q[1], z = q[2], w = q[3];
        // The rotation's columns, each scaled.
        return
        [
            (1 - 2 * (y * y + z * z)) * s[0], 2 * (x * y + z * w) * s[0], 2 * (x * z - y * w) * s[0], 0,
            2 * (x * y - z * w) * s[1], (1 - 2 * (x * x + z * z)) * s[1], 2 * (y * z + x * w) * s[1], 0,
            2 * (x * z + y * w) * s[2], 2 * (y * z - x * w) * s[2], (1 - 2 * (x * x + y * y)) * s[2], 0,
            t[0], t[1], t[2], 1,
        ];
    }
}
