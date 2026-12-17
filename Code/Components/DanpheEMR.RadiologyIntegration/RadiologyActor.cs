using DanpheEMR.Contracts.Radiology;

namespace DanpheEMR.RadiologyIntegration
{
    /// <summary>
    /// Who is making the change. Carried into <c>CreatedBy</c>/<c>ModifiedBy</c>, the workflow
    /// event and the audit scope, so an interface write is distinguishable from a human one.
    /// </summary>
    /// <remarks>
    /// The integration endpoints have <em>no session user</em> (machine callers), so
    /// <c>CommonController.AddAuditField</c> — which reads <c>Session.Get&lt;RbacUser&gt;</c> — cannot
    /// be used. This type is the replacement for those paths only.
    /// </remarks>
    public sealed class RadiologyActor
    {
        private RadiologyActor(int id, string name, string actorType)
        {
            Id = id;
            Name = name;
            ActorType = actorType;
        }

        /// <summary>Employee id, or 0 for a machine caller.</summary>
        public int Id { get; private set; }

        /// <summary>User name, service name or <c>SYSTEM</c>. Never a patient identifier.</summary>
        public string Name { get; private set; }

        /// <summary><c>USER</c>, <c>SYSTEM</c> or <c>INTERFACE</c>.</summary>
        public string ActorType { get; private set; }

        /// <summary>A logged-in user acting in the SPA.</summary>
        /// <param name="employeeId">Employee id from the session.</param>
        /// <param name="userName">User name for the event row.</param>
        public static RadiologyActor User(int employeeId, string userName)
        {
            return new RadiologyActor(employeeId, string.IsNullOrWhiteSpace(userName) ? "unknown-user" : userName,
                RadiologyConstants.ActorTypeUser);
        }

        /// <summary>A machine caller authenticated by service identity (the RIG, a RIS).</summary>
        /// <param name="serviceName">Value of the token's <c>sub</c> claim.</param>
        public static RadiologyActor Service(string serviceName)
        {
            return new RadiologyActor(0, string.IsNullOrWhiteSpace(serviceName) ? "integration-service" : serviceName,
                RadiologyConstants.ActorTypeInterface);
        }

        /// <summary>A background task inside the EMR.</summary>
        public static RadiologyActor System()
        {
            return new RadiologyActor(0, "SYSTEM", RadiologyConstants.ActorTypeSystem);
        }

        /// <inheritdoc />
        public override string ToString()
        {
            return ActorType + ":" + Name;
        }
    }
}
