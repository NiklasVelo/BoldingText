using System.Globalization;

namespace BoldingText.Core.Text;

public static class TextUnits
{
    /// <summary>Number of user-perceived characters; an emoji or a letter with combining marks counts once.</summary>
    public static int CountUserCharacters(ReadOnlySpan<char> text)
    {
        var count = 0;
        while (!text.IsEmpty)
        {
            text = text[StringInfo.GetNextTextElementLength(text)..];
            count++;
        }

        return count;
    }
}
