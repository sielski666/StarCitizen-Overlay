namespace OrgBot.Overlay.Client;

/// <summary>The "@name" being typed in the message box, for the mention popup.</summary>
public static class MentionDraft
{
    private const int Longest = 32;

    /// <summary>
    /// The @word that ends at the caret: where its "@" is and what follows it (maybe nothing yet). Null when the caret
    /// isn't in one, e.g. in an email address or after a space.
    /// </summary>
    public static (int Start, string Query)? Find(string? text, int caret)
    {
        if (string.IsNullOrEmpty(text) || caret <= 0 || caret > text.Length)
        {
            return null;
        }

        var i = caret;
        while (i > 0 && caret - i <= Longest && IsNameChar(text[i - 1]))
        {
            i--;
        }

        var at = i - 1;
        if (at < 0 || text[at] != '@' || caret - i > Longest || (at > 0 && !char.IsWhiteSpace(text[at - 1])))
        {
            return null;
        }

        return (at, text[i..caret]);
    }

    /// <summary>Swaps the half-typed "@na" for "@username " and says where the caret goes.</summary>
    public static (string Text, int Caret) Insert(string text, int start, int caret, string username)
    {
        var end = caret;
        while (end < text.Length && IsNameChar(text[end]))
        {
            end++; // the rest of a word the caret was in the middle of
        }

        var mention = "@" + username;
        var spaced = end < text.Length && char.IsWhiteSpace(text[end]) ? mention : mention + " ";
        var result = text[..start] + spaced + text[end..];
        return (result, start + mention.Length + 1);
    }

    private static bool IsNameChar(char c) => char.IsLetterOrDigit(c) || c is '_' or '.' or '-';
}
