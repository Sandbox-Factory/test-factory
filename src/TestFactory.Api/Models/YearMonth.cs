using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TestFactory.Api.Models;

/// <summary>
/// A calendar month written as <c>YYYY-MM</c>, for example <c>2026-03</c>. Binds from route and
/// query values (via <see cref="TryParse(string?, IFormatProvider?, out YearMonth)"/>) and from JSON.
/// </summary>
[JsonConverter(typeof(YearMonthJsonConverter))]
public readonly record struct YearMonth : IParsable<YearMonth>, IComparable<YearMonth>
{
    public const string Format = "yyyy-MM";

    public YearMonth(int year, int month)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(year, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(year, 9999);
        ArgumentOutOfRangeException.ThrowIfLessThan(month, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(month, 12);
        Year = year;
        Month = month;
    }

    public int Year { get; }

    public int Month { get; }

    public DateOnly FirstDay => new(Year, Month, 1);

    public DateOnly LastDay => new(Year, Month, DateTime.DaysInMonth(Year, Month));

    public static YearMonth Parse(string s, IFormatProvider? provider = null) =>
        TryParse(s, provider, out var result)
            ? result
            : throw new FormatException($"'{s}' is not a valid month. Use the format YYYY-MM.");

    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out YearMonth result)
    {
        if (s is { Length: 7 }
            && DateTime.TryParseExact(s, Format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            result = new YearMonth(date.Year, date.Month);
            return true;
        }

        result = default;
        return false;
    }

    public int CompareTo(YearMonth other) => (Year, Month).CompareTo((other.Year, other.Month));

    // default(YearMonth) has month 0, which no date can represent, so it keeps its numeric form.
    public override string ToString() => this == default
        ? "0000-00"
        : FirstDay.ToString(Format, CultureInfo.InvariantCulture);
}

public sealed class YearMonthJsonConverter : JsonConverter<YearMonth>
{
    public override YearMonth Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String && YearMonth.TryParse(reader.GetString(), null, out var result))
        {
            return result;
        }

        throw new JsonException("The value is not a valid month. Use the format YYYY-MM.");
    }

    public override void Write(Utf8JsonWriter writer, YearMonth value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}
