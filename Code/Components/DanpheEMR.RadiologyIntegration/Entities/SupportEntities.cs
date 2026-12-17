using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace DanpheEMR.RadiologyIntegration.Entities
{
    /// <summary>
    /// Registry of applied incremental scripts (<c>RAD_INT_SchemaVersion</c>).
    /// </summary>
    /// <remarks>
    /// There are no EF migrations in this repository (decision DT-4). Each script under
    /// <c>Database/Incremental/</c> is idempotent and records its own application here, so a
    /// reviewer can tell which scripts have run against a given database.
    /// </remarks>
    [Table("RAD_INT_SchemaVersion")]
    public class RadiologyIntegrationSchemaVersion
    {
        /// <summary>Script file name, for example <c>RAD_INT_001_tables.sql</c>.</summary>
        [Key]
        [StringLength(200)]
        public string ScriptName { get; set; }

        /// <summary>UTC time the script was applied.</summary>
        [Column(TypeName = "datetime2")]
        public DateTime AppliedOn { get; set; }

        /// <summary>Login that applied it (<c>SUSER_SNAME()</c>).</summary>
        [StringLength(128)]
        public string AppliedBy { get; set; }

        /// <summary>SHA-256 of the script at apply time, so an edited script is detectable.</summary>
        [StringLength(64)]
        public string Checksum { get; set; }
    }

    /// <summary>
    /// Read-only view of the <c>CORE_CFG_Parameters</c> rows that hold the integration flags.
    /// </summary>
    /// <remarks>
    /// Only the three columns the flag reader needs are mapped. The rest of the table is nullable,
    /// so a partial projection is safe and keeps this project independent of
    /// <c>DanpheEMR.ServerModel</c> (which declares the same table as <c>AdminParametersModel</c>).
    /// This class is never written through.
    /// </remarks>
    [Table("CORE_CFG_Parameters")]
    public class RadiologyIntegrationCfgParameter
    {
        /// <summary>Primary key.</summary>
        [Key]
        public int ParameterId { get; set; }

        /// <summary>Parameter group; the integration owns the <c>Radiology</c> group (varchar(100) in the deployed schema).</summary>
        [StringLength(100)]
        public string ParameterGroupName { get; set; }

        /// <summary>Parameter name; see <c>RadiologyFlagKeys</c> (varchar(200) in the deployed schema).</summary>
        [StringLength(200)]
        public string ParameterName { get; set; }

        /// <summary><c>0</c>/<c>1</c> (or true/false) for a boolean flag.</summary>
        [StringLength(512)]
        public string ParameterValue { get; set; }
    }
}
