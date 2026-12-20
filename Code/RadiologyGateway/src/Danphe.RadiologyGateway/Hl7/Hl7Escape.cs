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
}
