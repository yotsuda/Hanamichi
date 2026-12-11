using Hanamichi.Core.Cameras;
using Hanamichi.Core.Dances;
using Hanamichi.Core.Semantics;
using Hanamichi.Core.Syntax;

namespace Hanamichi.Core;

/// <summary>
/// The pipeline in one place: text -> SyntaxTree -> BoundFile (the dance read, the shots in
/// seconds) -> the solved camera of each shot.
/// </summary>
public sealed class HanamichiCompilation
{
    private HanamichiCompilation(SyntaxTree tree, BoundFile bound, IReadOnlyList<SolvedCamera> cameras, IReadOnlyList<LineReview> lines, List<Diagnostic> diagnostics)
    {
        Tree = tree;
        Bound = bound;
        Cameras = cameras;
        Lines = lines;
        Diagnostics = diagnostics;
    }

    /// <summary>How each camera stands to the line of action (DESIGN.md 5), one for each of <see cref="Cameras"/>.</summary>
    public IReadOnlyList<LineReview> Lines { get; }

    /// <summary>The line review of a camera of this compilation.</summary>
    public LineReview LineOf(SolvedCamera camera)
    {
        for (int i = 0; i < Cameras.Count; i++)
            if (ReferenceEquals(Cameras[i], camera))
                return Lines[i];
        return LineReview.Nothing;
    }

    /// <summary>The film-grammar diagnostics (HM3xxx) on a shot's line.</summary>
    public IEnumerable<Diagnostic> ProblemsOf(SolvedCamera camera) =>
        Diagnostics.Where(d => d.Code.StartsWith("HM3") && d.Span.Start >= camera.Shot.Syntax.Span.Start && d.Span.End <= camera.Shot.Syntax.Span.End);

    public SyntaxTree Tree { get; }
    public BoundFile Bound { get; }

    /// <summary>The camera of every shot that could be solved (it has a time, a size and something to look at), in source order.</summary>
    public IReadOnlyList<SolvedCamera> Cameras { get; }

    /// <summary>Syntax and meaning diagnostics together, in source order.</summary>
    public IReadOnlyList<Diagnostic> Diagnostics { get; }

    public bool HasErrors => Diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error);

    /// <param name="dances">Reads the file the `dance` line names (<see cref="ShosaClipReader.Read"/> on disk). Without one no dance is read.</param>
    /// <param name="folder">The folder of the .hana file, which the `dance` path is relative to.</param>
    public static HanamichiCompilation Compile(string text, DanceSource? dances = null, string? folder = null)
    {
        var tree = SyntaxTree.Parse(text);
        var diagnostics = new List<Diagnostic>(tree.Diagnostics);
        var bound = Binder.Bind(tree, dances, folder, diagnostics);
        var cameras = CameraSolver.Solve(bound, diagnostics, out var lines);
        FilmGrammar.Check(bound, cameras, lines, diagnostics);
        FilmGrammar.IntoTheSet(bound, diagnostics);
        Stages.StageChecks.Check(bound, diagnostics);
        return new HanamichiCompilation(tree, bound, cameras, lines, diagnostics.OrderBy(d => d.Span.Start).ToList());
    }

    /// <summary>1-based line and column of a position in the text.</summary>
    public static (int Line, int Column) LineColumn(string text, int position)
    {
        int line = 1, column = 1;
        for (int i = 0; i < position && i < text.Length; i++)
        {
            if (text[i] == '\n')
            {
                line++;
                column = 1;
            }
            else
            {
                column++;
            }
        }
        return (line, column);
    }
}
