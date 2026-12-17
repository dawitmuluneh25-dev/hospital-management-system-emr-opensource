using System;
using System.Security.Cryptography;
using System.Text;

namespace DanpheEMR.Contracts.Privacy
{
    /// <summary>
    /// Turns patient identifiers into stable, non-reversible correlation tokens for logs.
    /// </summary>
    /// <remarks>
    /// Rule from plan §9.4 / <c>references/security-audit.md</c>: log the hash, never the value.
    /// The token is deterministic so a log line can still be correlated with a database row by
    /// someone who already has the identifier, but reading the log alone does not disclose PHI.
    /// <para>
    /// This is a logging aid, not encryption. It does not protect a payload, and it must never be
    /// used to store a message body.
    /// </para>
    /// </remarks>
    public static class PhiRedactor
    {
        /// <summary>Replacement text used when a value is redacted without a correlation token.</summary>
        public const string Mask = "[redacted]";

        /// <summary>Truncated token length: 64 bits of SHA-256, enough to correlate, short enough to read.</summary>
        private const int TokenLength = 16;

        private const string NullPlaceholder = "[null]";
        private const string EmptyPlaceholder = "[empty]";

        /// <summary>
        /// Returns a deterministic correlation token for a patient-identifying value.
        /// </summary>
        /// <param name="value">Identifier to tokenise (patient id, name, accession number).</param>
        /// <returns><c>#</c> plus 16 lowercase hex characters, or <c>[null]</c>/<c>[empty]</c>.</returns>
        public static string CorrelationToken(string value)
        {
            if (value == null)
            {
                return NullPlaceholder;
            }

            string trimmed = value.Trim();
            if (trimmed.Length == 0)
            {
                return EmptyPlaceholder;
            }

            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(trimmed.ToUpperInvariant()));
                StringBuilder sb = new StringBuilder(TokenLength + 1);
                sb.Append('#');
                for (int i = 0; i < TokenLength / 2; i++)
                {
                    sb.Append(hash[i].ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
                }

                return sb.ToString();
            }
        }

        /// <summary>True when the string already looks like a token produced by this class.</summary>
        public static bool IsCorrelationToken(string value)
        {
            if (string.IsNullOrEmpty(value) || value[0] != '#' || value.Length != TokenLength + 1)
            {
                return false;
            }

            for (int i = 1; i < value.Length; i++)
            {
                char c = value[i];
                bool isHex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f');
                if (!isHex)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Redacts a free-text field entirely, keeping a correlation token for traceability.</summary>
        /// <param name="value">Value to redact.</param>
        /// <returns><c>[redacted]#1a2b…</c>.</returns>
        public static string Redact(string value)
        {
            return Mask + CorrelationToken(value);
        }

        /// <summary>
        /// Redacts a DICOM patient name of the form <c>Family^Given^Middle</c>, keeping only the
        /// family-name initial so a support engineer can tell two people apart without reading a name.
        /// </summary>
        /// <param name="dicomPatientName">Value as received on the wire.</param>
        /// <returns><c>K****^[redacted]</c>-style string.</returns>
        public static string RedactPatientName(string dicomPatientName)
        {
            if (string.IsNullOrWhiteSpace(dicomPatientName))
            {
                return CorrelationToken(dicomPatientName);
            }

            string family = dicomPatientName.Trim().Split('^')[0];
            if (family.Length == 0)
            {
                return CorrelationToken(dicomPatientName);
            }

            return family.Substring(0, 1).ToUpperInvariant() + new string('*', Math.Min(4, family.Length));
        }
    }
}
