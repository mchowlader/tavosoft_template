namespace TavoSoft.App.Common.Time;

/// <summary>
/// External boundary abstraction for UTC time (enables deterministic unit and rate-limit tests).
/// </summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }
}
