namespace Jellyfin.Plugin.Prunarr.Api;

/// <summary>One signal's contribution as the API serves it.</summary>
public sealed record ContributionDto
{
    /// <summary>Gets the signal name.</summary>
    public required string Signal { get; init; }

    /// <summary>Gets the weighted points earned.</summary>
    public required double Points { get; init; }
}
