using Hanamichi.Core.Dances;
using Hanamichi.Core.Scenes;
using Hanamichi.Core.Syntax;

namespace Hanamichi.Core.Semantics;

/// <summary>How a person, a thing or the room looks (`describe`), and the picture of it when one was given (its full path).</summary>
public sealed record Description(string Text, string? Picture, TextSpan Span);

/// <summary>
/// The words for how things look (M4, DESIGN.md 7.2, point 3), bound: the scene's `style`, each named person's or thing's
/// `describe` (and `room`'s), and the words a shot adds (`describe shot N`). `hanamichi guides` puts them into each shot's prompt.
/// </summary>
public sealed record Looks(string? Style, IReadOnlyDictionary<string, Description> Of, IReadOnlyDictionary<int, string> Shots)
{
    public static readonly Looks None = new(null, new Dictionary<string, Description>(), new Dictionary<int, string>());

    /// <summary>Whether the file says anything of how things look: then a person filmed without a `describe` is worth a note.</summary>
    public bool Any => Style is not null || Of.Count > 0 || Shots.Count > 0;

    public Description? Room => Of.GetValueOrDefault("room");

    public static Looks Bind(SyntaxTree tree, Dance? dance, Scene set, IReadOnlyList<BoundShot> shots, string? folder,
        Action<string, DiagnosticSeverity, TextSpan, string> say)
    {
        foreach (var extra in tree.Styles.Skip(1))
            say("HM1003", DiagnosticSeverity.Warning, extra.Span, "The file already has a style; this one is not used.");
        string? style = tree.Styles.Count > 0 ? tree.Styles[0].Text.Value : null;

        var people = dance?.Figures.Select(f => f.Name).ToHashSet() ?? [];
        var of = new Dictionary<string, Description>();
        var forShots = new Dictionary<int, string>();
        foreach (var d in tree.Describes)
        {
            if (d.Shot is { } shot)
            {
                if (!shots.Any(s => s.Number == shot.Value))
                    say("HM1041", DiagnosticSeverity.Error, shot.Span, $"There is no shot {shot.Value} to describe.");
                else if (!forShots.TryAdd(shot.Value, d.Text.Value))
                    say("HM1040", DiagnosticSeverity.Warning, d.Span, $"Shot {shot.Value} is already described; this one is not used.");
                if (d.Picture is { } p)
                    say("HM1042", DiagnosticSeverity.Warning, p.Span, "A shot takes words only; its picture is not used (a picture goes with a person or a thing).");
                continue;
            }
            string name = d.Name.Value;
            bool known = name == "room" ? set.Room is not null : people.Contains(name) || set.HasThing(name);
            if (!known)
            {
                string what = name == "room"
                    ? "There is no room to describe: `room 6x5` first (or describe the people and things)."
                    : $"There is no one or nothing named '{name}' to describe."
                      + (people.Count > 0 ? $" The people: {string.Join(", ", people)}" : "")
                      + (set.ThingNames.Any() ? $"; the things: {string.Join(", ", set.ThingNames)}." : ".");
                say("HM1039", DiagnosticSeverity.Error, d.Name.Span, what);
                continue;
            }
            string? picture = null;
            if (d.Picture is { } file)
            {
                picture = Path.GetFullPath(Path.Combine(folder ?? Directory.GetCurrentDirectory(), file.Value));
                if (!File.Exists(picture))
                {
                    say("HM1002", DiagnosticSeverity.Warning, file.Span, $"There is no file {picture}: the prompts go without {name}'s picture.");
                    picture = null;
                }
            }
            if (!of.TryAdd(name, new Description(d.Text.Value, picture, d.Span)))
                say("HM1040", DiagnosticSeverity.Warning, d.Span, $"{name} is already described; this one is not used.");
        }

        var looks = new Looks(style, of, forShots);
        // Once the file speaks of looks, a person a shot films with no words of their own is "a person" in its prompt.
        if (looks.Any)
        {
            foreach (var shot in shots)
            {
                foreach (var person in shot.Look.Where(t => !t.IsThing).Select(t => t.Figure).Distinct())
                {
                    if (!of.ContainsKey(person))
                        say("HM1043", DiagnosticSeverity.Info, shot.Syntax.Number.Span, $"Shot {shot.Number} films {person}, who has no `describe`: the prompt calls them \"a person\" (describe {person} \"…\").");
                }
            }
        }
        return looks;
    }
}
