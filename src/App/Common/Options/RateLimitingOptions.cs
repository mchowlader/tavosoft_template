using System.ComponentModel.DataAnnotations;

namespace TavoSoft.App.Common.Options;

public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    [Range(1, 1000)]
    public int AuthPermitLimit { get; init; } = 10;

    [Range(1, 3600)]
    public int AuthWindowSeconds { get; init; } = 60;

    [Range(1, 1000)]
    public int ContactPermitLimit { get; init; } = 30;

    [Range(1, 3600)]
    public int ContactWindowSeconds { get; init; } = 60;

    [Range(1, 10000)]
    public int PublicPermitLimit { get; init; } = 120;

    [Range(1, 3600)]
    public int PublicWindowSeconds { get; init; } = 60;

    [Range(1, 10000)]
    public int AuthenticatedPermitLimit { get; init; } = 240;

    [Range(1, 3600)]
    public int AuthenticatedWindowSeconds { get; init; } = 60;
}
