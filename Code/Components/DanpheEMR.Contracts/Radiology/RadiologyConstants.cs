namespace DanpheEMR.Contracts.Radiology
{
    /// <summary>
    /// Vocabulary shared by the EMR, the gateway and the SPA. Values are the literal strings
    /// written to the database, so they are part of the contract: never rename one without a
    /// data migration.
    /// </summary>
    public static class RadiologyConstants
    {
        /// <summary>Prefix of the accession number when the EMR owns requisition numbering (D1 default).</summary>
        public const string AccessionPrefix = "RAD-";

        /// <summary>Width of the requisition id inside an accession number (<c>RAD-{id:D8}</c>).</summary>
        public const int AccessionNumericWidth = 8;

        /// <summary>Maximum length of a DICOM UI (PS3.5) — used for validation, not truncation.</summary>
        public const int MaxDicomUidLength = 64;

        /// <summary>Storage backend: pixels live in the PACS only (new studies).</summary>
        public const string StorageBackendPacs = "PACS";

        /// <summary>Storage backend: pixels staged in the gateway, awaiting archive.</summary>
        public const string StorageBackendLocal = "LOCAL";

        /// <summary>Storage backend: pre-existing <c>DCM_DicomFiles</c> blob plus disk copy (frozen legacy).</summary>
        public const string StorageBackendLegacyDb = "LEGACY_DB";

        /// <summary>Study↔requisition link established through the modality worklist.</summary>
        public const string LinkSourceMwl = "MWL";

        /// <summary>Study↔requisition link established by a matching accession number.</summary>
        public const string LinkSourceAccession = "ACCESSION";

        /// <summary>Study↔requisition link made by a human resolving an unmatched study.</summary>
        public const string LinkSourceManual = "MANUAL";

        /// <summary>Message direction: inbound to the EMR.</summary>
        public const string DirectionInbound = "IN";

        /// <summary>Message direction: outbound from the EMR.</summary>
        public const string DirectionOutbound = "OUT";

        /// <summary>Protocol tag for DIMSE traffic.</summary>
        public const string ProtocolDimse = "DIMSE";

        /// <summary>Protocol tag for DICOMweb traffic.</summary>
        public const string ProtocolDicomWeb = "DICOMWEB";

        /// <summary>Protocol tag for HL7 v2 over MLLP.</summary>
        public const string ProtocolHl7 = "HL7v2";

        /// <summary>Outbox row awaiting its next attempt.</summary>
        public const string OutboxStatePending = "PENDING";

        /// <summary>Outbox row currently being delivered.</summary>
        public const string OutboxStateSending = "SENDING";

        /// <summary>Outbox row delivered successfully.</summary>
        public const string OutboxStateSent = "SENT";

        /// <summary>Outbox row that exhausted its retries and needs an operator.</summary>
        public const string OutboxStateDeadLettered = "DEAD_LETTER";

        /// <summary>Actor type: a human user acting in the SPA.</summary>
        public const string ActorTypeUser = "USER";

        /// <summary>Actor type: a scheduled/background task inside the EMR.</summary>
        public const string ActorTypeSystem = "SYSTEM";

        /// <summary>Actor type: a machine caller such as the RIG or a RIS.</summary>
        public const string ActorTypeInterface = "INTERFACE";

        /// <summary>Header carrying the correlation id across the EMR↔RIG boundary.</summary>
        public const string CorrelationIdHeader = "X-Correlation-Id";

        /// <summary>
        /// Formats an accession number from a requisition id. The accession is generated once,
        /// at requisition creation, and is never re-derived (it is the join key for every interface).
        /// </summary>
        /// <param name="imagingRequisitionId">Requisition primary key. Must be positive.</param>
        /// <returns><c>RAD-00001234</c> for input 1234.</returns>
        public static string FormatAccession(int imagingRequisitionId)
        {
            if (imagingRequisitionId <= 0)
            {
                throw new System.ArgumentOutOfRangeException(
                    nameof(imagingRequisitionId),
                    imagingRequisitionId,
                    "An accession number can only be derived from a positive requisition id.");
            }

            return AccessionPrefix
                   + imagingRequisitionId.ToString(
                       "D" + AccessionNumericWidth,
                       System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// True when the value looks like a DICOM unique identifier: digits and dots only up to
        /// <see cref="MaxDicomUidLength"/> characters. Used to reject junk before it becomes a key.
        /// </summary>
        public static bool IsPlausibleStudyInstanceUid(string studyInstanceUid)
        {
            if (string.IsNullOrWhiteSpace(studyInstanceUid) || studyInstanceUid.Length > MaxDicomUidLength)
            {
                return false;
            }

            string value = studyInstanceUid.Trim();
            if (value.Length == 0 || value[0] == '.' || value[value.Length - 1] == '.')
            {
                return false;
            }

            bool previousWasDot = false;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c == '.')
                {
                    if (previousWasDot)
                    {
                        return false;
                    }

                    previousWasDot = true;
                    continue;
                }

                if (c < '0' || c > '9')
                {
                    return false;
                }

                previousWasDot = false;
            }

            return true;
        }
    }
}
