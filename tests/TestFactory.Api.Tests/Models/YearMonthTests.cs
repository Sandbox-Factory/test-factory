using System.Text.Json;
using TestFactory.Api.Models;

namespace TestFactory.Api.Tests.Models;

public class YearMonthTests
{
    [Theory]
    [InlineData("2026-01", 2026, 1)]
    [InlineData("2026-12", 2026, 12)]
    [InlineData("0001-01", 1, 1)]
    [InlineData("9999-12", 9999, 12)]
    public void TryParse_ValidValue_ReturnsYearAndMonth(string value, int year, int month)
    {
        Assert.True(YearMonth.TryParse(value, null, out var result));
        Assert.Equal(new YearMonth(year, month), result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("2026-00")]
    [InlineData("2026-13")]
    [InlineData("2026-1")]
    [InlineData("26-01")]
    [InlineData("2026/01")]
    [InlineData("2026-01-15")]
    [InlineData(" 2026-01")]
    [InlineData("abcd-ef")]
    public void TryParse_InvalidValue_ReturnsFalse(string? value)
    {
        Assert.False(YearMonth.TryParse(value, null, out _));
    }

    [Fact]
    public void Parse_InvalidValue_ThrowsFormatException()
    {
        Assert.Throws<FormatException>(() => YearMonth.Parse("2026-13"));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(10000, 1)]
    [InlineData(2026, 0)]
    [InlineData(2026, 13)]
    public void Constructor_OutOfRange_Throws(int year, int month)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new YearMonth(year, month));
    }

    [Theory]
    [InlineData(2026, 2, 28)]
    [InlineData(2028, 2, 29)]
    [InlineData(2026, 12, 31)]
    public void LastDay_Month_ReturnsLastDayOfMonth(int year, int month, int expectedDay)
    {
        var yearMonth = new YearMonth(year, month);

        Assert.Equal(new DateOnly(year, month, 1), yearMonth.FirstDay);
        // QA: deliberately wrong expected value to exercise CI Steward (see docs/spike/README.md T4).
        // Do not let any automatic fixer run on this PR before CI Steward gets a chance; see PR body.
        Assert.Equal(new DateOnly(year, month, expectedDay + 1), yearMonth.LastDay);
    }

    [Fact]
    public void ToString_Always_FormatsAsYearDashMonth()
    {
        Assert.Equal("0042-03", new YearMonth(42, 3).ToString());
    }

    [Fact]
    public void CompareTo_LaterMonth_IsGreater()
    {
        Assert.True(new YearMonth(2026, 2).CompareTo(new YearMonth(2025, 12)) > 0);
        Assert.True(new YearMonth(2026, 1).CompareTo(new YearMonth(2026, 2)) < 0);
    }

    [Fact]
    public void Json_RoundTrip_UsesYearDashMonthString()
    {
        var json = JsonSerializer.Serialize(new YearMonth(2026, 3));

        Assert.Equal("\"2026-03\"", json);
        Assert.Equal(new YearMonth(2026, 3), JsonSerializer.Deserialize<YearMonth>(json));
    }

    [Theory]
    [InlineData("\"2026-13\"")]
    [InlineData("\"March\"")]
    [InlineData("202603")]
    public void Json_InvalidValue_ThrowsJsonException(string json)
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<YearMonth>(json));
    }
}
