using System.Globalization;
using System.Text;

namespace Danphe.RadiologyGateway.Hl7;

/// <summary>
/// Builds one HL7 segment by field number, so a value lands where the specification says it does.
/// </summary>
/// <remarks>
/// <para>
/// Field positions are the whole difficulty of writing HL7 by hand. <c>OBX-2</c> is the value type and
/// <c>OBX-5</c> is the value; writing them with counted pipes means every later revision of the segment
/// is one pipe away from silently filing a creatinine result as a patient identifier. Setting by number
/// makes the intent reviewable and the arithmetic impossible to get wrong — a gap is emitted as empty
/// fields, which is exactly what HL7 expects.
/// </para>
/// <para>
/// MSH is deliberately not supported: its MSH-1 <em>is</em> the separator character, so the numbering is
/// off by one in a way no generic builder should try to hide. <c>Hl7OruBuilder</c> writes MSH itself.
/// </para>
/// </remarks>
public sealed class Hl7SegmentBuilder
{
    private const char FieldSeparator = '|';
    private const char ComponentSeparator = '^';

    private readonly string _name;
    private readonly SortedDictionary<int, string> _fields = new();

    /// <summary>Starts a segment with the given name, for example <c>OBX</c>.</summary>
    /// <param name="name">Segment name, three characters by convention.</param>
    public Hl7SegmentBuilder(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        _name = name;
    }

    /// <summary>Sets a field from plain text; the value is escaped here, not by the caller.</summary>
    /// <param name="fieldNumber">HL7 field number, 1-based.</param>
    /// <param name="value">Plain text, or null for an empty field.</param>
    public Hl7SegmentBuilder Set(int fieldNumber, string? value)
    {
        if (fieldNumber < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(fieldNumber), fieldNumber, "HL7 field numbers start at 1.");
        }

        _fields[fieldNumber] = Hl7Escape.Escape(value);
        return this;
    }

    /// <summary>
    /// Sets a composite field from its components, escaping each one separately.
    /// </summary>
    /// <remarks>
    /// Per component, not per field: escaping the joined string would turn the separators that make it
    /// composite into literal text, which is how a person's name becomes a single unparseable blob.
    /// </remarks>
    /// <param name="fieldNumber">HL7 field number, 1-based.</param>
    /// <param name="components">Component values, in order. Empty strings are kept as empty components.</param>
    public Hl7SegmentBuilder SetComponents(int fieldNumber, params string?[] components)
    {
        if (fieldNumber < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(fieldNumber), fieldNumber, "HL7 field numbers start at 1.");
        }

        ArgumentNullException.ThrowIfNull(components);

        _fields[fieldNumber] = string.Join(ComponentSeparator, components.Select(Hl7Escape.Escape));
        return this;
    }

    /// <summary>Sets a field to an already-formatted number.</summary>
    /// <param name="fieldNumber">HL7 field number, 1-based.</param>
    /// <param name="value">The number.</param>
    public Hl7SegmentBuilder SetNumber(int fieldNumber, int value)
        => Set(fieldNumber, value.ToString(CultureInfo.InvariantCulture));

    /// <summary>Renders the segment, with no trailing line terminator.</summary>
    public string Build()
    {
        int highest = _fields.Count == 0 ? 0 : _fields.Keys.Max();

        StringBuilder segment = new StringBuilder(_name.Length + (highest * 8));

        // The name is not escaped: it is three letters by definition, and escaping it would hide a bug
        // rather than fix one.
        segment.Append(_name);

        for (int field = 1; field <= highest; field++)
        {
            segment.Append(FieldSeparator);

            if (_fields.TryGetValue(field, out string? value))
            {
                segment.Append(value);
            }
        }

        return segment.ToString();
    }

    /// <inheritdoc />
    public override string ToString() => Build();
}
