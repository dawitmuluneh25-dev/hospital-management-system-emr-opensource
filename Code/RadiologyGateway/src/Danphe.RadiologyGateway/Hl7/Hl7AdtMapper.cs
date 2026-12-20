using DanpheEMR.Contracts.Radiology;

namespace Danphe.RadiologyGateway.Hl7;

/// <summary>
/// Maps a parsed HL7 <c>ADT</c> message onto the transport-neutral contracts DTO the EMR accepts.
/// </summary>
/// <remarks>
/// Pure and separate from the listener on purpose: this is the only place HL7 field numbers become
/// meaning, so it is reviewable against the interface specification in one screen and testable without
/// a socket. Values are copied as received - converting an HL7 date here would put normalisation in two
/// places, and the second one is always the one that gets forgotten.
/// </remarks>
public static class Hl7AdtMapper
{
    /// <summary>Message code this mapper handles.</summary>
    public const string MessageCode = "ADT";

    /// <summary>True when the message is an ADT (any trigger: A01, A04, A08, A40 ...).</summary>
    public static bool IsAdt(Hl7Message message)
    {
        ArgumentNullException.ThrowIfNull(message);
        return string.Equals(message.MessageCode, MessageCode, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Builds the DTO. Missing segments and fields become empty strings rather than exceptions: an ADT
    /// with no PID is still a message the EMR should record, so that somebody can see it arrived wrong.
    /// </summary>
    public static AdtMessageDto ToDto(Hl7Message message, string payloadRef, DateTime receivedOnUtc)
    {
        ArgumentNullException.ThrowIfNull(message);

        Hl7Segment? pid = message.Segment("PID");

        return new AdtMessageDto
        {
            ControlId = message.ControlId,
            MessageType = message.MessageType,
            VersionId = message.VersionId,
            SendingApplication = message.SendingApplication,
            SendingFacility = message.SendingFacility,

            // PID-3 is a CX: id^checkdigit^checkdigit scheme^assigning authority^id type.
            PatientId = pid?.Component(3, 1) ?? string.Empty,
            PatientIdIssuer = pid?.Component(3, 4) ?? string.Empty,

            PatientName = pid?.Field(5) ?? string.Empty,
            BirthDate = pid?.Field(7) ?? string.Empty,
            Sex = pid?.Field(8) ?? string.Empty,

            ReceivedOn = receivedOnUtc,
            PayloadRef = payloadRef ?? string.Empty
        };
    }
}
