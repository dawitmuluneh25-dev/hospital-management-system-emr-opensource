using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace DanpheEMR.Contracts.Radiology
{
    /// <summary>
    /// Mints and verifies the short-lived, study-scoped token a browser presents to open one study.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>This is deliberately not a JWT.</b> Both ends of this token are ours, and the alternative
    /// was worse: a JWT library here would mean two different JWT implementations across the net461
    /// EMR and the .NET 8 gateway, which is exactly the class of bug that already cost this project a
    /// day when 5.1.4 remapped the <c>sub</c> claim to a WS-Federation URI and every valid service
    /// token was rejected. One hand-written HMAC over a compact payload cannot disagree with itself
    /// across target frameworks, and it needs no package on either side.
    /// </para>
    /// <para>
    /// The payload carries only an identifier, a user id, a study UID and a validity window — all
    /// numeric or GUID-shaped — so it needs no escaping and cannot be used to smuggle free text.
    /// Every claim is re-derived at verification time; nothing is trusted from the caller.
    /// </para>
    /// <para>
    /// A token proves <i>permission to view one study</i>, not identity for other purposes. It must
    /// never be accepted where a session or a service token is required, and it expires in minutes.
    /// </para>
    /// </remarks>
    public static class ViewerAccessTokenCodec
    {
        /// <summary>Version prefix; a token with any other version is refused rather than guessed at.</summary>
        public const string Version = "v1";

        /// <summary>Maximum lifetime the codec will mint or accept, in minutes.</summary>
        public const int MaxLifetimeMinutes = 60;

        /// <summary>Default lifetime, in minutes: one viewing session, not one working day.</summary>
        public const int DefaultLifetimeMinutes = 5;

        /// <summary>Clock skew tolerated on both ends of the window.</summary>
        public static readonly TimeSpan AllowedSkew = TimeSpan.FromSeconds(30);

        /// <summary>Shortest signing key accepted. Shorter keys are a configuration defect, not a token defect.</summary>
        public const int MinimumKeyLength = 32;

        /// <summary>Clamps a requested lifetime into the supported range, so callers and the codec agree.</summary>
        public static int ClampLifetime(int lifetimeMinutes)
        {
            if (lifetimeMinutes < 1)
            {
                return DefaultLifetimeMinutes;
            }

            return lifetimeMinutes > MaxLifetimeMinutes ? MaxLifetimeMinutes : lifetimeMinutes;
        }

        /// <summary>Creates a signed token for one study.</summary>
        /// <param name="jti">Unique id recorded in the database, so a token can be traced and revoked.</param>
        /// <param name="userId">User the token was issued to.</param>
        /// <param name="studyInstanceUid">The only study this token opens.</param>
        /// <param name="issuedUtc">Issue time.</param>
        /// <param name="lifetimeMinutes">Lifetime; clamped to <see cref="MaxLifetimeMinutes"/>.</param>
        /// <param name="signingKey">Shared key; must be at least <see cref="MinimumKeyLength"/> characters.</param>
        public static string Create(
            Guid jti,
            int userId,
            string studyInstanceUid,
            DateTime issuedUtc,
            int lifetimeMinutes,
            string signingKey)
        {
            if (jti == Guid.Empty)
            {
                throw new ArgumentException("A token id is required.", nameof(jti));
            }

            if (string.IsNullOrWhiteSpace(studyInstanceUid))
            {
                throw new ArgumentException("A study instance UID is required.", nameof(studyInstanceUid));
            }

            if (studyInstanceUid.IndexOf('|') >= 0)
            {
                throw new ArgumentException("A study UID may not contain the payload separator.", nameof(studyInstanceUid));
            }

            RequireUsableKey(signingKey);

            int minutes = ClampLifetime(lifetimeMinutes);

            long issued = ToUnix(issuedUtc);
            long expires = issued + (minutes * 60L);

            string payload = string.Join(
                "|",
                Version,
                jti.ToString("N"),
                userId.ToString(CultureInfo.InvariantCulture),
                studyInstanceUid,
                issued.ToString(CultureInfo.InvariantCulture),
                expires.ToString(CultureInfo.InvariantCulture));

            string encoded = Base64UrlEncode(Encoding.UTF8.GetBytes(payload));
            return encoded + "." + Base64UrlEncode(Sign(encoded, signingKey));
        }

        /// <summary>
        /// Verifies signature, window and study scope. <paramref name="expectedStudyUid"/> is the study
        /// being requested: a valid token for a different study is a failure, not a warning.
        /// </summary>
        public static ViewerAccessTokenResult Verify(
            string token,
            string signingKey,
            string expectedStudyUid,
            DateTime nowUtc)
        {
            if (string.IsNullOrWhiteSpace(token))
            {
                return ViewerAccessTokenResult.Failed("No token was supplied.");
            }

            if (string.IsNullOrWhiteSpace(signingKey) || signingKey.Length < MinimumKeyLength)
            {
                // Fail closed on configuration: an unset key must never mean "no verification".
                return ViewerAccessTokenResult.Failed("The signing key is missing or too short to verify a token.");
            }

            int separator = token.IndexOf('.');
            if (separator <= 0 || separator == token.Length - 1)
            {
                return ViewerAccessTokenResult.Failed("The token is not in the expected format.");
            }

            string encoded = token.Substring(0, separator);
            string signature = token.Substring(separator + 1);

            byte[] expectedSignature = Sign(encoded, signingKey);
            byte[] suppliedSignature;

            try
            {
                suppliedSignature = Base64UrlDecode(signature);
            }
            catch (FormatException)
            {
                return ViewerAccessTokenResult.Failed("The token signature is not valid base64url.");
            }

            if (!FixedTimeEquals(expectedSignature, suppliedSignature))
            {
                // Checked before any claim is read: everything after this point is only meaningful for
                // a token we produced.
                return ViewerAccessTokenResult.Failed("The token signature does not match.");
            }

            string payload;

            try
            {
                payload = Encoding.UTF8.GetString(Base64UrlDecode(encoded));
            }
            catch (FormatException)
            {
                return ViewerAccessTokenResult.Failed("The token payload is not valid base64url.");
            }

            string[] parts = payload.Split('|');
            if (parts.Length != 6)
            {
                return ViewerAccessTokenResult.Failed("The token payload has an unexpected shape.");
            }

            if (!string.Equals(parts[0], Version, StringComparison.Ordinal))
            {
                return ViewerAccessTokenResult.Failed("The token version is not supported.");
            }

            Guid jti;
            int userId;
            long issued;
            long expires;

            if (!Guid.TryParseExact(parts[1], "N", out jti)
                || !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out userId)
                || !long.TryParse(parts[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out issued)
                || !long.TryParse(parts[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out expires))
            {
                return ViewerAccessTokenResult.Failed("The token payload could not be read.");
            }

            string studyUid = parts[3];

            DateTime now = nowUtc.ToUniversalTime();
            DateTime issuedUtc = FromUnix(issued);
            DateTime expiresUtc = FromUnix(expires);

            if (now + AllowedSkew < issuedUtc)
            {
                return ViewerAccessTokenResult.Failed("The token is not valid yet.");
            }

            if (now - AllowedSkew > expiresUtc)
            {
                return ViewerAccessTokenResult.Failed("The token has expired.");
            }

            if (!string.Equals(studyUid, expectedStudyUid, StringComparison.Ordinal))
            {
                return ViewerAccessTokenResult.Failed("The token is scoped to a different study.");
            }

            return ViewerAccessTokenResult.Success(jti, userId, studyUid, issuedUtc, expiresUtc);
        }

        private static void RequireUsableKey(string signingKey)
        {
            if (string.IsNullOrWhiteSpace(signingKey) || signingKey.Length < MinimumKeyLength)
            {
                throw new ArgumentException(
                    Formattable(signingKey), nameof(signingKey));
            }
        }

        private static string Formattable(string signingKey)
            => "The signing key must be at least " + MinimumKeyLength.ToString(CultureInfo.InvariantCulture) +
               " characters (found " + (signingKey == null ? 0 : signingKey.Length).ToString(CultureInfo.InvariantCulture) + ").";

        private static byte[] Sign(string encodedPayload, string signingKey)
        {
            using (var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(signingKey)))
            {
                return hmac.ComputeHash(Encoding.ASCII.GetBytes(encodedPayload));
            }
        }

        private static bool FixedTimeEquals(byte[] left, byte[] right)
        {
            if (left == null || right == null || left.Length != right.Length)
            {
                return false;
            }

            int difference = 0;
            for (int index = 0; index < left.Length; index++)
            {
                difference |= left[index] ^ right[index];
            }

            return difference == 0;
        }

        private static long ToUnix(DateTime value)
            => (long)(value.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;

        private static DateTime FromUnix(long seconds)
            => new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(seconds);

        private static string Base64UrlEncode(byte[] value)
            => Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        private static byte[] Base64UrlDecode(string value)
        {
            string padded = value.Replace('-', '+').Replace('_', '/');

            switch (padded.Length % 4)
            {
                case 2:
                    padded += "==";
                    break;
                case 3:
                    padded += "=";
                    break;
            }

            return Convert.FromBase64String(padded);
        }
    }

    /// <summary>Outcome of verifying a viewer token.</summary>
    public sealed class ViewerAccessTokenResult
    {
        private ViewerAccessTokenResult()
        {
        }

        /// <summary>True only when the signature, the window and the study scope all hold.</summary>
        public bool IsValid { get; private set; }

        /// <summary>Why it failed; null when valid.</summary>
        public string Failure { get; private set; }

        /// <summary>Token id recorded by the EMR when it issued this token, for tracing.</summary>
        public Guid Jti { get; private set; }

        /// <summary>User the token was issued to.</summary>
        public int UserId { get; private set; }

        /// <summary>Study the token opens.</summary>
        public string StudyInstanceUid { get; private set; }

        /// <summary>Issue time, from the signed payload.</summary>
        public DateTime IssuedOn { get; private set; }

        /// <summary>Expiry, from the signed payload.</summary>
        public DateTime ExpiresOn { get; private set; }

        internal static ViewerAccessTokenResult Success(
            Guid jti,
            int userId,
            string studyUid,
            DateTime issuedOn,
            DateTime expiresOn)
        {
            return new ViewerAccessTokenResult
            {
                IsValid = true,
                Jti = jti,
                UserId = userId,
                StudyInstanceUid = studyUid,
                IssuedOn = issuedOn,
                ExpiresOn = expiresOn
            };
        }

        internal static ViewerAccessTokenResult Failed(string reason)
        {
            return new ViewerAccessTokenResult { IsValid = false, Failure = reason };
        }
    }
}
