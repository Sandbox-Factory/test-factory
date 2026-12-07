using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;

namespace TestFactory.Api.Errors;

/// <summary>
/// Gives constructor parameters of request records their JSON name as binder model name.
/// </summary>
/// <remarks>
/// MVC keys validation errors for record constructor parameters by <c>BinderModelName ?? ParameterName</c>
/// and ignores the <c>ValidationModelName</c> that <see cref="SystemTextJsonValidationMetadataProvider"/>
/// sets, so without this an invalid <c>Amount</c> parameter is reported as <c>Amount</c> instead of
/// <c>amount</c>.
/// </remarks>
public sealed class JsonConstructorParameterNameMetadataProvider(JsonNamingPolicy? namingPolicy = null) : IBindingMetadataProvider
{
    private readonly JsonNamingPolicy _namingPolicy = namingPolicy ?? JsonNamingPolicy.CamelCase;

    public void CreateBindingMetadata(BindingMetadataProviderContext context)
    {
        if (context.Key.ParameterInfo is not { Member: ConstructorInfo constructor, Name: { } name } parameter
            || context.BindingMetadata.BinderModelName is not null)
        {
            return;
        }

        var jsonName = parameter.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name
            ?? constructor.DeclaringType?.GetProperty(name)?.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name;

        context.BindingMetadata.BinderModelName = jsonName ?? _namingPolicy.ConvertName(name);
    }
}
