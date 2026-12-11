<#
.SYNOPSIS
  Makes the sample's own assets (DESIGN.md 6.3, 1.9: made here, so that nothing in samples\ belongs to anyone else):
  samples\letter.glb (an envelope), samples\lamp.glb (a table lamp), samples\dusk.png (a 360° backdrop of a town at
  dusk, equirectangular) and samples\stage\screen.png (white light for the stage's screen, M5). The same files every time.
.EXAMPLE
  tools\make-sample-assets.ps1
#>
param([string]$Out = (Join-Path $PSScriptRoot '..\samples'))

$ErrorActionPreference = 'Stop'

if (-not ('HanamichiSampleAssets' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

public static class HanamichiSampleAssets
{
    // ---- glTF: boxes, each its own mesh and colour, in one .glb.
    public sealed class Part
    {
        public double X, Y, Z, W, H, D;      // the middle and the size, in metres
        public double[] Color;               // base colour, linear RGBA
    }

    public static void WriteGlb(string path, IList<Part> parts)
    {
        var bin = new MemoryStream();
        var accessors = new List<string>();
        var views = new List<string>();
        var meshes = new List<string>();
        var materials = new List<string>();
        var nodes = new List<string>();
        foreach (var part in parts)
        {
            double hx = part.W / 2, hy = part.H / 2, hz = part.D / 2;
            var positions = new List<float>();
            var normals = new List<float>();
            var indices = new List<ushort>();
            // Six faces, four corners each, outward normals.
            double[][] faceNormals = { new double[] { 1, 0, 0 }, new double[] { -1, 0, 0 }, new double[] { 0, 1, 0 }, new double[] { 0, -1, 0 }, new double[] { 0, 0, 1 }, new double[] { 0, 0, -1 } };
            foreach (var n in faceNormals)
            {
                // Two axes across the face, so that (u, v, n) turns the right way (counter-clockwise from outside).
                double[] u = n[0] != 0 ? new double[] { 0, 1, 0 } : n[1] != 0 ? new double[] { 0, 0, 1 } : new double[] { 1, 0, 0 };
                double[] v = { n[1] * u[2] - n[2] * u[1], n[2] * u[0] - n[0] * u[2], n[0] * u[1] - n[1] * u[0] };
                int start = positions.Count / 3;
                foreach (var (su, sv) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
                {
                    double px = n[0] * hx + su * u[0] * hx + sv * v[0] * hx;
                    double py = n[1] * hy + su * u[1] * hy + sv * v[1] * hy;
                    double pz = n[2] * hz + su * u[2] * hz + sv * v[2] * hz;
                    positions.AddRange(new[] { (float)(part.X + px), (float)(part.Y + py), (float)(part.Z + pz) });
                    normals.AddRange(new[] { (float)n[0], (float)n[1], (float)n[2] });
                }
                indices.AddRange(new[] { (ushort)start, (ushort)(start + 1), (ushort)(start + 2), (ushort)start, (ushort)(start + 2), (ushort)(start + 3) });
            }
            float minX = float.MaxValue, minY = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue, maxZ = float.MinValue;
            for (int i = 0; i < positions.Count; i += 3)
            {
                minX = Math.Min(minX, positions[i]); maxX = Math.Max(maxX, positions[i]);
                minY = Math.Min(minY, positions[i + 1]); maxY = Math.Max(maxY, positions[i + 1]);
                minZ = Math.Min(minZ, positions[i + 2]); maxZ = Math.Max(maxZ, positions[i + 2]);
            }
            int View(byte[] bytes, int target)
            {
                while (bin.Length % 4 != 0) bin.WriteByte(0);
                long offset = bin.Length;
                bin.Write(bytes, 0, bytes.Length);
                views.Add($"{{\"buffer\":0,\"byteOffset\":{offset},\"byteLength\":{bytes.Length},\"target\":{target}}}");
                return views.Count - 1;
            }
            byte[] Floats(List<float> values) { var b = new byte[values.Count * 4]; Buffer.BlockCopy(values.ToArray(), 0, b, 0, b.Length); return b; }
            byte[] Shorts(List<ushort> values) { var b = new byte[values.Count * 2]; Buffer.BlockCopy(values.ToArray(), 0, b, 0, b.Length); return b; }
            string F(float f) => f.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            int pv = View(Floats(positions), 34962), nv = View(Floats(normals), 34962), iv = View(Shorts(indices), 34963);
            accessors.Add($"{{\"bufferView\":{pv},\"componentType\":5126,\"count\":{positions.Count / 3},\"type\":\"VEC3\",\"min\":[{F(minX)},{F(minY)},{F(minZ)}],\"max\":[{F(maxX)},{F(maxY)},{F(maxZ)}]}}");
            accessors.Add($"{{\"bufferView\":{nv},\"componentType\":5126,\"count\":{normals.Count / 3},\"type\":\"VEC3\"}}");
            accessors.Add($"{{\"bufferView\":{iv},\"componentType\":5123,\"count\":{indices.Count},\"type\":\"SCALAR\"}}");
            int a = accessors.Count - 3;
            var c = part.Color;
            string G(double d) => d.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            materials.Add($"{{\"pbrMetallicRoughness\":{{\"baseColorFactor\":[{G(c[0])},{G(c[1])},{G(c[2])},{G(c[3])}],\"metallicFactor\":0,\"roughnessFactor\":0.8}}}}");
            meshes.Add($"{{\"primitives\":[{{\"attributes\":{{\"POSITION\":{a},\"NORMAL\":{a + 1}}},\"indices\":{a + 2},\"material\":{materials.Count - 1}}}]}}");
            nodes.Add($"{{\"mesh\":{meshes.Count - 1}}}");
        }
        while (bin.Length % 4 != 0) bin.WriteByte(0);
        var roots = new List<string>();
        for (int i = 0; i < nodes.Count; i++) roots.Add(i.ToString());
        string json = "{\"asset\":{\"version\":\"2.0\",\"generator\":\"Hanamichi tools/make-sample-assets.ps1\"},\"scene\":0,"
            + $"\"scenes\":[{{\"nodes\":[{string.Join(",", roots)}]}}],\"nodes\":[{string.Join(",", nodes)}],\"meshes\":[{string.Join(",", meshes)}],"
            + $"\"materials\":[{string.Join(",", materials)}],\"accessors\":[{string.Join(",", accessors)}],\"bufferViews\":[{string.Join(",", views)}],"
            + $"\"buffers\":[{{\"byteLength\":{bin.Length}}}]}}";
        var jsonBytes = Encoding.UTF8.GetBytes(json);
        int jsonLength = (jsonBytes.Length + 3) / 4 * 4;
        using var file = File.Create(path);
        using var w = new BinaryWriter(file);
        w.Write(0x46546C67u); w.Write(2u); w.Write((uint)(12 + 8 + jsonLength + 8 + bin.Length));
        w.Write((uint)jsonLength); w.Write(0x4E4F534Au); w.Write(jsonBytes);
        for (int i = jsonBytes.Length; i < jsonLength; i++) w.Write((byte)0x20);
        w.Write((uint)bin.Length); w.Write(0x004E4942u); w.Write(bin.ToArray());
    }

    // ---- The backdrop: a town at dusk, all round, equirectangular (x is the heading, y the height above the horizon).
    public static void WriteDusk(string path, int width, int height)
    {
        var rgb = new byte[width * height * 3];
        var random = new Random(23);
        // The skyline: buildings of random widths and heights all round (in heading, 0..1).
        var skyline = new double[width];
        int x = 0;
        while (x < width)
        {
            int w = random.Next(width / 160, width / 40);
            double h = 0.015 + random.NextDouble() * random.NextDouble() * 0.09;
            for (int k = x; k < Math.Min(width, x + w); k++) skyline[k] = h;
            x += w;
        }
        var windows = new HashSet<long>();
        for (int i = 0; i < width * 3; i++) windows.Add(((long)random.Next(width) << 20) | (long)random.Next(height / 2, height / 2 + height / 10));
        double sunHeading = 0.5, sunHeight = 0.02;   // the sun just down, behind the town, opposite the start of the picture
        for (int py = 0; py < height; py++)
        {
            double elevation = 0.5 - (py + 0.5) / height;   // +0.5 straight up, -0.5 straight down; 0 the horizon
            for (int px = 0; px < width; px++)
            {
                double heading = (px + 0.5) / width;
                double r, g, b;
                if (elevation > 0)
                {
                    // The sky: deep blue high up, through violet, to orange at the horizon.
                    double t = Math.Pow(Math.Min(1, elevation / 0.5), 0.45);
                    r = Lerp(1.00, 0.10, t); g = Lerp(0.55, 0.13, t); b = Lerp(0.30, 0.35, t);
                    double dh = Math.Abs(heading - sunHeading); dh = Math.Min(dh, 1 - dh);
                    double glow = Math.Exp(-(dh * dh) / 0.004 - (elevation - sunHeight) * (elevation - sunHeight) / 0.006);
                    r += 0.5 * glow; g += 0.3 * glow; b += 0.05 * glow;
                    if (elevation < skyline[px])
                    {
                        // A building against the sky, some windows lit.
                        bool lit = windows.Contains(((long)px << 20) | (long)py) || windows.Contains(((long)(px ^ 1) << 20) | (long)py);
                        (r, g, b) = lit ? (1.0, 0.82, 0.45) : (0.07, 0.06, 0.10);
                    }
                }
                else
                {
                    // The ground: dark, a little warm toward the horizon.
                    double t = Math.Min(1, -elevation / 0.15);
                    r = Lerp(0.16, 0.05, t); g = Lerp(0.11, 0.05, t); b = Lerp(0.12, 0.07, t);
                }
                int i = (py * width + px) * 3;
                rgb[i] = Byte(r); rgb[i + 1] = Byte(g); rgb[i + 2] = Byte(b);
            }
        }
        WritePng(path, width, height, rgb);
    }

    // ---- The stage's screen (M5): white light on black, for the cues to colour (the screen is its colour times this).
    // A soft glow in the middle, rays from below it, rings round it, and soft dots, as an LED wall at a concert shows.
    public static void WriteScreen(string path, int width, int height)
    {
        var rgb = new byte[width * height * 3];
        var random = new Random(5);
        var dots = new List<(double X, double Y, double R, double A)>();
        for (int i = 0; i < 70; i++)
            dots.Add((random.NextDouble(), random.NextDouble(), 0.004 + random.NextDouble() * random.NextDouble() * 0.03, 0.15 + 0.5 * random.NextDouble()));
        double cx = 0.5, cy = 0.62, aspect = (double)width / height;
        for (int py = 0; py < height; py++)
        {
            for (int px = 0; px < width; px++)
            {
                double u = (px + 0.5) / width, v = (py + 0.5) / height;
                double dx = (u - cx) * aspect, dy = v - cy, r = Math.Sqrt(dx * dx + dy * dy);
                double angle = Math.Atan2(dy, dx);
                double glow = 0.85 * Math.Exp(-r * r / 0.05);
                double rays = 0.22 * Math.Pow(0.5 + 0.5 * Math.Cos(angle * 18), 6) * Math.Exp(-r / 0.9) * Math.Min(1, r / 0.08);
                double rings = 0.12 * Math.Pow(0.5 + 0.5 * Math.Cos(r * 48), 12) * Math.Exp(-r / 0.6);
                double light = 0.02 + glow + rays + rings;
                foreach (var d in dots)
                {
                    double ex = (u - d.X) * aspect, ey = v - d.Y, e = Math.Sqrt(ex * ex + ey * ey);
                    if (e < d.R * 1.6)
                        light += d.A * Math.Clamp((d.R * 1.6 - e) / (d.R * 0.6), 0, 1);
                }
                byte b = Byte(light);
                int i = (py * width + px) * 3;
                rgb[i] = b; rgb[i + 1] = b; rgb[i + 2] = b;
            }
        }
        WritePng(path, width, height, rgb);
    }

    static double Lerp(double a, double b, double t) => a + (b - a) * t;
    static byte Byte(double v) => (byte)Math.Round(255 * Math.Clamp(v, 0, 1));

    static void WritePng(string path, int width, int height, byte[] rgb)
    {
        using var file = File.Create(path);
        file.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        var header = new byte[13];
        Int(header, 0, width); Int(header, 4, height); header[8] = 8; header[9] = 2;
        Chunk(file, "IHDR", header);
        var compressed = new MemoryStream();
        using (var z = new ZLibStream(compressed, CompressionLevel.Optimal, true))
            for (int y = 0; y < height; y++) { z.WriteByte(0); z.Write(rgb, y * width * 3, width * 3); }
        Chunk(file, "IDAT", compressed.ToArray());
        Chunk(file, "IEND", new byte[0]);
    }

    static void Int(byte[] b, int o, int v) { b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v; }

    static void Chunk(Stream s, string type, byte[] data)
    {
        var length = new byte[4]; Int(length, 0, data.Length); s.Write(length);
        var t = Encoding.ASCII.GetBytes(type); s.Write(t); s.Write(data);
        uint crc = 0xFFFFFFFF;
        foreach (byte x in t) crc = Crc(crc, x);
        foreach (byte x in data) crc = Crc(crc, x);
        var c = new byte[4]; Int(c, 0, (int)(crc ^ 0xFFFFFFFF)); s.Write(c);
    }

    static uint Crc(uint crc, byte b)
    {
        crc ^= b;
        for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? 0xEDB88320 ^ (crc >> 1) : crc >> 1;
        return crc;
    }
}
'@
}

function New-SamplePart([double]$x, [double]$y, [double]$z, [double]$w, [double]$h, [double]$d, [double[]]$color) {
    $p = [HanamichiSampleAssets+Part]::new()
    $p.X = $x; $p.Y = $y; $p.Z = $z; $p.W = $w; $p.H = $h; $p.D = $d; $p.Color = $color
    $p
}

$Out = [IO.Path]::GetFullPath($Out)
# An envelope, 22 x 11 cm, upright, its face toward +z (its front); a darker flap on the face.
$letter = [Collections.Generic.List[HanamichiSampleAssets+Part]]::new()
$letter.Add((New-SamplePart 0 0 0 0.22 0.11 0.004 @(0.93, 0.89, 0.80, 1)))
$letter.Add((New-SamplePart 0 0.035 0.0025 0.21 0.035 0.001 @(0.80, 0.72, 0.58, 1)))
[HanamichiSampleAssets]::WriteGlb((Join-Path $Out 'letter.glb'), $letter)
# A table lamp: a base, a stem and a shade, 45 cm tall, standing on y = 0.
$lamp = [Collections.Generic.List[HanamichiSampleAssets+Part]]::new()
$lamp.Add((New-SamplePart 0 0.015 0 0.16 0.03 0.16 @(0.15, 0.14, 0.13, 1)))
$lamp.Add((New-SamplePart 0 0.2 0 0.025 0.34 0.025 @(0.55, 0.45, 0.30, 1)))
$lamp.Add((New-SamplePart 0 0.37 0 0.24 0.16 0.24 @(0.98, 0.86, 0.55, 1)))
[HanamichiSampleAssets]::WriteGlb((Join-Path $Out 'lamp.glb'), $lamp)
[HanamichiSampleAssets]::WriteDusk((Join-Path $Out 'dusk.png'), 2048, 1024)
New-Item -ItemType Directory -Force (Join-Path $Out 'stage') | Out-Null
[HanamichiSampleAssets]::WriteScreen((Join-Path $Out 'stage\screen.png'), 1280, 720)
Get-ChildItem (Join-Path $Out 'letter.glb'), (Join-Path $Out 'lamp.glb'), (Join-Path $Out 'dusk.png'), (Join-Path $Out 'stage\screen.png') | ForEach-Object { "$($_.Name)  $($_.Length) bytes" }
