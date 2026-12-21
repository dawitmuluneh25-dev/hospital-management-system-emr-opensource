using System;

namespace DanpheEMR.Contracts.Radiology
{
    /// <summary>
    /// Maps the EMR's imaging-type and procedure names to DICOM modality codes.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This exists because the EMR has no modality column. <c>RAD_MST_ImagingType</c> carries a
    /// <c>ProcedureCoding</c> field that is empty in the shipped database, and the requisition stores
    /// the type as free text written by whoever created the order — this database contains
    /// <c>X-ray</c>, <c>USG</c> and <c>CT-Sacan</c> (sic) for three master rows named
    /// <c>X-RAY</c>, <c>USG</c> and <c>MRI</c>. A modality worklist cannot be built from that without
    /// a rule, and hard-coding the rule at every call site is how two components end up disagreeing
    /// about what a CT is.
    /// </para>
    /// <para>
    /// The rule is deliberately generous on <b>reading</b> and strict on <b>failing</b>: a name that
    /// clearly contains <c>CT</c> is a CT, but a name that matches nothing returns false rather than
    /// defaulting to something plausible. An unmatched order is reported as unmapped instead of being
    /// sent to a scanner that would then file images under the wrong modality.
    /// </para>
    /// <para>
    /// Sites may override any mapping on the gateway (<c>Gateway:Mwl:ModalityOverrides</c>) keyed on
    /// the raw type name, which is why <see cref="WorklistItemDto.ImagingTypeName"/> travels with the
    /// derived code.
    /// </para>
    /// </remarks>
    public static class RadiologyModalityMap
    {
        /// <summary>
        /// Resolves a DICOM modality from an imaging-type name, falling back to the procedure code.
        /// </summary>
        /// <param name="imagingTypeName">The EMR's type name, for example <c>X-ray</c> or <c>CT-Sacan</c>.</param>
        /// <param name="procedureCode">The item's procedure code, used only when the type name maps to nothing.</param>
        /// <param name="modality">The DICOM modality code when this returns true; null otherwise.</param>
        /// <returns>True when a modality was resolved.</returns>
        public static bool TryResolve(string imagingTypeName, string procedureCode, out string modality)
        {
            if (TryResolveSingle(imagingTypeName, out modality))
            {
                return true;
            }

            return TryResolveSingle(procedureCode, out modality);
        }

        /// <summary>Resolves one name. Public so the gateway can reuse the same rule for overrides.</summary>
        /// <param name="name">A free-text type or procedure name.</param>
        /// <param name="modality">The DICOM modality code when this returns true.</param>
        /// <returns>True when the name maps to a modality.</returns>
        public static bool TryResolveSingle(string name, out string modality)
        {
            modality = null;

            if (string.IsNullOrWhiteSpace(name))
            {
                return false;
            }

            string value = Normalise(name);
            if (value.Length == 0)
            {
                return false;
            }

            // Order matters. 'MAMMO' before the generic rules so a mammography room is not read as a
            // plain radiography room, and 'PET' before 'CT' so a PET/CT is not reported as a CT when
            // the name says PET first.
            if (Contains(value, "MAMMO"))
            {
                modality = "MG";
                return true;
            }

            if (Contains(value, "PETCT") || Contains(value, "PET"))
            {
                modality = "PT";
                return true;
            }

            if (Contains(value, "DEXA") || Contains(value, "BMD"))
            {
                modality = "BMD";
                return true;
            }

            if (Contains(value, "FLUORO"))
            {
                modality = "RF";
                return true;
            }

            if (Contains(value, "ANGIO") || Contains(value, "DSA"))
            {
                modality = "XA";
                return true;
            }

            if (Contains(value, "ULTRASOUND") || Contains(value, "SONO") || Contains(value, "USG") || Contains(value, "ECHO"))
            {
                modality = "US";
                return true;
            }

            if (Contains(value, "CT"))
            {
                modality = "CT";
                return true;
            }

            if (Contains(value, "MRI") || value == "MR")
            {
                modality = "MR";
                return true;
            }

            if (Contains(value, "NUCLEAR") || Contains(value, "GAMMA") || value == "NM")
            {
                modality = "NM";
                return true;
            }

            if (Contains(value, "DENTAL") || Contains(value, "INTRAORAL"))
            {
                modality = "IO";
                return true;
            }

            // Radiography last among the named rules: 'XRAY' and 'RADIOGRAPH' are unambiguous, but the
            // bare two-letter codes only win when nothing else matched.
            if (Contains(value, "XRAY") || Contains(value, "RADIOGRAPH"))
            {
                modality = "CR";
                return true;
            }

            switch (value)
            {
                case "CR":
                case "DX":
                case "CT":
                case "MR":
                case "US":
                case "MG":
                case "PT":
                case "NM":
                case "XA":
                case "RF":
                case "BMD":
                case "IO":
                    modality = value;
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Uppercases and drops everything that is not a letter or digit, so <c>X-ray</c>, <c>X RAY</c>
        /// and <c>XRAY</c> are one value and <c>CT-Sacan</c> still reads as a CT.
        /// </summary>
        private static string Normalise(string value)
        {
            char[] buffer = new char[value.Length];
            int length = 0;

            foreach (char c in value)
            {
                if (char.IsLetterOrDigit(c))
                {
                    buffer[length] = char.ToUpperInvariant(c);
                    length++;
                }
            }

            return length == 0 ? string.Empty : new string(buffer, 0, length);
        }

        private static bool Contains(string value, string token)
        {
            return value.IndexOf(token, StringComparison.Ordinal) >= 0;
        }
    }
}
