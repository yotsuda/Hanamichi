using Hanamichi.Core;
using Hanamichi.Core.Dances;
using Hanamichi.Core.Output;

const string Usage = """
    hanamichi — camera and cuts in text, for a moving storyboard (prototype, M5)

      hanamichi check FILE            diagnostics, then the dance and what each shot came to:
                                  when it plays (seconds and beats), size, angle, side, what it
                                  looks at, and where its camera stands
      hanamichi cameras FILE [-o F]   every shot's solved camera as JSON (to the output, or to F)
      hanamichi sheet FILE [-o F] [--against OTHER]
                                  the storyboard sheet: each shot at its first, middle and last
                                  frame through its camera, as PNG (FILE with .png, or F).
                                  --against: OTHER's shots under FILE's, paired by shot number
      hanamichi plan FILE [-o F]      the plan from above, as PNG (FILE with .plan.png, or F): all the
                                  shots, then each shot's dancers, line of action and camera
      hanamichi preview FILE [--stdin] [-o F]
                                  what the VS Code preview draws, as one JSON: the dance's clip,
                                  every shot's time, line and camera, and the diagnostics.
                                  --stdin: the text from the input (unsaved), FILE for its folder
      hanamichi guides FILE [-o DIR] [--size 832x480] [--fps 16] [--shot N]
                                  guides for a video model (M4): for each shot a folder shotNN
                                  with depth, pose (OpenPose), lines and mask as numbered PNGs
                                  (and MP4s when ffmpeg is on the PATH), first.png, prompt.json
                                  (the words: camera, describe, style); guides.json, and the
                                  edit as FILE.otio. DIR is FILE with .guides when not given.
                                  --shot: only that shot (again for more)
      hanamichi otio FILE [-o F] [--fps 16] [--media DIR]
                                  the edit as OpenTimelineIO: a clip for each shot. Its media is
                                  DIR\shotNN.mp4 (a generated video), or else the depth guide
      hanamichi cues FILE [-o F]      the stage's lights (M5) as JSON: every fixture's level, colour,
                                  pan, tilt and zoom at every frame, and the cues
      hanamichi grammar [-o F]        the whole language in one text, for an AI that will write it
                                  (to the output, or to F)

    The `dance` line names a Shosa file; hanamichi reads it with `shosa clip`. shosa is found in
    HANAMICHI_SHOSA, then the PATH, then the Shosa extension for VS Code.
    """;

// The language for an agent: docs/GRAMMAR_FOR_LLM.md, carried inside the program (Hanamichi.Cli.csproj), so that
// whoever has only the installed extension can read it too.
if (args is ["grammar", ..])
{
    if (args.Length is not (1 or 3) || args.Length == 3 && args[1] is not ("-o" or "--output"))
    {
        Console.Error.WriteLine("hanamichi: grammar takes only -o F");
        return 2;
    }
    using var stream = typeof(Program).Assembly.GetManifestResourceStream("GRAMMAR_FOR_LLM.md")!;
    string grammar = new StreamReader(stream, System.Text.Encoding.UTF8).ReadToEnd();
    if (args.Length == 3)
        File.WriteAllText(args[2], grammar, new System.Text.UTF8Encoding(false));
    else
    {
        Console.OutputEncoding = new System.Text.UTF8Encoding(false);
        Console.Write(grammar);
    }
    return 0;
}

if (args.Length < 2 || args[0] is "-h" or "--help")
{
    Console.WriteLine(Usage);
    return args.Length == 0 ? 1 : 0;
}

string command = args[0], path = args[1];
string? output = null, against = null, media = null;
bool fromInput = false;
int guideWidth = 832, guideHeight = 480;
double guideFps = 16;
var onlyShots = new List<int>();
for (int i = 2; i < args.Length; i++)
{
    if (args[i] is "-o" or "--output" && i + 1 < args.Length)
    {
        output = args[++i];
    }
    else if (args[i] == "--against" && command == "sheet" && i + 1 < args.Length)
    {
        against = args[++i];
    }
    else if (args[i] == "--stdin" && command == "preview")
    {
        fromInput = true;
    }
    else if (args[i] == "--size" && command == "guides" && i + 1 < args.Length)
    {
        var size = args[++i].Split('x', 'X');
        if (size.Length != 2 || !int.TryParse(size[0], out guideWidth) || !int.TryParse(size[1], out guideHeight)
            || guideWidth < 64 || guideHeight < 64 || guideWidth > 4096 || guideHeight > 4096 || guideWidth % 2 != 0 || guideHeight % 2 != 0)
        {
            Console.Error.WriteLine("hanamichi: --size is WIDTHxHEIGHT, even, from 64 to 4096: --size 832x480");
            return 2;
        }
    }
    else if (args[i] == "--fps" && command is "guides" or "otio" && i + 1 < args.Length)
    {
        if (!double.TryParse(args[++i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out guideFps) || guideFps < 1 || guideFps > 120)
        {
            Console.Error.WriteLine("hanamichi: --fps is a number from 1 to 120: --fps 16");
            return 2;
        }
    }
    else if (args[i] == "--shot" && command == "guides" && i + 1 < args.Length)
    {
        if (!int.TryParse(args[++i], out int number) || number < 1)
        {
            Console.Error.WriteLine("hanamichi: --shot is a shot's number: --shot 2");
            return 2;
        }
        onlyShots.Add(number);
    }
    else if (args[i] == "--media" && command == "otio" && i + 1 < args.Length)
    {
        media = args[++i];
    }
    else
    {
        Console.Error.WriteLine($"hanamichi: unknown option '{args[i]}'");
        return 2;
    }
}
if (command is not ("check" or "cameras" or "sheet" or "plan" or "preview" or "guides" or "otio" or "cues"))
{
    Console.Error.WriteLine($"hanamichi: unknown command '{command}'");
    Console.WriteLine(Usage);
    return 2;
}
if (!fromInput && !File.Exists(path))
{
    Console.Error.WriteLine($"hanamichi: no such file: {path}");
    return 2;
}

string text;
if (fromInput)
{
    using var input = new StreamReader(Console.OpenStandardInput(), new System.Text.UTF8Encoding(false));
    text = input.ReadToEnd();
}
else
{
    text = File.ReadAllText(path);
}
var compilation = HanamichiCompilation.Compile(text, ShosaClipReader.Read, Path.GetDirectoryName(Path.GetFullPath(path)));

// The preview's JSON carries the diagnostics itself.
if (command != "preview")
{
    foreach (string problem in CheckReport.Problems(compilation, path))
        Console.Error.WriteLine(problem);
}

switch (command)
{
    case "preview":
    {
        string preview = PreviewJson.Write(compilation);
        if (output is null)
        {
            using var stdout = new StreamWriter(Console.OpenStandardOutput(), new System.Text.UTF8Encoding(false));
            stdout.Write(preview);
        }
        else
        {
            File.WriteAllText(output, preview);
        }
        // The JSON is the answer, problems and all: the extension reads it whatever the file's state.
        return 0;
    }

    case "check":
        foreach (string line in CheckReport.Summary(compilation, path))
            Console.WriteLine(line);
        break;

    case "cues":
    {
        string cues = CuesJson.Write(compilation);
        if (output is null)
        {
            using var stdout = new StreamWriter(Console.OpenStandardOutput(), new System.Text.UTF8Encoding(false));
            stdout.WriteLine(cues);
        }
        else
        {
            File.WriteAllText(output, cues + Environment.NewLine);
            Console.WriteLine(output);
        }
        break;
    }

    case "cameras":
        string json = CamerasJson.Write(compilation);
        if (output is null)
        {
            Console.WriteLine(json);
        }
        else
        {
            File.WriteAllText(output, json + Environment.NewLine);
            Console.WriteLine(output);
        }
        break;

    case "guides":
    {
        if (compilation.HasErrors || compilation.Cameras.Count == 0)
        {
            Console.Error.WriteLine("hanamichi: no guides: fix the errors first (hanamichi check)");
            return 1;
        }
        string directory = output ?? Path.Combine(Path.GetDirectoryName(path) ?? "", Path.GetFileNameWithoutExtension(path) + ".guides");
        var shots = Guides.Write(compilation, directory, guideWidth, guideHeight, guideFps, onlyShots);
        string? ffmpeg = FindFfmpeg();
        foreach (var shot in shots)
        {
            if (ffmpeg is not null)
            {
                foreach (string kind in Guides.Kinds)
                    Movie(ffmpeg, Path.Combine(shot.Folder, kind, "%04d.png"), Path.Combine(shot.Folder, kind + ".mp4"), guideFps);
            }
            Console.WriteLine($"{shot.Folder}  ({shot.Frames} frames{(ffmpeg is null ? "; no ffmpeg on the PATH: PNGs only" : "")})");
        }
        string otio = Path.Combine(directory, Path.GetFileNameWithoutExtension(path) + ".otio");
        File.WriteAllText(otio, Guides.Otio(compilation, guideFps, n => Path.Combine(directory, Guides.FolderName(n), "depth.mp4")) + Environment.NewLine);
        Console.WriteLine(Path.Combine(directory, "guides.json"));
        Console.WriteLine(otio);
        break;
    }

    case "otio":
    {
        string otio = output ?? Path.Combine(Path.GetDirectoryName(path) ?? "", Path.GetFileNameWithoutExtension(path) + ".otio");
        string guidesDir = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)) ?? "", Path.GetFileNameWithoutExtension(path) + ".guides");
        File.WriteAllText(otio, Guides.Otio(compilation, guideFps, n => media is not null
            ? Path.Combine(media, Guides.FolderName(n) + ".mp4")
            : Path.Combine(guidesDir, Guides.FolderName(n), "depth.mp4")) + Environment.NewLine);
        Console.WriteLine(otio);
        break;
    }

    case "plan":
        string planPng = output ?? Path.Combine(Path.GetDirectoryName(path) ?? "", Path.GetFileNameWithoutExtension(path) + ".plan.png");
        PlanView.Render(compilation).SavePng(planPng);
        Console.WriteLine(planPng);
        break;

    case "sheet":
        string png = output ?? Path.Combine(Path.GetDirectoryName(path) ?? "", Path.GetFileNameWithoutExtension(path) + ".png");
        if (against is null)
        {
            StoryboardSheet.Render(compilation).SavePng(png);
        }
        else
        {
            if (!File.Exists(against))
            {
                Console.Error.WriteLine($"hanamichi: no such file: {against}");
                return 2;
            }
            var other = HanamichiCompilation.Compile(File.ReadAllText(against), ShosaClipReader.Read, Path.GetDirectoryName(Path.GetFullPath(against)));
            foreach (string problem in CheckReport.Problems(other, against))
                Console.Error.WriteLine(problem);
            StoryboardSheet.Compare(compilation, Path.GetFileNameWithoutExtension(path), other, Path.GetFileNameWithoutExtension(against)).SavePng(png);
        }
        Console.WriteLine(png);
        break;
}

return compilation.HasErrors ? 1 : 0;

// ffmpeg on the PATH (`hanamichi guides` makes MP4s of its PNGs with it), or null.
static string? FindFfmpeg()
{
    string name = OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg";
    foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
    {
        string candidate = Path.Combine(dir.Trim('"'), name);
        if (File.Exists(candidate))
            return candidate;
    }
    return null;
}

// Numbered PNGs into an H.264 MP4 of high quality (a guide is read by a model: little loss).
static void Movie(string ffmpeg, string pattern, string mp4, double fps)
{
    var start = new System.Diagnostics.ProcessStartInfo(ffmpeg)
    {
        RedirectStandardError = true,
        RedirectStandardInput = true,
        UseShellExecute = false,
        CreateNoWindow = true,
    };
    foreach (string a in new[] { "-y", "-loglevel", "error", "-framerate", fps.ToString(System.Globalization.CultureInfo.InvariantCulture), "-i", pattern,
        "-c:v", "libx264", "-pix_fmt", "yuv420p", "-crf", "12", mp4 })
        start.ArgumentList.Add(a);
    using var process = System.Diagnostics.Process.Start(start)!;
    process.StandardInput.Close();
    string problem = process.StandardError.ReadToEnd();
    process.WaitForExit();
    if (process.ExitCode != 0)
        Console.Error.WriteLine($"hanamichi: ffmpeg could not make {mp4}: {problem.Trim()}");
}
