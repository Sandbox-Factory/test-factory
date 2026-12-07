using TestFactory.Api.Validation;

namespace TestFactory.Api.Tests.Validation;

public class MaxDecimalPlacesAttributeTests
{
    [Theory]
    [InlineData("0")]
    [InlineData("12")]
    [InlineData("12.3")]
    [InlineData("12.34")]
    [InlineData("12.340")]
    [InlineData("-0.01")]
    public void IsValid_AtMostTwoDecimalPlaces_ReturnsTrue(string value)
    {
        Assert.True(new MaxDecimalPlacesAttribute(2).IsValid(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Theory]
    [InlineData("12.345")]
    [InlineData("0.001")]
    [InlineData("-1.999")]
    public void IsValid_MoreThanTwoDecimalPlaces_ReturnsFalse(string value)
    {
        Assert.False(new MaxDecimalPlacesAttribute(2).IsValid(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void IsValid_Null_ReturnsTrue()
    {
        Assert.True(new MaxDecimalPlacesAttribute(2).IsValid(null));
    }

    [Fact]
    public void IsValid_NonDecimal_ReturnsFalse()
    {
        Assert.False(new MaxDecimalPlacesAttribute(2).IsValid("12.34"));
    }

    [Fact]
    public void FormatErrorMessage_Default_NamesFieldAndPlaces()
    {
        Assert.Equal("The field amount must have at most 2 decimal places.",
            new MaxDecimalPlacesAttribute(2).FormatErrorMessage("amount"));
    }

    [Fact]
    public void Constructor_NegativePlaces_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new MaxDecimalPlacesAttribute(-1));
    }

    [Theory]
    [InlineData(27, false)]
    [InlineData(28, true)]
    [InlineData(29, true)]
    public void IsValid_MaximumDecimalScale_RespectsConfiguredLimit(int places, bool expected)
    {
        const decimal value = 0.0000000000000000000000000001m;

        Assert.Equal(expected, new MaxDecimalPlacesAttribute(places).IsValid(value));
    }
}
