using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using DanpheEMR.ServerModel;
using Newtonsoft.Json;

namespace DanpheEMR.LegacyDicomContractTest
{
    /// <summary>
    /// Freezes the legacy DICOM ingest contract so the PACS/RIS programme cannot break it silently.
    /// </summary>
    /// <remarks>
    /// Checks fall into three groups: the payload still deserialises into <see cref="DicomWrapperVM"/>
    /// with every field intact; the models' property names and types match the checked-in snapshot; and
    /// the controller source still declares the route, base class, action signature and top-level
    /// "fileData" key that modalities depend on. Exit code is the number of failed checks.
    /// Pass --write-snapshot to regenerate the snapshot after an intentional contract change.
    /// </remarks>
    internal static class Program
    {
        private static int _checks;
        private static readonly List<string> Failures = new List<string>();

        private static int Main(string[] args)
        {
            string repoRoot = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal))
                              ?? Directory.GetCurrentDirectory();
            bool writeSnapshot = args.Any(a => a.Equals("--write-snapshot", StringComparison.OrdinalIgnoreCase));

            string fixtureDir = Path.Combine(repoRoot, "Code", "Utilities", "LegacyDicomContractTest", "Fixtures");
            string payloadPath = Path.Combine(fixtureDir, "legacy-dicom-post.payload.json");
            string snapshotPath = Path.Combine(fixtureDir, "legacy-dicom-contract.json");
            string controllerPath = Path.Combine(repoRoot, "Code", "Websites", "DanpheEMR", "Controllers",
                "DicomViewer", "DicomController.cs");

            Console.WriteLine("repo: " + repoRoot);
            Console.WriteLine();

            Console.WriteLine("== 1. payload contract ==");
            CheckPayload(payloadPath);

            Console.WriteLine();
            Console.WriteLine("== 2. model shape ==");
            CheckShape(snapshotPath, writeSnapshot);

            Console.WriteLine();
            Console.WriteLine("== 3. controller contract ==");
            CheckController(controllerPath);

            Console.WriteLine();
            if (Failures.Count == 0)
            {
                Console.WriteLine("RESULT: PASS (" + _checks + " checks)");
                return 0;
            }

            Console.WriteLine("RESULT: FAIL (" + Failures.Count + " of " + _checks + ")");
            foreach (string failure in Failures)
            {
                Console.WriteLine("  - " + failure);
            }

            return Failures.Count;
        }

        // ---------------------------------------------------------------- 1. payload

        private static void CheckPayload(string payloadPath)
        {
            if (!File.Exists(payloadPath))
            {
                Check("payload fixture exists", false, payloadPath);
                return;
            }

            string json = File.ReadAllText(payloadPath);
            DicomWrapperVM payload;
            try
            {
                payload = JsonConvert.DeserializeObject<DicomWrapperVM>(json);
            }
            catch (Exception ex)
            {
                Check("payload deserialises into DicomWrapperVM", false, ex.GetType().Name + ": " + ex.Message);
                return;
            }

            Check("payload deserialises into DicomWrapperVM", payload != null, "null result");

            // A rename anywhere below turns into a silent null here, which is exactly what a modality
            // would experience - so every field is asserted by value, not by presence in the file.
            Check("PatientStudy.PatientId survives", payload.PatientStudy != null && payload.PatientStudy.PatientId == "PAT-000001",
                payload.PatientStudy == null ? "PatientStudy null" : "PatientId=" + payload.PatientStudy.PatientId);
            Check("PatientStudy.PatientName survives", payload.PatientStudy != null && payload.PatientStudy.PatientName == "SHARMA^RAM");
            Check("PatientStudy.StudyInstanceUID survives (join key)",
                payload.PatientStudy != null && payload.PatientStudy.StudyInstanceUID == "1.2.826.0.1.3680043.10.1234.1");
            Check("PatientStudy.Modality survives", payload.PatientStudy != null && payload.PatientStudy.Modality == "CT");
            Check("PatientStudy.StudyDate survives as a date",
                payload.PatientStudy != null && payload.PatientStudy.StudyDate.HasValue);

            Check("SeriesInfo.SeriesInstanceUID survives (idempotency key)",
                payload.SeriesInfo != null && payload.SeriesInfo.SeriesInstanceUID == "1.2.826.0.1.3680043.10.1234.1.1");

            Check("FileInfo.SOPInstanceUID survives", payload.FileInfo != null
                && payload.FileInfo.SOPInstanceUID == "1.2.826.0.1.3680043.10.1234.1.1.1");
            Check("FileInfo.ROWGUID survives as a Guid", payload.FileInfo != null
                && payload.FileInfo.ROWGUID == Guid.Parse("6f9619ff-8b86-d011-b42d-00c04fc964ff"));
            Check("FileInfo.FileBinaryData base64 decodes to 10 bytes", payload.FileInfo != null
                && payload.FileInfo.FileBinaryData != null && payload.FileInfo.FileBinaryData.Length == 10);

            Check("wrapper FileBytes base64 decodes to 10 bytes", payload.FileBytes != null && payload.FileBytes.Length == 10);
            Check("wrapper keeps all four members",
                payload.PatientStudy != null && payload.SeriesInfo != null && payload.FileInfo != null && payload.FileBytes != null);
        }

        // ---------------------------------------------------------------- 2. model shape

        private static void CheckShape(string snapshotPath, bool writeSnapshot)
        {
            SortedDictionary<string, List<string>> actual = new SortedDictionary<string, List<string>>(StringComparer.Ordinal)
            {
                { "DicomWrapperVM", Describe(typeof(DicomWrapperVM)) },
                { "PatientStudyModel", Describe(typeof(PatientStudyModel)) },
                { "SeriesInfoModel", Describe(typeof(SeriesInfoModel)) },
                { "DicomFileInfoModel", Describe(typeof(DicomFileInfoModel)) }
            };

            if (writeSnapshot)
            {
                File.WriteAllText(snapshotPath, JsonConvert.SerializeObject(actual, Formatting.Indented));
                Console.WriteLine("snapshot written: " + snapshotPath);
                return;
            }

            if (!File.Exists(snapshotPath))
            {
                Check("contract snapshot exists", false, snapshotPath);
                return;
            }

            SortedDictionary<string, List<string>> expected =
                JsonConvert.DeserializeObject<SortedDictionary<string, List<string>>>(File.ReadAllText(snapshotPath));

            foreach (KeyValuePair<string, List<string>> type in actual)
            {
                List<string> frozen;
                if (expected == null || !expected.TryGetValue(type.Key, out frozen))
                {
                    Check(type.Key + " is in the snapshot", false, "type missing from snapshot");
                    continue;
                }

                List<string> added = type.Value.Except(frozen).ToList();
                List<string> removed = frozen.Except(type.Value).ToList();

                bool ok = added.Count == 0 && removed.Count == 0;
                string detail = string.Empty;
                if (added.Count > 0)
                {
                    detail += "added: " + string.Join(", ", added) + " ";
                }

                if (removed.Count > 0)
                {
                    detail += "removed/renamed: " + string.Join(", ", removed);
                }

                Check(type.Key + " shape is unchanged (" + frozen.Count + " members)", ok, detail.Trim());
            }
        }

        private static List<string> Describe(Type type)
        {
            return type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Select(p => p.Name + ":" + p.PropertyType.Name)
                .OrderBy(s => s, StringComparer.Ordinal)
                .ToList();
        }

        // ---------------------------------------------------------------- 3. controller

        private static void CheckController(string controllerPath)
        {
            if (!File.Exists(controllerPath))
            {
                Check("controller source exists", false, controllerPath);
                return;
            }

            string source = File.ReadAllText(controllerPath);

            Check("[Route(\"api/Dicom\")] is declared, exactly once",
                Regex.Matches(source, Regex.Escape("[Route(\"api/Dicom\")]")).Count == 1);

            Check("DicomController still derives from CommonController",
                Regex.IsMatch(source, @"class\s+DicomController\s*:\s*CommonController"));

            Check("a parameterless [HttpPost] action named Post still exists",
                Regex.IsMatch(source, @"\[HttpPost\][\s\S]{0,200}?public\s+string\s+Post\s*\(\s*\)"));

            Check("exactly one [HttpPost] action (no silent second ingest route)",
                Regex.Matches(source, Regex.Escape("[HttpPost]")).Count == 1,
                "found " + Regex.Matches(source, Regex.Escape("[HttpPost]")).Count);

            Check("the top-level \"fileData\" key is still read from the body",
                source.Contains("obj[\"fileData\"]"));

            Check("the ingest still parses the body into DicomWrapperVM",
                Regex.IsMatch(source, @"DeserializeObject<DicomWrapperVM>"));

            Check("the response is still the house envelope DanpheHTTPResponse",
                source.Contains("DanpheHTTPResponse<object>"));
        }

        // ---------------------------------------------------------------- plumbing

        private static void Check(string name, bool ok, string detail = null)
        {
            _checks++;
            if (ok)
            {
                Console.WriteLine("PASS  " + name);
                return;
            }

            Failures.Add(name + (string.IsNullOrEmpty(detail) ? string.Empty : " [" + detail + "]"));
            Console.WriteLine("FAIL  " + name + (string.IsNullOrEmpty(detail) ? string.Empty : "  [" + detail + "]"));
        }
    }
}
