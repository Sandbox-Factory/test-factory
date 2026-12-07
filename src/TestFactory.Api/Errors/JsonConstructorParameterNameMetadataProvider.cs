using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;

namespace TestFactory.Api.Errors;

/// <summary>
/// Gives constructor parameters of request records their camel-cased name as binder model name.
/// </summary>
/// <remarks>
/// MVC keys validation errors for record constructor parameters by <c>BinderModelName ?? ParameterName</c>
/// and ignores the <c>ValidationModelName</c> that <see cref="SystemTextJsonValidationMetadataProvider"/>
/// sets, so without this an invalid <c>Amount</c> parameter is reported as <c>Amount</c> instead of
/// <c>amount</c>. Only the casing changes because <c>BinderModelName</c> is also the query and form lookup
/// name, which is case-insensitive; explicit <c>JsonPropertyName</c> aliases are applied to body
/// validation keys by <see cref="ErrorHandlingExtensions"/> instead.
/// </remarks>
public sealed class JsonConstructorParameterNameMetadataProvider : IBindingMetadataProvider
{
    public void CreateBindingMetadata(BindingMetadataProviderContext context)
    {
        if (context.Key.ParameterInfo is not { Member: ConstructorInfo, Name: { } name }
            || context.BindingMetadata.BinderModelName is not null)
        {
            return;
        }

        context.BindingMetadata.BinderModelName = JsonNamingPolicy.CamelCase.ConvertName(name);
    }
}
