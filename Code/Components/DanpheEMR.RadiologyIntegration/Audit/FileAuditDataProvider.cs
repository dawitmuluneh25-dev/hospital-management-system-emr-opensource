using System;
using System.IO;
using Audit.Core;

namespace DanpheEMR.RadiologyIntegration.Audit
{
    /// <summary>
    /// Writes audit events as one JSON file per event into an explicit directory.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Exists because Audit.NET's own file provider is not in the <c>Audit.Core</c> assembly this
    /// project references, and its fallback behaviour is the real problem: with no provider
    /// configured, events land in the process working directory. Under IIS that is the site root, so
    /// audit files accumulate next to <c>web.config</c> and can be fetched if the directory is
    /// browsable (hand-off finding 15.10).
    /// </para>
    /// <para>
    /// Deliberately minimal: one file per event, no index, no rotation. Retention is an operational
    /// concern and belongs to the deployment, not to this class — the requirement here is only that
    /// the location is explicit and never the working directory.
    /// </para>
    /// </remarks>
    public class FileAuditDataProvider : AuditDataProvider
    {
        private readonly string _directory;

        /// <summary>Creates a provider that writes into <paramref name="directory"/>.</summary>
        /// <param name="directory">Absolute directory; created on first write.</param>
        public FileAuditDataProvider(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory))
            {
                throw new ArgumentException("An audit directory is required.", nameof(directory));
            }

            _directory = directory;
        }

        /// <summary>Directory that receives the event files.</summary>
        public string Directory { get { return _directory; } }

        /// <inheritdoc />
        public override object InsertEvent(AuditEvent auditEvent)
        {
            if (auditEvent == null)
            {
                throw new ArgumentNullException(nameof(auditEvent));
            }

            System.IO.Directory.CreateDirectory(_directory);

            // Timestamp first so a plain directory listing sorts chronologically; the suffix keeps
            // two events in the same second apart.
            string path = Path.Combine(
                _directory,
                string.Format(
                    "{0:yyyyMMddHHmmss}_{1}_{2}.json",
                    DateTime.UtcNow,
                    Sanitize(auditEvent.EventType),
                    Guid.NewGuid().ToString("N")));

            File.WriteAllText(path, auditEvent.ToJson());
            return path;
        }

        /// <inheritdoc />
        public override void ReplaceEvent(object eventId, AuditEvent auditEvent)
        {
            string path = eventId as string;
            if (path == null || auditEvent == null)
            {
                return;
            }

            File.WriteAllText(path, auditEvent.ToJson());
        }

        // GetEvent is not virtual in the Audit.NET version this project references, so the provider is
        // write-only. That is acceptable here: the trail is read by an operator from disk, and the EMR
        // reads nothing back through Audit.NET. Reading it in code would mean parsing the file the
        // provider returned, which the event id already is.

        private static string Sanitize(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return "event";
            }

            var buffer = new char[value.Length];
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                buffer[i] = char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_';
            }

            return new string(buffer);
        }
    }
}
