using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
using DanpheEMR.Contracts.Radiology;
using DanpheEMR.RadiologyIntegration;

namespace DanpheEMR.RadiologyIntegration.SmokeTest
{
    /// <summary>
    /// Exercises <see cref="RadiologyIntegrationService"/> against a real database so the EF6 model,
    /// the incremental DDL and the documented behaviour are proven together.
    /// </summary>
    /// <remarks>
    /// Prints one PASS/FAIL line per check and exits non-zero on any failure, so it can be used as a
    /// manual gate. Target a scratch database; never a hospital database.
    /// </remarks>
    internal static class Program
    {
        private const string StudyUidMatched = "9.9.9.1.20260101.1";
        private const string StudyUidUnmatched = "9.9.9.1.20260101.2";
        private const int RequisitionId = 1;

        private static int _failures;
        private static int _checks;

        private static int Main(string[] args)
        {
            string connectionString = args.Length > 0
                ? args[0]
                : @"Server=.\SQLEXPRESS;Database=DampheRadIntTest;Integrated Security=True;TrustServerCertificate=True";

            Console.WriteLine("Radiology integration smoke test");
            Console.WriteLine("Target: " + RedactConnectionString(connectionString));
            Console.WriteLine();

            try
            {
                PrepareFixtures(connectionString);

                RadiologyIntegrationService service = new RadiologyIntegrationService(connectionString, false);

                CheckFlags(service);

                StudyRegistrationResultDto matched = service.RegisterStudy(MatchedStudy(), RadiologyActor.Service("radiology-gateway"));
                Check("matched study is created", matched.Created, "Created=" + matched.Created);
                Check("matched study is linked", matched.Matched, "Matched=" + matched.Matched);
                Check("matched study gets the derived accession", AccessionOf(service, StudyUidMatched) == "RAD-00000001",
                    "Accession=" + AccessionOf(service, StudyUidMatched));
                Check("link source is MWL when the requisition came from the worklist",
                    matched.LinkSource == RadiologyConstants.LinkSourceMwl, "LinkSource=" + matched.LinkSource);

                StudyRegistrationResultDto replay = service.RegisterStudy(MatchedStudy(seriesCount: 3), RadiologyActor.Service("radiology-gateway"));
                Check("replay is idempotent on StudyInstanceUID", !replay.Created && replay.StudyIndexId == matched.StudyIndexId,
                    "Created=" + replay.Created + ", StudyIndexId=" + replay.StudyIndexId + " vs " + matched.StudyIndexId);
                Check("replay reconciles series count", SeriesCountOf(service, StudyUidMatched) == 3,
                    "SeriesCount=" + SeriesCountOf(service, StudyUidMatched));

                StudyRegistrationResultDto unmatched = service.RegisterStudy(UnmatchedStudy(), RadiologyActor.Service("radiology-gateway"));
                Check("study without patient identity is not matched", !unmatched.Matched, "Matched=" + unmatched.Matched);
                Check("unmatched study is queued", unmatched.UnmatchedId.HasValue, "UnmatchedId=" + unmatched.UnmatchedId);

                IList<UnmatchedStudyDto> queue = service.GetUnmatched(50);
                Check("worklist shows the queued study",
                    queue.Any(u => u.StudyInstanceUID == StudyUidUnmatched),
                    "QueueCount=" + queue.Count);

                StudyRegistrationResultDto linked = service.LinkUnmatched(
                    unmatched.UnmatchedId.Value,
                    new UnmatchedLinkRequestDto
                    {
                        PatientId = "P-SMOKE-1",
                        ImagingRequisitionId = RequisitionId,
                        Reason = "smoke test: identity confirmed on the request form"
                    },
                    RadiologyActor.User(999, "smoke-test"));

                Check("manual link resolves the entry", linked.Matched, "Matched=" + linked.Matched);
                Check("resolved entry leaves the worklist",
                    !service.GetUnmatched(50).Any(u => u.StudyInstanceUID == StudyUidUnmatched),
                    "still present");

                WorkflowStateDto state = service.GetWorkflowState(RequisitionId);
                Check("workflow history is written", state.Events.Count >= 2, "Events=" + state.Events.Count);
                Check("latest state is STUDY_LINKED", state.CurrentState == "STUDY_LINKED", "State=" + state.CurrentState);
                Check("workflow actor type is recorded",
                    state.Events.Any(e => e.ActorType == RadiologyConstants.ActorTypeInterface)
                    && state.Events.Any(e => e.ActorType == RadiologyConstants.ActorTypeUser),
                    "types=" + string.Join(",", state.Events.Select(e => e.ActorType).Distinct()));

                IntegrationHealthDto health = service.GetHealth();
                Check("health reports a reachable database", health.DatabaseReachable, string.Join("; ", health.Notes));
                Check("health counts the indexed studies", health.StudyCount >= 2, "StudyCount=" + health.StudyCount);
                Check("health reports the master flag as on", health.IntegrationEnabled, "IntegrationEnabled=" + health.IntegrationEnabled);

                ExpectFlagOffRefusal(connectionString, service);

                ExpectValidationRefusal(service);
            }
            catch (Exception ex)
            {
                _failures++;
                Console.WriteLine("FAIL  unexpected exception: " + ex.GetType().Name + ": " + ex.Message);
                Console.WriteLine(ex.StackTrace);
            }
            finally
            {
                Cleanup(connectionString);
            }

            Console.WriteLine();
            Console.WriteLine(_failures == 0
                ? "RESULT: PASS (" + _checks + " checks)"
                : "RESULT: FAIL (" + _failures + " of " + _checks + " checks failed)");

            return _failures == 0 ? 0 : 1;
        }

        // ------------------------------------------------------------------------------------

        private static void CheckFlags(RadiologyIntegrationService service)
        {
            foreach (string flag in RadiologyFlagKeys.All)
            {
                Check("flag is on: " + flag, service.IsEnabled(flag), "reported off");
            }
        }

        private static void ExpectFlagOffRefusal(string connectionString, RadiologyIntegrationService service)
        {
            Execute(connectionString, "UPDATE dbo.CORE_CFG_Parameters SET ParameterValue = '0' WHERE ParameterGroupName = 'Radiology'");

            try
            {
                // A new service instance: the flag cache is per request by design.
                new RadiologyIntegrationService(connectionString, false)
                    .RegisterStudy(MatchedStudy(), RadiologyActor.Service("radiology-gateway"));
                Check("flag off refuses registration", false, "no exception thrown");
            }
            catch (RadiologyIntegrationDisabledException ex)
            {
                Check("flag off refuses registration", ex.FlagKey == RadiologyFlagKeys.IntegrationEnabled,
                    "FlagKey=" + ex.FlagKey);
            }
            finally
            {
                Execute(connectionString, "UPDATE dbo.CORE_CFG_Parameters SET ParameterValue = '1' WHERE ParameterGroupName = 'Radiology'");
            }
        }

        private static void ExpectValidationRefusal(RadiologyIntegrationService service)
        {
            try
            {
                service.RegisterStudy(new StudyRegistrationDto { StudyInstanceUID = "not-a-uid" }, RadiologyActor.System());
                Check("invalid UID is rejected", false, "no exception thrown");
            }
            catch (RadiologyIntegrationValidationException)
            {
                Check("invalid UID is rejected", true);
            }
        }

        private static StudyRegistrationDto MatchedStudy(int seriesCount = 1)
        {
            return new StudyRegistrationDto
            {
                StudyInstanceUID = StudyUidMatched,
                PatientId = "P-SMOKE-1",
                PatientIdIssuer = "SMOKE",
                PatientName = "Test^Patient",
                PatientVisitId = null,
                ImagingRequisitionId = RequisitionId,
                Modality = "CT",
                StudyDate = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Local),
                StudyDescription = "Smoke test CT",
                SeriesCount = seriesCount,
                InstanceCount = 2,
                StorageBackend = RadiologyConstants.StorageBackendPacs,
                PacsAeTitle = "SMOKEPACS",
                SourceAeTitle = "SMOKECT",
                CorrelationId = Guid.NewGuid().ToString("N")
            };
        }

        private static StudyRegistrationDto UnmatchedStudy()
        {
            return new StudyRegistrationDto
            {
                StudyInstanceUID = StudyUidUnmatched,
                // No patient id and no resolvable accession: the study must land in the worklist.
                AccessionNumber = "UNKNOWN-ACCESSION",
                PatientName = "Orphan^Study",
                Modality = "CR",
                StudyDate = new DateTime(2026, 1, 1, 11, 0, 0, DateTimeKind.Local),
                StorageBackend = RadiologyConstants.StorageBackendPacs,
                PacsAeTitle = "SMOKEPACS",
                SourceAeTitle = "SMOKECR",
                CorrelationId = Guid.NewGuid().ToString("N")
            };
        }

        private static string AccessionOf(RadiologyIntegrationService service, string studyUid)
        {
            StudyIndexDto study = service.GetStudy(studyUid);
            return study == null ? "(missing)" : study.AccessionNumber;
        }

        private static int? SeriesCountOf(RadiologyIntegrationService service, string studyUid)
        {
            StudyIndexDto study = service.GetStudy(studyUid);
            return study == null ? null : study.SeriesCount;
        }

        private static void PrepareFixtures(string connectionString)
        {
            // Remove any residue from an interrupted earlier run first: Cleanup also switches the
            // flags off, so it must run before they are turned on here.
            Cleanup(connectionString);

            // Flags on, so the gated paths can be exercised.
            Execute(connectionString, "UPDATE dbo.CORE_CFG_Parameters SET ParameterValue = '1' WHERE ParameterGroupName = 'Radiology'");

            // A requisition the study can be linked to. Guarded, and only valid on a schema where
            // RAD_PatientImagingRequisition has at least these two columns (the scratch database).
            Execute(connectionString,
                "IF NOT EXISTS (SELECT 1 FROM dbo.RAD_PatientImagingRequisition WHERE ImagingRequisitionId = " + RequisitionId + ") " +
                "INSERT INTO dbo.RAD_PatientImagingRequisition (ImagingRequisitionId, PatientId) VALUES (" + RequisitionId + ", 1)");
        }

        private static void Cleanup(string connectionString)
        {
            Execute(connectionString,
                "DELETE FROM dbo.RAD_INT_WorkflowEvent WHERE ImagingRequisitionId = " + RequisitionId + ";" +
                "DELETE FROM dbo.RAD_INT_StudyLink WHERE StudyIndexId IN (SELECT StudyIndexId FROM dbo.RAD_INT_Study WHERE StudyInstanceUID LIKE '9.9.9.%');" +
                "DELETE FROM dbo.RAD_INT_UnmatchedStudy WHERE StudyInstanceUID LIKE '9.9.9.%';" +
                "DELETE FROM dbo.RAD_INT_Study WHERE StudyInstanceUID LIKE '9.9.9.%';" +
                "UPDATE dbo.CORE_CFG_Parameters SET ParameterValue = '0' WHERE ParameterGroupName = 'Radiology';");
        }

        private static void Execute(string connectionString, string sql)
        {
            using (SqlConnection connection = new SqlConnection(connectionString))
            {
                connection.Open();
                using (SqlCommand command = connection.CreateCommand())
                {
                    command.CommandText = sql;
                    command.CommandTimeout = 60;
                    command.ExecuteNonQuery();
                }
            }
        }

        private static void Check(string name, bool passed, string detail = null)
        {
            _checks++;

            if (passed)
            {
                Console.WriteLine("PASS  " + name);
                return;
            }

            _failures++;
            Console.WriteLine("FAIL  " + name + (string.IsNullOrEmpty(detail) ? string.Empty : "  [" + detail + "]"));
        }

        private static string RedactConnectionString(string connectionString)
        {
            try
            {
                SqlConnectionStringBuilder builder = new SqlConnectionStringBuilder(connectionString);
                builder.Password = string.Empty;
                builder.UserID = string.IsNullOrEmpty(builder.UserID) ? string.Empty : "***";
                return builder.ConnectionString;
            }
            catch (Exception)
            {
                return "(unparseable connection string)";
            }
        }
    }
}
