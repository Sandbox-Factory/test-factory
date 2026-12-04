namespace TestFactory.Api.Tests;

/// <summary>A <see cref="TimeProvider"/> that always returns the same UTC instant.</summary>
internal sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => utcNow;

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
}
