using System;

namespace DanpheEMR.Contracts.Radiology
{
    /// <summary>A study-scoped viewer grant handed to a browser.</summary>
    public class ViewerTokenDto
    {
        /// <summary>The signed token. Treat it as a bearer credential: it is not logged.</summary>
        public string Token { get; set; }

        /// <summary>Token id, recorded in <c>RAD_INT_ViewerToken</c> for tracing and revocation.</summary>
        public Guid Jti { get; set; }

        /// <summary>The only study this token opens.</summary>
        public string StudyInstanceUID { get; set; }

        /// <summary>Issue time (UTC).</summary>
        public DateTime IssuedOn { get; set; }

        /// <summary>Expiry (UTC); minutes away, not hours.</summary>
        public DateTime ExpiresOn { get; set; }
    }

    /// <summary>Outcome of redeeming a viewer token.</summary>
    public class ViewerTokenRedemptionDto
    {
        /// <summary>True only when the token was valid and has now been consumed.</summary>
        public bool Accepted { get; set; }

        /// <summary>Why it was refused; null when accepted.</summary>
        public string Reason { get; set; }

        /// <summary>Study the caller may now open.</summary>
        public string StudyInstanceUID { get; set; }

        /// <summary>User the token was issued to.</summary>
        public int UserId { get; set; }

        /// <summary>Token id that was consumed.</summary>
        public Guid Jti { get; set; }
    }
}
