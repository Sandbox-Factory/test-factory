using System.ComponentModel.DataAnnotations;

namespace TestFactory.Api.Validation;

/// <summary>Validates that a decimal value has at most the given number of decimal places.</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class MaxDecimalPlacesAttribute : ValidationAttribute
{
    public MaxDecimalPlacesAttribute(int places)
        : base("The field {0} must have at most {1} decimal places.")
    {
        ArgumentOutOfRangeException.ThrowIfNegative(places);
        Places = places;
    }

    public int Places { get; }

    // A decimal never has more than 28 fractional digits, and decimal.Round rejects larger limits.
    public override bool IsValid(object? value) => value switch
    {
        null => true,
        decimal d => Places >= 28 || decimal.Round(d, Places) == d,
        _ => false,
    };

    public override string FormatErrorMessage(string name) =>
        string.Format(System.Globalization.CultureInfo.CurrentCulture, ErrorMessageString, name, Places);
}
