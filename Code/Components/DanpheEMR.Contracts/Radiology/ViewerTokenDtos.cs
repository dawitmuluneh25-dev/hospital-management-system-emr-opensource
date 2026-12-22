using System;

namespace DanpheEMR.Contracts.Radiology
{
    /// <summary>A study-scoped viewer grant handed to a browser.</summary>
    public class ViewerTokenDto
    {
        /// <summary>The signed token. Treat it as a bearer credential: it is not logged.</summary>
        public string Token { get; set; }

        /// <summary>Token id, recorded in <c>RAD_INT_ViewerToken</c> for tracing.</summary>
        public Guid Jti { get; set; }

        /// <summary>The only study this token opens.</summary>
        public string StudyInstanceUID { get; set; }

        /// <summary>Issue time (UTC).</summary>
        public DateTime IssuedOn { get; set; }

        /// <summary>Expiry (UTC); minutes away, not hours.</summary>
        public DateTime ExpiresOn { get; set; }
    }
}
