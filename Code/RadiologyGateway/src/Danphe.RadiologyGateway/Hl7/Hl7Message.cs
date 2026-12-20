namespace Danphe.RadiologyGateway.Hl7;

/// <summary>One HL7 v2 segment, split on the message's field separator.</summary>
/// <remarks>
/// MSH is the awkward one: its MSH-1 field *is* the separator character, so the token array is offset
/// by one for that segment. Storing the offset with the segment keeps callers writing <c>Field(9)</c>
/// and getting MSH-9 rather than MSH-8, which is the mistake that silently mis-reads every message.
/// </remarks>
public sealed class Hl7Segment
{
    private readonly string[] _tokens;
    private readonly int _offset;

    internal Hl7Segment(string raw, string[] tokens, string separator)
    {
        Raw = raw;
        _tokens = tokens;
        Separator = separator;
        Name = tokens.Length > 0 ? tokens[0] : string.Empty;
        _offset = string.Equals(Name, "MSH", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
    }

    /// <summary>Segment name, for example <c>PID</c>.</summary>
    public string Name { get; }

    /// <summary>The message's field separator.</summary>
    public string Separator { get; }

    /// <summary>Segment as received, without the line terminator.</summary>
    public string Raw { get; }

    /// <summary>Returns the field by HL7 field number, or an empty string when absent.</summary>
    public string Field(int fieldNumber)
    {
        int index = fieldNumber - _offset;
        return index >= 0 && index < _tokens.Length ? _tokens[index] : string.Empty;
    }

    /// <summary>Returns one component of a field, or an empty string when absent.</summary>
    public string Component(int fieldNumber, int componentNumber)
        => Hl7Message.Component(Field(fieldNumber), componentNumber);
}

/// <summary>
/// A parsed HL7 v2 message: the segments, plus the header fields the gateway actually acts on.
/// </summary>
/// <remarks>
/// Deliberately shallow. This is a transport-layer reader, not an HL7 toolkit: it splits segments and
/// fields, exposes MSH, and refuses what it cannot identify. Mapping to clinical meaning happens in the
/// caller, where the rules are reviewable against the interface specification.
/// </remarks>
public sealed class Hl7Message
{
    private readonly List<Hl7Segment> _segments;

    private Hl7Message(string raw, string separator, List<Hl7Segment> segments)
    {
        Raw = raw;
        Separator = separator;
        _segments = segments;
    }

    /// <summary>Message as received, with the MLLP framing already stripped.</summary>
    public string Raw { get; }

    /// <summary>Field separator taken from position 4 (MSH-1).</summary>
    public string Separator { get; }

    /// <summary>All segments in the order received.</summary>
    public IReadOnlyList<Hl7Segment> Segments => _segments;

    /// <summary>Message code, for example <c>ADT</c>.</summary>
    public string MessageCode => Component(Header("MSH", 9), 1);

    /// <summary>Trigger event, for example <c>A08</c>.</summary>
    public string TriggerEvent => Component(Header("MSH", 9), 2);

    /// <summary>Message type as a single token, <c>ADT^A08</c>.</summary>
    public string MessageType => string.IsNullOrEmpty(TriggerEvent) ? MessageCode : MessageCode + "^" + TriggerEvent;

    /// <summary>MSH-10. Must be present; an ACK without it cannot be correlated by the sender.</summary>
    public string ControlId => Header("MSH", 10);

    /// <summary>MSH-12, kept as received because senders are inconsistent about 2.5 versus 2.5.1.</summary>
    public string VersionId => Header("MSH", 12);

    /// <summary>MSH-3 of the request, echoed back as MSH-5 of an ACK.</summary>
    public string SendingApplication => Header("MSH", 3);

    /// <summary>MSH-4 of the request, echoed back as MSH-6 of an ACK.</summary>
    public string SendingFacility => Header("MSH", 4);

    /// <summary>MSH-5 of the request, echoed back as MSH-3 of an ACK.</summary>
    public string ReceivingApplication => Header("MSH", 5);

    /// <summary>MSH-6 of the request, echoed back as MSH-4 of an ACK.</summary>
    public string ReceivingFacility => Header("MSH", 6);

    /// <summary>First segment with the given name, or null.</summary>
    public Hl7Segment? Segment(string name)
        => _segments.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Every segment with the given name, in order.</summary>
    public IReadOnlyList<Hl7Segment> All(string name)
        => _segments.Where(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)).ToList();

    /// <summary>Field of the first matching segment, or an empty string.</summary>
    public string Header(string segment, int field) => Segment(segment)?.Field(field) ?? string.Empty;

    /// <summary>Returns one <c>^</c>-separated component (1-based), or an empty string.</summary>
    public static string Component(string? field, int componentNumber)
    {
        if (string.IsNullOrEmpty(field) || componentNumber < 1)
        {
            return string.Empty;
        }

        string[] parts = field.Split('^');
        return componentNumber <= parts.Length ? parts[componentNumber - 1] : string.Empty;
    }

    /// <summary>
    /// Parses a message, returning false and a reason when it cannot be trusted.
    /// </summary>
    /// <remarks>
    /// The checks are the ones an ACK depends on: a message with no MSH, no message type, or no control
    /// id can be received but never acknowledged meaningfully, so it is rejected at the door with a
    /// reason rather than stored and discovered later.
    /// </remarks>
    public static bool TryParse(string? raw, out Hl7Message? message, out string? error)
    {
        message = null;

        if (string.IsNullOrWhiteSpace(raw))
        {
            error = "Empty message.";
            return false;
        }

        // HL7 allows \r, \n or \r\n; normalise before splitting so a Unix-style sender is not a defect.
        string normalized = raw.Replace("\r\n", "\r").Replace('\n', '\r');

        if (normalized.Length < 4 || !normalized.StartsWith("MSH", StringComparison.Ordinal))
        {
            error = "Message does not start with an MSH segment.";
            return false;
        }

        string separator = normalized[3].ToString();

        List<Hl7Segment> segments = new List<Hl7Segment>();
        foreach (string line in normalized.Split('\r'))
        {
            if (line.Length == 0)
            {
                continue;
            }

            segments.Add(new Hl7Segment(line, line.Split(separator[0]), separator));
        }

        if (segments.Count == 0 || !string.Equals(segments[0].Name, "MSH", StringComparison.Ordinal))
        {
            error = "First segment is not MSH.";
            return false;
        }

        Hl7Message parsed = new Hl7Message(raw, separator, segments);

        if (string.IsNullOrWhiteSpace(parsed.MessageCode))
        {
            error = "MSH-9 (message type) is missing.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(parsed.ControlId))
        {
            error = "MSH-10 (message control id) is missing.";
            return false;
        }

        message = parsed;
        error = null;
        return true;
    }
}
