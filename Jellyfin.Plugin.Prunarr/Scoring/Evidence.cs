using System;

namespace Jellyfin.Plugin.Prunarr.Scoring;

/// <summary>
/// Pure evidence arithmetic: frecency decay, hierarchical shrinkage and the size
/// reference scale. No I/O, no clock, no Jellyfin types: the scoring purity contract.
/// </summary>
public static class Evidence
{
    /// <summary>
    /// Weight of a watch by its age. A watch just now counts 1.0; one half-life old counts 0.5;
    /// never watched counts 0 (issue #5, default half-life 365 days). A non-positive half-life
    /// (reachable via hand-edited config XML) degrades to "only this instant counts" rather
    /// than producing NaN.
    /// </summary>
    /// <param name="age">Time since the watch, or <c>null</c> for never watched.</param>
    /// <param name="halfLifeDays">Days after which a watch counts half.</param>
    /// <returns>Decayed weight in [0, 1].</returns>
    public static double Frecency(TimeSpan? age, double halfLifeDays)
    {
        if (age is null)
        {
            return 0.0;
        }

        if (halfLifeDays <= 0)
        {
            return age.Value <= TimeSpan.Zero ? 1.0 : 0.0;
        }

        return Math.Pow(0.5, Math.Max(age.Value.TotalDays, 0) / halfLifeDays);
    }

    /// <summary>
    /// Blends an observation with the prior from the level above (season → series → library),
    /// weighted by how much evidence there is: <c>(n·observed + k·prior) / (n + k)</c> (issue #11).
    /// With no evidence the prior is returned exactly, which is how no-data seasons inherit
    /// their series verdict for free, including when both n and k are zero.
    /// </summary>
    /// <param name="observed">The observed value.</param>
    /// <param name="n">Amount of evidence behind the observation.</param>
    /// <param name="k">Prior strength; higher means slower trust in thin evidence.</param>
    /// <param name="prior">The value from the level above.</param>
    /// <returns>The shrunk estimate.</returns>
    public static double Shrink(double observed, double n, double k, double prior)
        => n + k <= 0 ? prior : ((n * observed) + (k * prior)) / (n + k);

    /// <summary>
    /// Size on a self-calibrating reference scale: 0.5 at the library median, asymptotic to 1
    /// for the very large (issue #11; size is the one signal without a natural scale).
    /// </summary>
    /// <param name="bytes">Candidate size in bytes.</param>
    /// <param name="medianBytes">Library median size in bytes.</param>
    /// <returns>Relative size in [0, 1).</returns>
    public static double RelativeSize(long bytes, long medianBytes)
        => bytes <= 0 || medianBytes <= 0 ? 0.0 : bytes / (double)(bytes + medianBytes);
}
