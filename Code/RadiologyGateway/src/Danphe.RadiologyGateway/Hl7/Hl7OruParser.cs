using System.Globalization;
using DanpheEMR.Contracts.Radiology;

namespace Danphe.RadiologyGateway.Hl7;

/// <summary>
/// Reads an <c>ORU^R01</c> into the transport-neutral shape the EMR records.
/// </summary>
/// <remarks>
/// <para>
/// The mirror of <see cref="Hl7OruBuilder"/>: that one writes a result out, this one reads one in. The EMR
/// never sees HL7, so every field choice that matters has to be made here and only here.
/// </para>
/// <para>
/// Two choices are deliberate. The accession is looked for in the filler order number before the placer
/// number, because a RIS that echoes an accession repeats it in OBR-3 far more often than in OBR-2. And a
/// missing result status becomes <c>P</c>, not <c>F</c>: a result whose sender did not say it was final
/// must not be recorded as final, and the radiologist's signature is the EMR's decision to make anyway.
/// </para>
/// </remarks>
public static class Hl7OruParser
{
    /// <summary>Message code this parser handles.</summary>
    public const string MessageCode = "ORU";

    /// <summary>Value types whose OBX-5 is narrative the radiologist wrote, rather than a coded value.</summary>
    private static readonly string[] NarrativeValueTypes = { "TX", "FT", "ST", string.Empty };

    /// <summary>True when the message is an ORU (any trigger event).</summary>
    public static bool IsOru(Hl7Message message)
    {
        ArgumentNullException.ThrowIfNull(message);
        return string.Equals(message.MessageCode, MessageCode, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Reads the message, or explains why it cannot be read.
    /// </summary>
    /// <param name="message">Parsed HL7 message.</param>
    /// <param name="report">The result, when this returns true.</param>
    /// <param name="error">Why the message could not be read, when this returns false.</param>
    public static bool TryParse(Hl7Message message, out ReportIntakeDto? report, out string? error)
    {
        ArgumentNullException.ThrowIfNull(message);

        report = null;

        if (!IsOru(message))
        {
            error = "Not an ORU: message type is " + message.MessageType + ".";
            return false;
        }

        string controlId = (message.ControlId ?? string.Empty).Trim();
        if (controlId.Length == 0)
        {
            // Without MSH-10 there is no idempotency, and a retried result would become revision n+1 of
            // itself. Refusing is the only safe answer: the sender can fix its header and resend.
            error = "MSH-10 is empty, so this result cannot be deduplicated.";
            return false;
        }

        string accession = Accession(message);
        if (accession.Length == 0)
        {
            error = "No accession in OBR-3, OBR-2, ORC-3 or ORC-2, so the result names no order.";
            return false;
        }

        string text = Body(message);
        if (text.Length == 0)
        {
            error = "The message carries no report text in OBX-5 or NTE-3.";
            return false;
        }

        report = new ReportIntakeDto
        {
            AccessionNumber = accession,
            StudyInstanceUID = StudyUid(message),
            ReportStatus = Status(message),
            ReportText = text,
            SignedOn = SignedOn(message),
            SourceControlId = controlId,
            SourceApplication = message.SendingApplication,
            SourceFacility = message.SendingFacility
        };

        error = null;
        return true;
    }

    /// <summary>
    /// The order this result answers. OBR-3 then OBR-2 then ORC-3 then ORC-2: the filler number first,
    /// because a RIS echoing our accession puts it there.
    /// </summary>
    private static string Accession(Hl7Message message)
    {
        foreach (string candidate in new[]
                 {
                     First(message, "OBR", 3),
                     First(message, "OBR", 2),
                     First(message, "ORC", 3),
                     First(message, "ORC", 2)
                 })
        {
            if (!string.IsNullOrWhiteSpace(candidate))
            {
                return candidate.Trim();
            }
        }

        return string.Empty;
    }

    /// <summary>
    /// The report body, in document order: narrative OBX values and NTE comments, unescaped, joined by
    /// newlines. Coded OBX values (NM, CE) are left out — they are measurements, not prose, and mixing
    /// them into the report text would invent a report the radiologist did not write.
    /// </summary>
    private static string Body(Hl7Message message)
    {
        var lines = new List<string>();

        foreach (Hl7Segment segment in message.Segments)
        {
            if (string.Equals(segment.Name, "OBX", StringComparison.OrdinalIgnoreCase))
            {
                string valueType = segment.Field(2).Trim();
                if (!NarrativeValueTypes.Contains(valueType, StringComparer.OrdinalIgnoreCase))
                {
                    continue;
                }

                string value = Hl7Escape.Undo(segment.Field(5));
                if (value.Length > 0)
                {
                    lines.Add(value);
                }
            }
            else if (string.Equals(segment.Name, "NTE", StringComparison.OrdinalIgnoreCase))
            {
                string comment = Hl7Escape.Undo(segment.Field(3));
                if (comment.Length > 0)
                {
                    lines.Add(comment);
                }
            }
        }

        return string.Join(Environment.NewLine, lines).Trim();
    }

    /// <summary>
    /// The status the sender asserted, from OBR-25 then OBX-11. <c>P</c> when it asserted none.
    /// </summary>
    private static string Status(Hl7Message message)
    {
        foreach (string candidate in new[]
                 {
                     First(message, "OBR", 25),
                     First(message, "OBX", 11)
                 })
        {
            string value = (candidate ?? string.Empty).Trim().ToUpperInvariant();
            if (value is "F" or "P" or "C")
            {
                return value;
            }
        }

        // Not F. A result whose status the sender left blank is preliminary by default, because recording
        // it as final would be a claim nobody made.
        return "P";
    }

    /// <summary>OBR-22 (results reported) then MSH-7 (message time), when it reads as a timestamp.</summary>
    private static DateTime? SignedOn(Hl7Message message)
    {
        foreach (string candidate in new[] { First(message, "OBR", 22), message.Header("MSH", 7) })
        {
            if (TryDicomTimestamp(candidate, out DateTime parsed))
            {
                return parsed;
            }
        }

        return null;
    }

    /// <summary>
    /// A study UID, if the sender put one somewhere this gateway understands. Nothing is guessed: a value
    /// that is not shaped like a DICOM UID is ignored rather than stored as if it were one.
    /// </summary>
    private static string? StudyUid(Hl7Message message)
    {
        foreach (string candidate in new[] { First(message, "OBR", 31), message.Header("ZDS", 1) })
        {
            string value = (candidate ?? string.Empty).Trim();
            if (RadiologyConstants.IsPlausibleStudyInstanceUid(value))
            {
                return value;
            }
        }

        return null;
    }

    private static string First(Hl7Message message, string segmentName, int field)
        => message.Header(segmentName, field) ?? string.Empty;

    /// <summary>
    /// Reads <c>yyyyMMddHHmmss</c>, with the shorter common forms, as UTC. HL7 v2 timestamps carry no zone,
    /// and treating a local time as UTC is at least consistent with every other timestamp on this path.
    /// </summary>
    private static bool TryDicomTimestamp(string? value, out DateTime parsed)
    {
        parsed = default;

        string digits = (value ?? string.Empty).Trim();
        if (digits.Length < 8)
        {
            return false;
        }

        // Some senders include a fractional part or an offset; neither is modelled, so trim to seconds.
        digits = digits.Length > 14 ? digits.Substring(0, 14) : digits;

        string[] formats = { "yyyyMMddHHmmss", "yyyyMMddHHmm", "yyyyMMdd" };

        return DateTime.TryParseExact(
            digits,
            formats,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
            out parsed);
    }
}
