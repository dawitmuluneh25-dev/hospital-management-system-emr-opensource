using System.Data.Entity;
using Audit.EntityFramework;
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

        /// <summary>Applied incremental-script registry.</summary>
        public DbSet<RadiologyIntegrationSchemaVersion> SchemaVersions { get; set; }

        /// <summary>Read-only projection of the integration feature flags.</summary>
        public DbSet<RadiologyIntegrationCfgParameter> CfgParameters { get; set; }

        static RadiologyIntegrationDbContext()
        {
            // Schema is script-managed. Never let EF try to create or migrate anything.
            Database.SetInitializer<RadiologyIntegrationDbContext>(null);
        }

        /// <summary>Creates the context over an EMR connection string.</summary>
        /// <param name="connectionString">Connection string resolved from configuration by the host.</param>
        public RadiologyIntegrationDbContext(string connectionString) : base(connectionString)
        {
            // Same posture as the module DbContexts, but with proxies off: these entities have no
            // navigation properties, and proxy objects would leak into audit serialisation.
            this.Configuration.LazyLoadingEnabled = false;
            this.Configuration.ProxyCreationEnabled = false;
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
