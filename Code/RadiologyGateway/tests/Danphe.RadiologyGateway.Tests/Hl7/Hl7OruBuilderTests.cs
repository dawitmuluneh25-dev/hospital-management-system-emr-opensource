using Danphe.RadiologyGateway.Configuration;
using Danphe.RadiologyGateway.Hl7;
using DanpheEMR.Contracts.Radiology;
using Xunit;

namespace Danphe.RadiologyGateway.Tests.Hl7;

/// <summary>
/// Outbound ORU^R01 rendering. The tests concentrate on the mistakes that are invisible in a log and
/// expensive in a hospital: a field in the wrong position, a report body that shifts every field after
/// it, and a status that defaults to "final" because nobody checked it.
/// </summary>
public sealed class Hl7OruBuilderTests
{
    private static readonly DateTime Now = new(2026, 12, 20, 21, 45, 0, DateTimeKind.Utc);

    [Fact]
    public void Message_starts_with_MSH_and_ends_with_one_CR()
    {
        string message = Build(Sample());

        Assert.StartsWith("MSH|^~\\&|", message, StringComparison.Ordinal);
        Assert.EndsWith("\r", message, StringComparison.Ordinal);
        Assert.DoesNotContain("\r\r", message, StringComparison.Ordinal);
        Assert.DoesNotContain("\n", message, StringComparison.Ordinal);
    }

    [Fact]
    public void MSH_carries_the_message_type_the_control_id_and_the_version()
    {
        string msh = Segments(Build(Sample(), "OUTBOX-77")).First(s => s.StartsWith("MSH", StringComparison.Ordinal));
        string[] fields = msh.Split('|');

        // fields[8] is MSH-9, fields[9] is MSH-10, fields[11] is MSH-12 (MSH-1 is the separator itself).
        Assert.Equal("ORU^R01", fields[8]);
        Assert.Equal("OUTBOX-77", fields[9]);
        Assert.Equal("2.5.1", fields[11]);
        Assert.Equal("DANPHE_RIG", fields[2]);
        Assert.Equal("RIS", fields[4]);
    }

    [Fact]
    public void OBX_places_value_type_value_and_status_in_their_own_fields()
    {
        ResultDeliveryDto result = Sample();
        result.Observations = new List<ResultObservationDto>
        {
            new()
            {
                Identifier = "CREAT",
                Text = "Creatinine",
                ValueType = "NM",
                Value = "1.2",
                Units = "mg/dL",
                ReferenceRange = "0.6-1.3",
                AbnormalFlag = "N"
            }
        };

        string obx = Segments(Build(result)).First(s => s.StartsWith("OBX", StringComparison.Ordinal));
        string[] fields = obx.Split('|');

        Assert.Equal("1", fields[1]);        // OBX-1 set id
        Assert.Equal("NM", fields[2]);       // OBX-2 value type
        Assert.Equal("CREAT^Creatinine", fields[3]); // OBX-3 identifier
        Assert.Equal("1.2", fields[5]);      // OBX-5 value
        Assert.Equal("mg/dL", fields[6]);    // OBX-6 units
        Assert.Equal("0.6-1.3", fields[7]);  // OBX-7 reference range
        Assert.Equal("N", fields[8]);        // OBX-8 abnormal flag
        Assert.Equal("F", fields[11]);       // OBX-11 result status
    }

    [Fact]
    public void A_report_body_full_of_separators_does_not_shift_the_fields_after_it()
    {
        ResultDeliveryDto result = Sample();
        result.Observations = new List<ResultObservationDto>
        {
            new()
            {
                Identifier = "IMPRESSION",
                Text = "Impression",
                ValueType = "TX",
                // Every HL7 separator, plus a backslash, in one deliberately hostile value.
                Value = "Mild | uptake ^ in ~ the & gland \\ noted"
            }
        };

        string obx = Segments(Build(result)).First(s => s.StartsWith("OBX", StringComparison.Ordinal));
        string[] fields = obx.Split('|');

        Assert.Equal(15, fields.Length);            // nothing was added by the value
        Assert.Equal(@"Mild \F\ uptake \S\ in \R\ the \T\ gland \E\ noted", fields[5]);
        // The status must still be where a receiver reads it, not pushed along by the free text.
        Assert.Equal("F", fields[11]);
    }

    [Fact]
    public void A_line_break_in_a_note_becomes_the_HL7_escape()
    {
        ResultDeliveryDto result = Sample();
        result.Observations = new List<ResultObservationDto> { new() { Text = "Line", Value = "ok" } };
        result.Notes = new List<string> { "First line\r\nSecond line" };

        string nte = Segments(Build(result)).First(s => s.StartsWith("NTE", StringComparison.Ordinal));

        Assert.Contains(Hl7Escape.LineBreak, nte, StringComparison.Ordinal);
        Assert.DoesNotContain("\rFirst", nte, StringComparison.Ordinal);
    }

    [Fact]
    public void Patient_name_components_stay_separate_but_a_caret_inside_one_is_escaped()
    {
        ResultDeliveryDto result = Sample();
        result.PatientFamilyName = "O'Brien^Jr";
        result.PatientGivenName = "Jane";

        string pid = Segments(Build(result)).First(s => s.StartsWith("PID", StringComparison.Ordinal));
        string[] fields = pid.Split('|');

        // PID-5: the injected caret is escaped, so the field still has exactly two components.
        Assert.Equal(@"O'Brien\S\Jr^Jane", fields[5]);
    }

    [Fact]
    public void Accession_appears_in_ORC_and_OBR_and_status_reaches_OBR_25()
    {
        string[] segments = Segments(Build(Sample()));

        string[] orc = segments.First(s => s.StartsWith("ORC", StringComparison.Ordinal)).Split('|');
        string[] obr = segments.First(s => s.StartsWith("OBR", StringComparison.Ordinal)).Split('|');

        Assert.Equal("RE", orc[1]);
        Assert.Equal("RAD-00000042", orc[2]);
        Assert.Equal("RAD-00000042", orc[3]);
        Assert.Equal("RAD-00000042", obr[2]);
        Assert.Equal("RAD-00000042", obr[3]);
        Assert.Equal("CT^CT Abdomen", obr[4]);
        Assert.Equal("F", obr[25]);
    }

    [Fact]
    public void No_PV1_is_invented_when_there_is_no_visit()
    {
        string message = Build(Sample());

        Assert.DoesNotContain("PV1", message, StringComparison.Ordinal);
    }

    [Fact]
    public void Timestamps_are_UTC_to_the_second()
    {
        string[] obr = Segments(Build(Sample())).First(s => s.StartsWith("OBR", StringComparison.Ordinal)).Split('|');

        Assert.Equal("20261220120000", obr[7]);
        Assert.Equal("20261220214500", obr[22]);
    }

    [Fact]
    public void An_unknown_report_status_is_refused_rather_than_defaulted_to_final()
    {
        ResultDeliveryDto result = Sample();
        result.ReportStatus = "Z";

        InvalidOperationException ex = Assert.Throws<InvalidOperationException>(() => Build(result));

        Assert.Contains("F, P or C", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_result_with_no_observation_and_no_note_is_refused()
    {
        ResultDeliveryDto result = Sample();
        result.Observations = new List<ResultObservationDto>();
        result.Notes = new List<string>();

        Assert.Throws<InvalidOperationException>(() => Build(result));
    }

    [Fact]
    public void Control_id_separators_are_replaced_so_MSA_2_can_still_match()
    {
        // Both classes of character matter, and the second was found the hard way: dcm4che's hl7rcv
        // names the stored file after MSH-10, so a ':' in the id made it reject a valid ORU with AR.
        string msh = Segments(Build(Sample(), "A^B|C~D&E\\F:G/H*I?J\"K<L>M"))
            .First(s => s.StartsWith("MSH", StringComparison.Ordinal));

        string[] fields = msh.Split('|');

        Assert.Equal("A_B_C_D_E_F_G_H_I_J_K_L_M", fields[9]);
        Assert.DoesNotContain(
            fields[9],
            Path.GetInvalidFileNameChars().Select(c => c.ToString()),
            StringComparer.Ordinal);
    }

    [Fact]
    public void An_over_long_control_id_is_refused_instead_of_truncated_into_a_collision()
    {
        string controlId = new string('K', Hl7OruBuilder.MaxControlIdLength + 1);

        ArgumentException ex = Assert.Throws<ArgumentException>(() => Build(Sample(), controlId));

        Assert.Contains("refusing to truncate", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_unknown_value_type_falls_back_to_narrative_text()
    {
        ResultDeliveryDto result = Sample();
        result.Observations = new List<ResultObservationDto>
        {
            new() { Identifier = "X", Text = "X", ValueType = "ZZZ", Value = "v" }
        };

        string[] obx = Segments(Build(result)).First(s => s.StartsWith("OBX", StringComparison.Ordinal)).Split('|');

        Assert.Equal("TX", obx[2]);
    }

    [Fact]
    public void Preliminary_and_corrected_statuses_survive_to_the_wire()
    {
        foreach (string status in new[] { "P", "C" })
        {
            ResultDeliveryDto result = Sample();
            result.ReportStatus = status;

            string[] obr = Segments(Build(result)).First(s => s.StartsWith("OBR", StringComparison.Ordinal)).Split('|');
            string[] obx = Segments(Build(result)).First(s => s.StartsWith("OBX", StringComparison.Ordinal)).Split('|');

            Assert.Equal(status, obr[25]);
            Assert.Equal(status, obx[11]);
        }
    }

    // ------------------------------------------------------------------------------------

    private static string Build(ResultDeliveryDto result, string controlId = "OUTBOX-1")
        => Hl7OruBuilder.Build(result, controlId, Options(), Now);

    private static Hl7OutboundOptions Options() => new()
    {
        Enabled = true,
        Host = "127.0.0.1",
        ReceivingApplication = "RIS",
        ReceivingFacility = "RISFAC",
        SendingApplication = "DANPHE_RIG",
        SendingFacility = "DANPHE",
        VersionId = "2.5.1"
    };

    private static string[] Segments(string message)
        => message.Split('\r', StringSplitOptions.RemoveEmptyEntries);


    private static ResultDeliveryDto Sample() => new()
    {
        AccessionNumber = "RAD-00000042",
        StudyInstanceUID = "1.2.826.0.1.3680043.10.9991.7",
        PatientId = "P-1001",
        PatientIdIssuer = "DANPHE",
        PatientFamilyName = "Doe",
        PatientGivenName = "Jane",
        BirthDate = "19800101",
        Sex = "F",
        OrderingProviderFamilyName = "Smith",
        OrderingProviderGivenName = "Alan",
        ProcedureCode = "CT",
        ProcedureName = "CT Abdomen",
        ObservationDateTime = new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc),
        ReportStatus = "F",
        SignedOn = new DateTime(2026, 12, 20, 21, 45, 0, DateTimeKind.Utc),
        PerformerFamilyName = "Rao",
        PerformerGivenName = "Meera",
        Observations = new List<ResultObservationDto>
        {
            new()
            {
                Identifier = "IMPRESSION",
                Text = "Impression",
                ValueType = "TX",
                Value = "No acute abnormality."
            }
        },
        Notes = new List<string> { "Reported by Dr Rao." }
    };
}
