using System.Text;

namespace Danphe.RadiologyGateway.Hl7;

/// <summary>
/// Escapes text so it can sit inside an HL7 v2 field without changing the message's structure.
/// </summary>
/// <remarks>
/// <para>
/// This is not cosmetic. A report body is free text written by a radiologist: it contains ampersands,
/// carets, pipes in tables, and line breaks. An unescaped <c>|</c> turns one field into two and every
/// field after it shifts, so the receiver reads the wrong value for the wrong field — and a premature
/// result status is a clinical event, not a parse warning.
/// </para>
/// <para>
/// The mapping is PS3.5 §2.7: <c>\F\</c> field, <c>\S\</c> component, <c>\R\</c> repetition,
/// <c>\T\</c> subcomponent, <c>\E\</c> escape, and <c>\.br\</c> for a line break. Everything goes
/// through one pass so a substituted escape sequence is never re-escaped.
/// </para>
/// </remarks>
public static class Hl7Escape
{
    /// <summary>HL7's own representation of a line break inside a field.</summary>
    public const string LineBreak = @"\.br\";

    /// <summary>Returns <paramref name="value"/> with the five separators and line breaks escaped.</summary>
    /// <param name="value">Plain text. Null or empty returns an empty string.</param>
    public static string Escape(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        StringBuilder escaped = new StringBuilder(value.Length + 8);

        foreach (char c in value)
        {
            switch (c)
            {
                case '\\':
                    escaped.Append(@"\E\");
                    break;
                case '|':
                    escaped.Append(@"\F\");
                    break;
                case '^':
                    escaped.Append(@"\S\");
                    break;
                case '~':
                    escaped.Append(@"\R\");
                    break;
                case '&':
                    escaped.Append(@"\T\");
                    break;
                case '\r':
                case '\n':
                    escaped.Append(LineBreak);
                    break;
                default:
                    escaped.Append(c);
                    break;
            }
        }

        return escaped.ToString();
    }

    /// <summary>
    /// Turns escape sequences back into the characters they stand for, so stored text reads as the
    /// radiologist wrote it rather than as <c>\F\</c> and <c>\.br\</c>.
    /// </summary>
    /// <remarks>
    /// An unrecognised or unterminated sequence is left exactly as received. Guessing at it would corrupt
    /// text that some other system may be using deliberately.
    /// </remarks>
    public static string Undo(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        StringBuilder plain = new(value.Length);
        int index = 0;

        while (index < value.Length)
        {
            char current = value[index];

            if (current != '\\')
            {
                plain.Append(current);
                index++;
                continue;
            }

            int closing = value.IndexOf('\\', index + 1);
            if (closing < 0)
            {
                // Unterminated: keep the rest verbatim.
                plain.Append(value, index, value.Length - index);
                break;
            }

            string token = value.Substring(index + 1, closing - index - 1);

            switch (token)
            {
                case "E":
                    plain.Append('\\');
                    break;
                case "F":
                    plain.Append('|');
                    break;
                case "S":
                    plain.Append('^');
                    break;
                case "R":
                    plain.Append('~');
                    break;
                case "T":
                    plain.Append('&');
                    break;
                case ".br":
                case ".ce":
                    plain.Append(Environment.NewLine);
                    break;
                default:
                    plain.Append(value, index, closing - index + 1);
                    break;
            }

            index = closing + 1;
        }

        return plain.ToString();
    }
}
