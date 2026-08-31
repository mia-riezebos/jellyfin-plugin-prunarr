using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Jellyfin.Plugin.Prunarr.Policies;

/// <summary>
/// Computes the consent hash for policy settings.
/// </summary>
public static class PolicySettingsHash
{
    /// <summary>
    /// Computes a stable hash of the policy terms that affect consent.
    /// </summary>
    /// <param name="policy">The policy to hash.</param>
    /// <returns>The lowercase hexadecimal settings hash.</returns>
    public static string Compute(PrunePolicy policy)
    {
        var terms = string.Join(
            "|",
            policy.ScoreThreshold.ToString("R", CultureInfo.InvariantCulture),
            policy.QuotaBytes.ToString(CultureInfo.InvariantCulture),
            policy.TrailingCuts ? "1" : "0",
            policy.ReportOnly ? "1" : "0");
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(terms));
        return Convert.ToHexStringLower(bytes);
    }
}
