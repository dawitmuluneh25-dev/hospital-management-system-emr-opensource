using System.Collections.Generic;
using DanpheEMR.Contracts.Privacy;
using DanpheEMR.Contracts.Radiology;
using Serilog.Core;
using Serilog.Events;

namespace DanpheEMR.Services.RadiologyIntegration
{
    /// <summary>
    /// Serilog destructuring policy that redacts patient identifiers when an integration DTO is
    /// logged.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Plan §9.4 / <c>references/security-audit.md</c>: log the hash, never the value. The
    /// integration code already logs correlation tokens only, so this policy is the second line of
    /// defence — it protects the day someone writes <c>Log.Information("{@Study}", dto)</c>.
    /// </para>
    /// <para>
    /// It only claims the four integration DTO types. Everything else is untouched, so global
    /// logging behaviour for existing modules does not change.
    /// </para>
    /// </remarks>
    public class RadiologyPhiDestructuringPolicy : IDestructuringPolicy
    {
        /// <inheritdoc />
        public bool TryDestructure(object value, ILogEventPropertyValueFactory propertyValueFactory, out LogEventPropertyValue result)
        {
            result = null;

            StudyRegistrationDto registration = value as StudyRegistrationDto;
            if (registration != null)
            {
                result = new StructureValue(new List<LogEventProperty>
                {
                    Property("StudyInstanceUID", registration.StudyInstanceUID),
                    Property("AccessionNumber", PhiRedactor.CorrelationToken(registration.AccessionNumber)),
                    Property("PatientId", PhiRedactor.CorrelationToken(registration.PatientId)),
                    Property("PatientName", PhiRedactor.RedactPatientName(registration.PatientName)),
                    Property("Modality", registration.Modality),
                    Property("SeriesCount", registration.SeriesCount),
                    Property("InstanceCount", registration.InstanceCount),
                    Property("StorageBackend", registration.StorageBackend),
                    Property("SourceAeTitle", registration.SourceAeTitle),
                    Property("CorrelationId", registration.CorrelationId)
                }, "StudyRegistrationDto");

                return true;
            }

            StudyIndexDto index = value as StudyIndexDto;
            if (index != null)
            {
                result = new StructureValue(new List<LogEventProperty>
                {
                    Property("StudyIndexId", index.StudyIndexId),
                    Property("StudyInstanceUID", index.StudyInstanceUID),
                    Property("AccessionNumber", PhiRedactor.CorrelationToken(index.AccessionNumber)),
                    Property("PatientId", PhiRedactor.CorrelationToken(index.PatientId)),
                    Property("ImagingRequisitionId", index.ImagingRequisitionId),
                    Property("StorageBackend", index.StorageBackend),
                    Property("IsAvailable", index.IsAvailable)
                }, "StudyIndexDto");

                return true;
            }

            UnmatchedStudyDto unmatched = value as UnmatchedStudyDto;
            if (unmatched != null)
            {
                result = new StructureValue(new List<LogEventProperty>
                {
                    Property("UnmatchedId", unmatched.UnmatchedId),
                    Property("StudyInstanceUID", unmatched.StudyInstanceUID),
                    Property("PatientIdRaw", PhiRedactor.CorrelationToken(unmatched.PatientIdRaw)),
                    Property("PatientNameRaw", PhiRedactor.RedactPatientName(unmatched.PatientNameRaw)),
                    Property("AccessionRaw", PhiRedactor.CorrelationToken(unmatched.AccessionRaw)),
                    Property("Reason", unmatched.Reason),
                    Property("ReceivedOn", unmatched.ReceivedOn)
                }, "UnmatchedStudyDto");

                return true;
            }

            UnmatchedLinkRequestDto linkRequest = value as UnmatchedLinkRequestDto;
            if (linkRequest != null)
            {
                result = new StructureValue(new List<LogEventProperty>
                {
                    Property("PatientId", PhiRedactor.CorrelationToken(linkRequest.PatientId)),
                    Property("PatientVisitId", linkRequest.PatientVisitId),
                    Property("ImagingRequisitionId", linkRequest.ImagingRequisitionId),
                    // The reason is operational text, not PHI, and is needed to review a manual link.
                    Property("Reason", linkRequest.Reason)
                }, "UnmatchedLinkRequestDto");

                return true;
            }

            return false;
        }

        private static LogEventProperty Property(string name, object value)
        {
            return new LogEventProperty(name, new ScalarValue(value));
        }
    }
}
