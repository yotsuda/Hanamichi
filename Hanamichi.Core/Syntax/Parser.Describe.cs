namespace Hanamichi.Core.Syntax;

/// <summary>
/// The words for how things look (M4, DESIGN.md 7.2, point 3), which `hanamichi guides` puts into each shot's prompt:
/// <code>
/// style "a quiet Japanese film, 35mm, warm dusk light"
/// describe room "a small old Tokyo apartment"
/// describe hanako "a woman in her twenties, navy cardigan" picture "hanako.png"
/// describe shot 2 "she hesitates before speaking"
/// </code>
/// </summary>
internal sealed partial class Parser
{
    private readonly List<StyleSyntax> _styles = [];
    private readonly List<DescribeSyntax> _describes = [];

    /// <summary>Parses the line if it is `style` or `describe`; false (nothing taken) otherwise.</summary>
    private bool ParseLooksStatement(string word)
    {
        switch (word)
        {
            case "style": ParseStyle(); return true;
            case "describe": ParseDescribe(); return true;
            default: return false;
        }
    }

    /// <summary>`style "…"`.</summary>
    private void ParseStyle()
    {
        int start = Current.Span.Start;
        _at++;
        if (Current.Kind != TokenKind.String)
        {
            Error("HM0002", Here, "`style` is followed by words in quotes for how the whole scene looks: style \"a quiet film, 35mm, warm light\".");
            SkipLine();
            return;
        }
        var text = new Located<string>(Current.Text, Current.Span);
        _at++;
        _styles.Add(new StyleSyntax(TextSpan.FromBounds(start, LastEnd), text));
        ExpectLineEnd();
    }

    /// <summary>`describe NAME "…" [picture "x.png"]` or `describe shot N "…"`.</summary>
    private void ParseDescribe()
    {
        int start = Current.Span.Start;
        _at++;
        if (Current.Kind != TokenKind.Word)
        {
            Error("HM0002", Here, "`describe` is followed by who or what (a person, a thing, `room`, or `shot 2`), then words in quotes: describe hanako \"a woman in her twenties\".");
            SkipLine();
            return;
        }
        var name = new Located<string>(Current.Text, Current.Span);
        _at++;
        Located<int>? shot = null;
        if (name.Value == "shot")
        {
            if (Current.Kind == TokenKind.Number && Current.Value == Math.Floor(Current.Value) && Current.Value >= 1)
            {
                shot = new Located<int>((int)Current.Value, Current.Span);
                _at++;
            }
            else
            {
                Error("HM0002", Here, "`describe shot` is followed by the shot's number, then words in quotes: describe shot 2 \"she hesitates\".");
                SkipLine();
                return;
            }
        }
        if (Current.Kind != TokenKind.String)
        {
            Error("HM0002", Here, $"Then the words in quotes: describe {(shot is { } s ? $"shot {s.Value}" : name.Value)} \"…\".");
            SkipLine();
            return;
        }
        var text = new Located<string>(Current.Text, Current.Span);
        _at++;
        Located<string>? picture = null;
        if (Current.Kind == TokenKind.Word && Current.Text == "picture")
        {
            _at++;
            if (Current.Kind == TokenKind.String)
            {
                picture = new Located<string>(Current.Text, Current.Span);
                _at++;
            }
            else
            {
                Error("HM0002", Here, "`picture` is followed by the picture in quotes: picture \"hanako.png\".");
            }
        }
        var span = TextSpan.FromBounds(start, LastEnd);
        ExpectLineEnd();
        _describes.Add(new DescribeSyntax(span, name, shot, text, picture));
    }
}
