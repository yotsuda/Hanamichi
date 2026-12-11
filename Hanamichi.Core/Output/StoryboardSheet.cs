using System.Globalization;
using Hanamichi.Core.Cameras;
using Hanamichi.Core.Dances;
using Hanamichi.Core.Syntax;

namespace Hanamichi.Core.Output;

/// <summary>
/// What `hanamichi sheet` draws (DESIGN.md 1.6): a row for each shot, what was written for it on the
/// left, then the picture its camera takes at the first frame of the shot, the middle and the last.
/// A fixed camera that frames the whole of a movement shows it here: nothing it looks at leaves
/// the picture in any of the three. The dancers the shot looks at are drawn in colour (left limbs
/// blue, right red, as in Shosa's sheet), the others grey; the floor has a one-metre grid.
/// </summary>
public static class StoryboardSheet
{
    private const uint Ink = 0x30343A, LeftColor = 0x2F6FDF, RightColor = 0xD9482B, Faint = 0x9AA1AB, Other = 0xC2C7CF,
        FloorLine = 0xE6E9EE, Border = 0x30343A, Title = 0x7A4FBF;
    private const int PictureWidth = 384, PictureHeight = 216, InfoWidth = 260, PlanWidth = 216, Margin = 16, Gap = 10, Under = 26, Header = 40;
    private const int TextScale = 2, LineHeight = Canvas.GlyphHeight * TextScale + 4;
    private const double HeadRadius = 0.095;

    public static Canvas Render(HanamichiCompilation compilation) =>
        Render(compilation, compilation.Cameras.Select(c => (compilation, c, (string?)null)).ToList(), compilation.Bound.Title);

    /// <summary>
    /// Two files side by side, shot by shot (DESIGN.md 4.3, the comparison): for each shot number, the row of
    /// <paramref name="a"/> and under it the row of <paramref name="b"/>, each named by its tag. A shot only one
    /// of them has gets its row alone. The dance drawn is each file's own.
    /// </summary>
    public static Canvas Compare(HanamichiCompilation a, string tagA, HanamichiCompilation b, string tagB)
    {
        var rows = new List<(HanamichiCompilation, SolvedCamera, string?)>();
        var numbers = a.Cameras.Select(c => c.Shot.Number).Concat(b.Cameras.Select(c => c.Shot.Number)).Distinct().Order();
        foreach (int number in numbers)
        {
            if (a.Cameras.FirstOrDefault(c => c.Shot.Number == number) is { } ca)
                rows.Add((a, ca, tagA));
            if (b.Cameras.FirstOrDefault(c => c.Shot.Number == number) is { } cb)
                rows.Add((b, cb, tagB));
        }
        string title = $"{a.Bound.Title ?? tagA}  vs  {b.Bound.Title ?? tagB}";
        return Render(a, rows, title);
    }

    private static Canvas Render(HanamichiCompilation first, List<(HanamichiCompilation Compilation, SolvedCamera Camera, string? Tag)> rows, string? title)
    {
        int rowHeight = PictureHeight + Under + Gap;
        int width = Margin * 2 + InfoWidth + PlanWidth + Gap + 3 * PictureWidth + 2 * Gap;
        // The lines spoken in each shot (M3) go under its row, one a line.
        var spoken = rows.Select(r => Spoken(r.Compilation, r.Camera).ToList()).ToList();
        int height = Margin * 2 + Header + Math.Max(1, rows.Count) * rowHeight + spoken.Sum(s => s.Count) * SayHeight;
        var canvas = new Canvas(width, height);

        canvas.Text(Margin, Margin, string.IsNullOrEmpty(title) ? "(no title)" : title, 3, Title);
        if (rows.Count == 0 || first.Bound.Dance is null)
        {
            canvas.Text(Margin, Margin + Header, "no shot could be solved: run hanamichi check", TextScale, Faint);
            return canvas;
        }

        var views = new Dictionary<HanamichiCompilation, PlanView.View>();
        int top = Margin + Header;
        for (int row = 0; row < rows.Count; row++)
        {
            var (compilation, camera, tag) = rows[row];
            var dance = compilation.Bound.Dance!;
            int y = top;
            top += rowHeight + spoken[row].Count * SayHeight;
            for (int k = 0; k < spoken[row].Count; k++)
                canvas.Text(Margin + InfoWidth, y + PictureHeight + Under + k * SayHeight, Fit(spoken[row][k], (width - Margin * 2 - InfoWidth) / TextScale), TextScale, Ink);
            DrawInfo(canvas, compilation, camera, Margin, y, tag);
            // The plan from above (DESIGN.md 5.3): the dancers, the line of action and the camera; red when it crosses.
            if (!views.TryGetValue(compilation, out var view))
                views[compilation] = view = PlanView.View.Of(compilation);
            PlanView.DrawShot(canvas, compilation, view, camera, Margin + InfoWidth, y, PlanWidth, PictureHeight, names: false);
            var review = compilation.LineOf(camera);
            if (review.Status is not (Cameras.LineStatus.None or Cameras.LineStatus.Unrelated))
                canvas.Text(Margin + InfoWidth, y + PictureHeight + 6, Fit(PlanView.Describe(review), PlanWidth),
                    1, review.Status is Cameras.LineStatus.Crossed or Cameras.LineStatus.CrossedOnPurpose ? PlanView.ColorOf(review.Status) : Faint);
            int[] frames = [camera.FirstFrame, (camera.FirstFrame + camera.LastFrame) / 2, camera.LastFrame];
            for (int i = 0; i < 3; i++)
            {
                int x = Margin + InfoWidth + PlanWidth + Gap + i * (PictureWidth + Gap);
                DrawPicture(canvas, dance, compilation.Bound.Scene, camera, frames[i], x, y);
                double seconds = frames[i] / dance.Fps;
                string label = dance.InSeconds ? $"{N(seconds)} s" : $"beat {N(dance.BeatAt(seconds) + 1)}  {N(seconds)} s";
                canvas.Text(x, y + PictureHeight + 6, label, TextScale, Faint);
            }
        }
        return canvas;
    }

    private static string N(double value) => Math.Round(value, 2).ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>A spoken line's row under the pictures.</summary>
    private const int SayHeight = LineHeight + 2;

    /// <summary>
    /// The lines spoken while a shot plays, as the sheet writes them: who, when, and the words — or, for words the
    /// sheet's letters cannot draw (Japanese), how many characters (the words are in the file and in `hanamichi check`).
    /// </summary>
    private static IEnumerable<string> Spoken(HanamichiCompilation compilation, SolvedCamera camera)
    {
        var shot = camera.Shot;
        foreach (var say in compilation.Bound.Dialogue.Where(s => s.Start < shot.End - 1e-6 && s.End > shot.Start + 1e-6))
        {
            bool drawable = say.Text.All(ch => ch is >= ' ' and <= '~');
            yield return $"{say.Name} ({N(say.Start)}-{N(say.End)} s): " + (drawable ? $"\"{say.Text}\"" : $"[{say.Text.Length} characters, not drawn here]");
        }
    }

    private static string Fit(string text, int width)
    {
        int most = Math.Max(4, width / Canvas.GlyphAdvance);
        return text.Length <= most ? text : text[..(most - 2)] + "..";
    }

    private static void DrawInfo(Canvas canvas, HanamichiCompilation compilation, SolvedCamera camera, int x, int y, string? tag)
    {
        var shot = camera.Shot;
        string written = shot.Syntax.Time is { } time ? compilation.Tree.Text.Substring(time.Span.Start, time.Span.Length) : "";
        canvas.Text(x, y, $"shot {shot.Number}", 3, Ink);
        if (tag is not null)
            canvas.Text(x + Canvas.TextWidth($"shot {shot.Number} ", 3), y + Canvas.GlyphHeight, tag, TextScale, Title);
        int line = y + Canvas.GlyphHeight * 3 + 8;
        var lines = new List<string>();
        if (shot.At is { } at)
        {
            lines.Add((shot.Size is { } size ? Words.Of(size) + " " : "") + FormattableString.Invariant($"at {N(at.X)} {N(at.Y)} {N(at.Z)}"));
        }
        else
        {
            lines.Add(shot.Size is { } size ? $"{Words.Of(size)} {Words.Of(shot.Angle)}" : Words.Of(shot.Angle));
            lines.Add(camera.Over is { } over ? $"over {over}" : $"from {Words.Of(shot.Side)}");
        }
        lines.Add(written);
        lines.Add($"{N(shot.Start)}-{N(shot.End)} s");
        lines.AddRange(Wrap("look " + string.Join(" ", shot.Look), InfoWidth - 12));
        if (shot.Move is { } move)
            lines.Add("  " + Words.Of(move));
        string Lens(CameraPose pose) => $"{N(pose.FocalLength)} mm, {N((pose.Aim - pose.Position).Length)} m";
        lines.Add(camera.Moves && Math.Abs(camera.Start.FocalLength - camera.End.FocalLength) > 0.05 ? $"{N(camera.Start.FocalLength)}-{N(camera.End.FocalLength)} mm" : Lens(camera.Start));
        foreach (string text in lines)
        {
            if (line + LineHeight > y + PictureHeight + Under)
                break;
            canvas.Text(x, line, text, TextScale, text.StartsWith("look ") || text.StartsWith("  ") ? Ink : Faint);
            line += LineHeight;
        }
    }

    private static IEnumerable<string> Wrap(string text, int width)
    {
        int most = Math.Max(4, width / (Canvas.GlyphAdvance * TextScale));
        string current = "";
        foreach (string word in text.Split(' '))
        {
            if (current.Length > 0 && current.Length + 1 + word.Length > most)
            {
                yield return current;
                current = "  " + word;
            }
            else
            {
                current = current.Length == 0 ? word : current + " " + word;
            }
        }
        if (current.Length > 0)
            yield return current;
    }

    /// <summary>
    /// One picture of a shot at a frame, as the sheet draws it, at any size (M4: the first frame beside each shot's guides).
    /// The width keeps the camera's field of view across; another shape than 16:9 shows more or less above and below.
    /// </summary>
    public static Canvas Still(HanamichiCompilation compilation, SolvedCamera camera, int frame, int width, int height)
    {
        var canvas = new Canvas(width, height);
        if (compilation.Bound.Dance is { } dance)
            DrawPicture(canvas, dance, compilation.Bound.Scene, camera, frame, 0, 0, width, height, border: false);
        return canvas;
    }

    private static void DrawPicture(Canvas canvas, Dance dance, Scenes.Scene set, SolvedCamera solved, int frame, int left, int top,
        int width = PictureWidth, int height = PictureHeight, bool border = true)
    {
        var camera = solved.PoseAt(frame);
        var looked = solved.Shot.Look.Select(t => t.Figure).ToHashSet();
        canvas.Clip = (left, top, width, height);
        double perMetre = camera.FocalLength / (SolvedCamera.SensorWidth / 2) * width / 2;   // pixels a metre is, one metre away
        (double X, double Y, double Depth) At(Vec3 p)
        {
            var (x, y, depth) = GuideRender.Project(camera, p, width, height);
            return (left + x, top + y, depth);
        }

        // The floor: a one-metre grid about the dancers (inside the room, when there is one), each line cut where it
        // passes behind the camera.
        double xLow = -10, xHigh = 10, zLow = -10, zHigh = 10;
        if (set.Room is { } room)
            (xLow, xHigh, zLow, zHigh) = (-room.Width / 2, room.Width / 2, -room.Depth / 2, room.Depth / 2);
        for (int k = (int)Math.Ceiling(xLow); k <= (int)Math.Floor(xHigh); k++)
            FloorSegment(canvas, camera, new Vec3(k, 0, zLow), new Vec3(k, 0, zHigh), At);
        for (int k = (int)Math.Ceiling(zLow); k <= (int)Math.Floor(zHigh); k++)
            FloorSegment(canvas, camera, new Vec3(xLow, 0, k), new Vec3(xHigh, 0, k), At);

        // The set (M3): grey faces in the depth buffer; the dancers drawn after show only where nothing is nearer.
        SetDrawing.Draw(canvas, camera, set, dance, frame, At);

        // Far things first, so that the near ones are drawn over them: every bone and head of every dancer.
        var items = new List<(double Depth, Action Draw)>();
        int head = dance.JointIndex("head"), nose = dance.JointIndex("nose");
        foreach (var figure in dance.Figures)
        {
            bool shown = looked.Contains(figure.Name);
            foreach (var bone in dance.Bones)
            {
                var a = At(figure.Joint(frame, bone.A));
                var b = At(figure.Joint(frame, bone.B));
                if (a.Depth < 0.1 || b.Depth < 0.1)
                    continue;
                uint color = !shown ? Other : bone.Side == 'l' ? LeftColor : bone.Side == 'r' ? RightColor : Ink;
                double thickness = Math.Max(1.5, 0.045 * perMetre / ((a.Depth + b.Depth) / 2));
                items.Add(((a.Depth + b.Depth) / 2, () => canvas.Line(a.X, a.Y, b.X, b.Y, thickness, color)));
            }
            if (dance.Bones.Count == 0)
            {
                for (int j = 0; j < dance.Joints.Count; j++)
                {
                    var p = At(figure.Joint(frame, j));
                    if (p.Depth >= 0.1)
                        items.Add((p.Depth, () => canvas.Disc(p.X, p.Y, Math.Max(1.5, 0.04 * perMetre / p.Depth), shown ? Ink : Other)));
                }
            }
            if (head >= 0)
            {
                var h = At(figure.Joint(frame, head));
                if (h.Depth >= 0.1)
                {
                    double radius = HeadRadius * perMetre / h.Depth;
                    var n = nose >= 0 ? At(figure.Joint(frame, nose)) : h;
                    uint ink = shown ? Ink : Other;
                    string name = figure.Name;
                    items.Add((h.Depth - 0.01, () =>
                    {
                        canvas.Disc(h.X, h.Y, radius, 0xFFFFFF);
                        canvas.Ring(h.X, h.Y, radius, Math.Max(1.2, radius * 0.15), ink);
                        if (n.Depth >= 0.1)
                            canvas.Line(n.X, n.Y, h.X + (n.X - h.X) * 1.7, h.Y + (n.Y - h.Y) * 1.7, Math.Max(1.5, radius * 0.18), ink);
                        canvas.Text((int)(h.X - Canvas.TextWidth(name, 1) / 2.0), (int)(h.Y - radius - 12), name, 1, shown ? Faint : Other);
                    }));
                }
            }
        }
        foreach (var (depth, draw) in items.OrderByDescending(i => i.Depth))
        {
            canvas.Depth = depth;
            draw();
        }
        canvas.DropDepth();

        canvas.Clip = null;
        if (!border)
            return;
        canvas.Rect(left, top, width, 1, Border);
        canvas.Rect(left, top + height - 1, width, 1, Border);
        canvas.Rect(left, top, 1, height, Border);
        canvas.Rect(left + width - 1, top, 1, height, Border);
    }

    private static void FloorSegment(Canvas canvas, CameraPose camera, Vec3 from, Vec3 to, Func<Vec3, (double X, double Y, double Depth)> at)
    {
        const double near = 0.2;
        double d0 = (from - camera.Position).Dot(camera.Forward), d1 = (to - camera.Position).Dot(camera.Forward);
        if (d0 < near && d1 < near)
            return;
        if (d0 < near)
            from += (to - from) * ((near - d0) / (d1 - d0));
        else if (d1 < near)
            to = from + (to - from) * ((near - d0) / (d1 - d0));
        var a = at(from);
        var b = at(to);
        canvas.Line(a.X, a.Y, b.X, b.Y, 1, FloorLine);
    }
}
