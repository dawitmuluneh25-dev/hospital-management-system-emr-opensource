using Danphe.RadiologyGateway.Configuration;
using DanpheEMR.Contracts.Radiology;

namespace Danphe.RadiologyGateway.Dicom;

/// <summary>
/// Decides whether a caller may read through the viewer proxy, and on what basis.
/// </summary>
/// <remarks>
/// <para>
/// Two credentials are accepted, and they mean different things. The static API token is an operator
/// credential: it can search and read anything, and it is meant for a workstation that runs on a trusted
/// network segment. The viewer token is a patient-level credential: it is minted by the EMR for one
/// study, carried into a browser, and useless for anything else — including a search, because a search
/// is not scoped to a study and a token that says "study X" must not be able to enumerate.
/// </para>
/// <para>
/// The token is verified with <see cref="ViewerAccessTokenCodec"/>, the same code that mints it, and the
/// study in the request is passed to the verifier rather than compared afterwards: the codec's guarantee
/// is "this token is for this study", and re-implementing that comparison here would be a second opinion
/// on a security decision.
/// </para>
/// </remarks>
public static class ViewerTokenGate
{
    /// <summary>Why a request was allowed.</summary>
    public enum Grant
    {
        /// <summary>The static operator token matched.</summary>
        OperatorToken,

        /// <summary>A study-scoped viewer token matched the requested study.</summary>
        ViewerToken
    }

    /// <summary>
    /// Authorises a read.
    /// </summary>
    /// <param name="bearer">Bearer value as presented, already stripped of the scheme.</param>
    /// <param name="options">Gateway configuration.</param>
    /// <param name="requestedStudy">Study the request addresses, or null for a search.</param>
    /// <param name="grant">How the caller was authorised, when this returns true.</param>
    /// <param name="reason">Why the request was refused, when this returns false.</param>
    public static bool TryAuthorise(
        string? bearer,
        GatewayOptions options,
        string? requestedStudy,
        out Grant grant,
        out string reason)
    {
        grant = Grant.OperatorToken;
        reason = "A bearer token is required.";

        if (string.IsNullOrWhiteSpace(bearer))
        {
            return false;
        }

        if (options.Viewer.IsTokenValid(bearer))
        {
            grant = Grant.OperatorToken;
            return true;
        }

        string signingKey = options.IntegrationToken.SigningKey;
        if (string.IsNullOrWhiteSpace(signingKey) || signingKey.Length < ViewerAccessTokenCodec.MinimumKeyLength)
        {
            // No key configured means no viewer tokens can be honoured. That is not an error the caller
            // caused, but it must not fall through to "allowed".
            reason = "Viewer tokens are not configured on this gateway.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(requestedStudy))
        {
            // A viewer token names one study. A search is not one study, so it stays operator-only.
            reason = "A viewer token cannot be used for a search; present an operator token or name a study.";
            return false;
        }

        ViewerAccessTokenResult result = ViewerAccessTokenCodec.Verify(
            bearer,
            signingKey,
            requestedStudy,
            DateTime.UtcNow);

        if (!result.IsValid)
        {
            reason = result.Failure ?? "The viewer token was refused.";
            return false;
        }

        grant = Grant.ViewerToken;
        return true;
    }
}
