using System;
using System.Data.Entity;
using System.IO;
using Audit.Core;
using Audit.EntityFramework;
using DanpheEMR.RadiologyIntegration.Audit;
using DanpheEMR.RadiologyIntegration.Entities;

namespace DanpheEMR.RadiologyIntegration
{
    /// <summary>
    /// DbContext for the additive <c>RAD_INT_*</c> tables.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Derives from <see cref="AuditDbContext"/> on purpose: <c>RadiologyDbContext</c> and
    /// <c>DicomDbContext</c> derive from plain <see cref="DbContext"/>, so nothing in radiology is
    /// audited today. Do not "fix" those two — that changes existing behaviour; the new context is
    /// audited instead (plan §9.5).
    /// </para>
    /// <para>
    /// Audit is opt-in per entity (<see cref="AuditIncludeAttribute"/>), which keeps the audit
    /// payload limited to rows that change clinical meaning.
    /// </para>
    /// <para>
    /// The database initializer is disabled: the schema comes from idempotent scripts under
    /// <c>Database/Incremental/</c> (DT-4), never from EF.
    /// </para>
    /// </remarks>
    [AuditDbContext(Mode = AuditOptionMode.OptIn)]
    public class RadiologyIntegrationDbContext : AuditDbContext
    {
        /// <summary>Index of known studies.</summary>
        public DbSet<RadiologyIntegrationStudy> Studies { get; set; }

        /// <summary>Study↔requisition/report links with provenance.</summary>
        public DbSet<RadiologyIntegrationStudyLink> StudyLinks { get; set; }

        /// <summary>Studies that could not be matched to a patient/order.</summary>
        public DbSet<RadiologyIntegrationUnmatchedStudy> UnmatchedStudies { get; set; }

        /// <summary>Inbound/outbound interface log.</summary>
        public DbSet<RadiologyIntegrationMessageLog> MessageLog { get; set; }

        /// <summary>Durable outbound queue.</summary>
        public DbSet<RadiologyIntegrationOutbox> Outbox { get; set; }

        /// <summary>Workflow/ATNA events.</summary>
        public DbSet<RadiologyIntegrationWorkflowEvent> WorkflowEvents { get; set; }

        /// <summary>Study-scoped viewer tokens.</summary>
        public DbSet<RadiologyIntegrationViewerToken> ViewerTokens { get; set; }

        /// <summary>PACS/RIS/modality endpoint registry.</summary>
        public DbSet<RadiologyIntegrationEndpoint> Endpoints { get; set; }

        /// <summary>Poison messages awaiting operator replay.</summary>
        public DbSet<RadiologyIntegrationDeadLetter> DeadLetters { get; set; }

        /// <summary>Received revisions of external results, one row per ORU^R01 that was not a duplicate.</summary>
        public DbSet<RadiologyInboundReport> InboundReports { get; set; }

        /// <summary>Applied incremental-script registry.</summary>
        public DbSet<RadiologyIntegrationSchemaVersion> SchemaVersions { get; set; }

        /// <summary>Read-only projection of the integration feature flags.</summary>
        public DbSet<RadiologyIntegrationCfgParameter> CfgParameters { get; set; }

        static RadiologyIntegrationDbContext()
        {
            // Schema is script-managed. Never let EF try to create or migrate anything.
            Database.SetInitializer<RadiologyIntegrationDbContext>(null);
        }

        /// <summary>
        /// Directory that receives this context's audit trail. Anchored to the application base
        /// directory, never the working directory.
        /// </summary>
        private static readonly string AuditDirectory = Path.Combine(
            AppDomain.CurrentDomain.BaseDirectory, "Logs", "radiology-audit");

        /// <summary>Creates the context over an EMR connection string.</summary>
        /// <param name="connectionString">Connection string resolved from configuration by the host.</param>
        public RadiologyIntegrationDbContext(string connectionString) : base(connectionString)
        {
            // Same posture as the module DbContexts, but with proxies off: these entities have no
            // navigation properties, and proxy objects would leak into audit serialisation.
            this.Configuration.LazyLoadingEnabled = false;
            this.Configuration.ProxyCreationEnabled = false;

            // Audit.NET's default file provider writes {yyyyMMddHHmmss}_{ticks}.json into the current
            // working directory. Under IIS that is the site root, so audit events would pile up beside
            // web.config and be fetchable if the folder is browsable. Point the sink at an explicit,
            // application-owned folder instead (hand-off finding 15.10). Setting it per context keeps
            // the change local: Audit.Core.Configuration is process-wide and shared with other modules.
            this.AuditDataProvider = new FileAuditDataProvider(AuditDirectory);
        }

        /// <inheritdoc />
        protected override void OnModelCreating(DbModelBuilder modelBuilder)
        {
            // Table names match the DDL exactly; entity properties already match column names, so
            // only the pieces EF would otherwise guess differently are declared here.
            modelBuilder.Entity<RadiologyIntegrationStudy>().ToTable("RAD_INT_Study");
            modelBuilder.Entity<RadiologyIntegrationStudyLink>().ToTable("RAD_INT_StudyLink");
            modelBuilder.Entity<RadiologyIntegrationUnmatchedStudy>().ToTable("RAD_INT_UnmatchedStudy");
            modelBuilder.Entity<RadiologyIntegrationMessageLog>().ToTable("RAD_INT_MessageLog");
            modelBuilder.Entity<RadiologyIntegrationOutbox>().ToTable("RAD_INT_Outbox");
            modelBuilder.Entity<RadiologyIntegrationWorkflowEvent>().ToTable("RAD_INT_WorkflowEvent");
            modelBuilder.Entity<RadiologyIntegrationViewerToken>().ToTable("RAD_INT_ViewerToken");
            modelBuilder.Entity<RadiologyIntegrationEndpoint>().ToTable("RAD_INT_Endpoint");
            modelBuilder.Entity<RadiologyIntegrationDeadLetter>().ToTable("RAD_INT_DeadLetter");
            modelBuilder.Entity<RadiologyInboundReport>().ToTable("RAD_INT_InboundReport");
            modelBuilder.Entity<RadiologyIntegrationSchemaVersion>().ToTable("RAD_INT_SchemaVersion");
            modelBuilder.Entity<RadiologyIntegrationCfgParameter>().ToTable("CORE_CFG_Parameters");

            // StorageBackend and IsAvailable are non-nullable in the DDL with defaults; tell EF the
            // database computes them when a caller leaves them unset.
            modelBuilder.Entity<RadiologyIntegrationStudy>()
                .Property(s => s.StorageBackend)
                .IsRequired();

            base.OnModelCreating(modelBuilder);
        }
    }
}
