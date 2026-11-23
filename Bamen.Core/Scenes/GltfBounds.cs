using System.Text;
using System.Text.Json;
using Bamen.Core.Cameras;

namespace Bamen.Core.Scenes;

/// <summary>
/// The box round a glTF model (DESIGN.md 6.3): Core reads only the JSON of a .glb (or a .gltf) — each mesh's POSITION
/// min and max, through the transforms of the nodes above it — and not the triangles. Enough to hit, hide, frame and
/// draw a prop as a box; the preview draws the model itself.
/// </summary>
public static class GltfBounds
{
    /// <summary>The least and greatest corner of the model, in its own metres (y up), or why it cannot be read.</summary>
    public static (Vec3 Min, Vec3 Max)? Read(string path, out string? problem)
    {
        problem = null;
        try
        {
            byte[] bytes = File.ReadAllBytes(path);
            string json;
            if (bytes.Length >= 20 && BitConverter.ToUInt32(bytes, 0) == 0x46546C67)   // "glTF"
            {
                int length = BitConverter.ToInt32(bytes, 12);
                if (BitConverter.ToUInt32(bytes, 16) != 0x4E4F534A)   // "JSON"
                {
                    problem = "its first chunk is not JSON.";
                    return null;
                }
                json = Encoding.UTF8.GetString(bytes, 20, length);
            }
            else
            {
                json = Encoding.UTF8.GetString(bytes);
            }
            return FromJson(json, out problem);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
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
            var nodes = root.TryGetProperty("nodes", out var n) ? n.EnumerateArray().ToList() : [];
            var meshes = root.TryGetProperty("meshes", out var m) ? m.EnumerateArray().ToList() : [];
            var accessors = root.TryGetProperty("accessors", out var a) ? a.EnumerateArray().ToList() : [];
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

            var min = new Vec3(double.MaxValue, double.MaxValue, double.MaxValue);
            var max = new Vec3(double.MinValue, double.MinValue, double.MinValue);
            bool any = false;
            void Visit(int index, double[] parent, int depth)
            {
                if (index < 0 || index >= nodes.Count || depth > 64)
                    return;
                var node = nodes[index];
                var matrix = Multiply(parent, Local(node));
                if (node.TryGetProperty("mesh", out var meshIndex) && meshIndex.GetInt32() < meshes.Count
                    && meshes[meshIndex.GetInt32()].TryGetProperty("primitives", out var primitives))
                {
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
                if (node.TryGetProperty("children", out var children))
                    foreach (var child in children.EnumerateArray())
                        Visit(child.GetInt32(), matrix, depth + 1);
            }
            foreach (int r in roots)
                Visit(r, Identity(), 0);
            if (!any)
            {
                problem = "it has no mesh with POSITION min and max.";
                return null;
            }
            return (min, max);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException or ArgumentOutOfRangeException)
        {
            problem = ex.Message;
            return null;
        }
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

    private static Vec3 Transform(double[] m, double x, double y, double z) =>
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
