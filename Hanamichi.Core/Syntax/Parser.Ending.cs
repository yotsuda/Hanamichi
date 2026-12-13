namespace Hanamichi.Core.Syntax;

/// <summary>
/// How the film ends after its last shot (DESIGN.md 8.10):
/// <code>
/// ending hold 1s fade 2s     // the last picture stays 1 s after the song, then goes to black in 2 s (the default)
/// ending fade 3s             // to black at once, in 3 s
/// ending none                // the film stops with the last shot
/// </code>
/// </summary>
internal sealed partial class Parser
{
    private readonly List<EndingSyntax> _endings = [];

    /// <summary>`ending [hold Ns] [fade Ns]` or `ending none`.</summary>
    private void ParseEnding()
    {
        int start = Current.Span.Start;
        _at++;
        const string Example = "ending hold 1s fade 2s (or ending none)";
        if (Current.Kind == TokenKind.Word && Current.Text == "none")
        {
            _at++;
            _endings.Add(new EndingSyntax(TextSpan.FromBounds(start, LastEnd), null, null, true));
            ExpectLineEnd();
            return;
        }
        Located<double>? hold = null, fade = null;
        while (Current.Kind == TokenKind.Word && Current.Text is "hold" or "fade")
        {
            var word = Current;
            _at++;
            if (Current.Kind != TokenKind.Seconds)
            {
                Error("HM0002", Here, $"`{word.Text}` is followed by seconds: {Example}.");
                SkipLine();
                return;
            }
            var seconds = new Located<double>(Current.Value, Current.Span);
            _at++;
            if ((word.Text == "hold" ? hold : fade) is not null)
                Error("HM0002", word.Span, $"`{word.Text}` is said twice: {Example}.");
            else if (word.Text == "hold")
                hold = seconds;
            else
                fade = seconds;
        }
        if (hold is null && fade is null)
        {
            Error("HM0002", Here, $"`ending` says how the film ends after its last shot: {Example}.");
            SkipLine();
            return;
        }
        _endings.Add(new EndingSyntax(TextSpan.FromBounds(start, LastEnd), hold, fade, false));
        ExpectLineEnd();
    }
}