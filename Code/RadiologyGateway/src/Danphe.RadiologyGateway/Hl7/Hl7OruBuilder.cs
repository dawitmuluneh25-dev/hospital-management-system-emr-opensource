using System.Globalization;
using System.Text;
using Danphe.RadiologyGateway.Configuration;
using DanpheEMR.Contracts.Radiology;

namespace Danphe.RadiologyGateway.Hl7;

/// <summary>
/// Renders a <see cref="ResultDeliveryDto"/> as an <c>ORU^R01</c> message for a RIS/HIS.
/// </summary>
/// <remarks>
/// <para>
/// The gateway is the only component that knows HL7, which is why this lives here and not in the EMR:
/// the EMR hands over a result, not a message. Every value goes through <see cref="Hl7Escape"/> exactly
/// once, and every field is placed by number so the segment layout is reviewable.
/// </para>
/// <para>
/// <b>What is deliberately absent:</b> no <c>PV1</c>. An ORU does not require a visit and this builder
/// has no trustworthy patient class to assert — writing <c>O</c> because the report is outpatient is a
/// guess, and a guessed visit class is worse than a missing optional segment.
/// </para>
/// <para>
/// <b>Control id:</b> the caller passes the outbox row's idempotency key, not a fresh identifier. A
/// retry must look like the same message to the receiver; generating a new MSH-10 per attempt would
/// present every retry as a new result.
/// </para>
/// </remarks>
public static class Hl7OruBuilder
{
    /// <summary>MSH-9 for this builder.</summary>
    public const string MessageType = "ORU^R01";

    /// <summary>Field separator asserted in MSH-1.</summary>
    public const char FieldSeparator = '|';

    /// <summary>MSH-2, the encoding characters.</summary>
    public const string EncodingCharacters = @"^~\&";

    /// <summary>Largest MSH-10 this builder will emit (PS3.5 ST limit is 199).</summary>
    public const int MaxControlIdLength = 199;

    private static readonly string[] AllowedStatuses = { "F", "P", "C" };

    /// <summary>
    /// Renders the message. Returns text terminated by a single <c>\r</c>, ready for MLLP framing.
    /// </summary>
    /// <param name="result">The result to render.</param>
    /// <param name="controlId">Stable identifier for this delivery, placed in MSH-10.</param>
    /// <param name="options">Supplies the sending and receiving applications.</param>
    /// <param name="nowUtc">Timestamp for MSH-7.</param>
    /// <exception cref="ArgumentException">The control id is unusable.</exception>
    /// <exception cref="InvalidOperationException">
    /// The result carries no observation and no note, or asserts a report status this interface does not
    /// recognise.
    /// </exception>
    public static string Build(
        ResultDeliveryDto result,
        string controlId,
        Hl7OutboundOptions options,
        DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(options);

        string control = SanitiseControlId(controlId);
        string status = NormaliseStatus(result.ReportStatus);

        List<ResultObservationDto> observations = result.Observations ?? new List<ResultObservationDto>();
        List<string> notes = result.Notes ?? new List<string>();

        if (observations.Count == 0 && notes.Count == 0)
        {
            // An ORU with no observation and no narrative tells the receiver nothing, and a receiver
            // that treats it as "the report is empty" is entitled to. Fail where it can be seen.
            throw new InvalidOperationException(
                "The result carries no observation and no note, so the message would report nothing.");
        }

        string timestamp = FormatDateTime(nowUtc) ?? string.Empty;
        string accession = (result.AccessionNumber ?? string.Empty).Trim();

        StringBuilder message = new StringBuilder(2048);

        // MSH is written literally: MSH-1 is the separator itself, so it cannot go through the
        // field-numbered builder without shifting every field by one. MSH-9 keeps its own caret
        // because that caret is structure, not text.
        message.Append("MSH").Append(FieldSeparator).Append(EncodingCharacters).Append(FieldSeparator)
               .Append(Hl7Escape.Escape(options.SendingApplication)).Append(FieldSeparator)
               .Append(Hl7Escape.Escape(options.SendingFacility)).Append(FieldSeparator)
               .Append(Hl7Escape.Escape(options.ReceivingApplication)).Append(FieldSeparator)
               .Append(Hl7Escape.Escape(options.ReceivingFacility)).Append(FieldSeparator)
               .Append(timestamp).Append(FieldSeparator)
               .Append(FieldSeparator)
               .Append(MessageType).Append(FieldSeparator)
               .Append(control).Append(FieldSeparator)
               .Append('P').Append(FieldSeparator)
               .Append(Hl7Escape.Escape(options.VersionId))
               .Append('\r');

        message.Append(new Hl7SegmentBuilder("PID")
            .SetNumber(1, 1)
            // PID-3: id^^^assigning authority^identifier type. The components stay separate so the
            // receiver can tell a hospital number from an MRN.
            .SetComponents(3, result.PatientId, string.Empty, string.Empty, result.PatientIdIssuer, "MR")
            .SetComponents(5, result.PatientFamilyName, result.PatientGivenName)
            .Set(7, result.BirthDate)
            .Set(8, result.Sex)
            .Build()).Append('\r');

        message.Append(new Hl7SegmentBuilder("ORC")
            // RE = "observations to follow", which is what a result notification is.
            .Set(1, "RE")
            .Set(2, accession)
            .Set(3, accession)
            .SetComponents(12, result.OrderingProviderFamilyName, result.OrderingProviderGivenName)
            .Build()).Append('\r');

        message.Append(new Hl7SegmentBuilder("OBR")
            .SetNumber(1, 1)
            .Set(2, accession)
            .Set(3, accession)
            .SetComponents(4, result.ProcedureCode, result.ProcedureName)
            .Set(7, FormatDateTime(result.ObservationDateTime))
            .SetComponents(16, result.OrderingProviderFamilyName, result.OrderingProviderGivenName)
            .Set(22, FormatDateTime(result.SignedOn))
            // OBR-25 is where a receiver reads the order-level result status. Leaving it empty makes
            // a final report look preliminary.
            .Set(25, status)
            .SetComponents(32, result.PerformerFamilyName, result.PerformerGivenName)
            .Build()).Append('\r');

        for (int index = 0; index < observations.Count; index++)
        {
            ResultObservationDto observation = observations[index];

            message.Append(new Hl7SegmentBuilder("OBX")
                .SetNumber(1, index + 1)
                .Set(2, NormaliseValueType(observation.ValueType))
                .SetComponents(3, observation.Identifier, observation.Text)
                .Set(5, observation.Value)
                .Set(6, observation.Units)
                .Set(7, observation.ReferenceRange)
                .Set(8, observation.AbnormalFlag)
                // OBX-11 is the observation result status: "F" on the line is what stops a viewer
                // showing the value as preliminary.
                .Set(11, status)
                .Set(14, FormatDateTime(result.ObservationDateTime))
                .Build()).Append('\r');
        }

        for (int index = 0; index < notes.Count; index++)
        {
            message.Append(new Hl7SegmentBuilder("NTE")
                .SetNumber(1, index + 1)
                .Set(3, notes[index])
                .Build()).Append('\r');
        }

        return message.ToString();
    }

    /// <summary>Formats an HL7 TS (second precision) in UTC, or null when there is no value.</summary>
    public static string? FormatDateTime(DateTime? value)
        => value?.ToUniversalTime().ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);

    /// <summary>
    /// Returns the report status if it is one this interface emits, and throws otherwise.
    /// </summary>
    /// <remarks>
    /// Refusing beats defaulting. The alternative — falling back to <c>F</c> when the status is
    /// unrecognised — would mark a preliminary read as final at the receiver, which is the one mistake
    /// in this message with a clinical consequence.
    /// </remarks>
    public static string NormaliseStatus(string? status)
    {
        string trimmed = (status ?? string.Empty).Trim().ToUpperInvariant();

        if (!AllowedStatuses.Contains(trimmed, StringComparer.Ordinal))
        {
            throw new InvalidOperationException(
                "ReportStatus must be F, P or C; found '" + (status ?? "null") +
                "'. A status is not defaulted, because guessing 'final' for a preliminary report is a clinical error.");
        }

        return trimmed;
    }

    /// <summary>
    /// Returns a control id that cannot corrupt the header, or throws when it cannot be made safe.
    /// </summary>
    /// <remarks>
    /// Separators and line breaks are replaced rather than escaped: an escape sequence in MSH-10 would
    /// be echoed back verbatim in MSA-2, and the correlation would then never match.
    /// </remarks>
    public static string SanitiseControlId(string? controlId)
    {
        if (string.IsNullOrWhiteSpace(controlId))
        {
            throw new ArgumentException("A control id is required: an ORU without MSH-10 cannot be acknowledged meaningfully.", nameof(controlId));
        }

        StringBuilder safe = new StringBuilder(controlId.Length);

        foreach (char c in controlId.Trim())
        {
            // Filesystem-hostile characters are replaced too, not only HL7 separators. A real receiver
            // (dcm4che's hl7rcv) stores each message in a file named after MSH-10, and a ':' in the id
            // made it answer a perfectly valid ORU with AR — the first attempt against it proved that.
            // A control id has to survive a parse and a path.
            safe.Append(IsUnsafeInControlId(c) ? '_' : c);
        }

        string sanitised = safe.ToString();

        if (sanitised.Length > MaxControlIdLength)
        {
            // Truncating would make two outbox rows share a control id, and the receiver's dedupe
            // would then drop a real result as a duplicate.
            throw new ArgumentException(
                "The control id exceeds " + MaxControlIdLength + " characters, which HL7 does not allow; refusing to truncate it into a collision.",
                nameof(controlId));
        }

        return sanitised;
    }

    /// <summary>True for characters that break an HL7 header, or a filename derived from one.</summary>
    private static bool IsUnsafeInControlId(char c)
        => c is '|' or '^' or '~' or '&' or '\\' or '\r' or '\n'
            or ':' or '/' or '*' or '?' or '"' or '<' or '>';

    /// <summary>Maps a value type to one this builder emits, defaulting to narrative text.</summary>
    private static string NormaliseValueType(string? valueType)
    {
        string trimmed = (valueType ?? string.Empty).Trim().ToUpperInvariant();

        return trimmed switch
        {
            "ST" => "ST",
            "FT" => "FT",
            "NM" => "NM",
            "CE" => "CE",
            "CWE" => "CWE",
            _ => "TX"
        };
    }
}
