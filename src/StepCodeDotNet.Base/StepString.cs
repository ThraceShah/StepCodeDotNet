using System.Globalization;
using System.Text;

namespace StepCodeDotNet.Base;

// ISO 10303-21 §6.4.3. Alphabet selection is scoped to a single string.
internal static class StepString
{
    public static string Decode(ReadOnlySpan<char> text, int id)
    {
        if (!text.Contains('\\')) return text.ToString().Replace("''", "'");
        var result = new StringBuilder(text.Length);
        Encoding alphabet = Encoding.Latin1;
        while (!text.IsEmpty)
        {
            if (text.StartsWith("''") || text.StartsWith(@"\\"))
            {
                result.Append(text[0]);
                text = text[2..];
            }
            else if (text[0] != '\\')
            {
                result.Append(text[0]);
                text = text[1..];
            }
            else if (text.StartsWith(@"\N\") || text.StartsWith(@"\F\"))
            {
                text = text[3..];
            }
            else if (text.StartsWith(@"\X\"))
            {
                result.Append((char)ReadHex(text[3..], 2, id));
                text = text[5..];
            }
            else if (text.StartsWith(@"\X2\") || text.StartsWith(@"\X4\"))
            {
                int width = text[2] == '2' ? 4 : 8;
                text = text[4..];
                do
                {
                    int scalar = ReadHex(text, width, id);
                    if (!Rune.IsValid(scalar)) throw Invalid(id);
                    result.Append(char.ConvertFromUtf32(scalar));
                    text = text[width..];
                } while (!text.StartsWith(@"\X0\"));
                text = text[4..];
            }
            else if (text.Length >= 4 && text.StartsWith(@"\P") && text[2] is >= 'A' and <= 'I' && text[3] == '\\')
            {
                int page = 28591 + text[2] - 'A';
                alphabet = page == 28591 ? Encoding.Latin1 : CodePagesEncodingProvider.Instance.GetEncoding(page)
                    ?? throw Invalid(id);
                text = text[4..];
            }
            else if (text.Length >= 4 && text.StartsWith(@"\S\") && text[3] is >= ' ' and <= '~')
            {
                result.Append(alphabet.GetString([(byte)(text[3] + 128)]));
                text = text[4..];
            }
            else throw Invalid(id);
        }
        return result.ToString();
    }

    private static int ReadHex(ReadOnlySpan<char> text, int width, int id)
    {
        if (text.Length < width) throw Invalid(id);
        foreach (char c in text[..width])
            if (!char.IsAsciiHexDigitUpper(c)) throw Invalid(id);
        return int.Parse(text[..width], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    }

    private static FormatException Invalid(int id) => new($"Invalid string directive in instance #{id}.");
}
