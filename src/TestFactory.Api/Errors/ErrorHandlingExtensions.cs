using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;
using Microsoft.Extensions.Options;

namespace TestFactory.Api.Errors;

public static class ErrorHandlingExtensions
{
    /// <summary>
    /// Registers ProblemDetails (with a <c>traceId</c> on every error), the global exception handler,
    /// and validation errors keyed by JSON field names.
    /// </summary>
    public static IServiceCollection AddApiErrorHandling(this IServiceCollection services)
    {
        services.AddProblemDetails();
        services.AddExceptionHandler<GlobalExceptionHandler>();

        services.Configure<MvcOptions>(options =>
        {
            options.ModelMetadataDetailsProviders.Add(new SystemTextJsonValidationMetadataProvider());
            options.ModelMetadataDetailsProviders.Add(new JsonConstructorParameterNameMetadataProvider());
        });

        services.Configure<ApiBehaviorOptions>(options =>
        {
            var defaultFactory = options.InvalidModelStateResponseFactory;
            options.InvalidModelStateResponseFactory = context =>
            {
                var modelState = context.ModelState;
                var bodyParameters = context.ActionDescriptor.Parameters
                    .Where(p => p.BindingInfo?.BindingSource == BindingSource.Body)
                    .ToList();

                if (modelState.Keys.Any(IsJsonPath))
                {
                    // The body could not be read, so the follow-up "The request field is required." error is noise.
                    foreach (var parameter in bodyParameters)
                    {
                        modelState.Remove(parameter.BindingInfo?.BinderModelName ?? parameter.Name);
                    }
                }

                var serializerOptions = context.HttpContext.RequestServices
                    .GetRequiredService<IOptions<JsonOptions>>().Value.JsonSerializerOptions;
                var bodyTypeInfo = bodyParameters.Count > 0
                    ? TryGetTypeInfo(serializerOptions, bodyParameters[0].ParameterType)
                    : null;

                var failedEntries = modelState
                    .Where(e => e.Value is { Errors.Count: > 0 })
                    .Select(e => (e.Key, Errors: e.Value!.Errors.ToList()))
                    .ToList();

                foreach (var (key, errors) in failedEntries)
                {
                    // JSON deserialization errors are keyed by JSON path ("$.amount"); use the field name instead.
                    var path = IsJsonPath(key) ? key[2..] : key;
                    var fieldKey = ToJsonFieldKey(path, bodyTypeInfo, serializerOptions);
                    if (fieldKey == key)
                    {
                        continue;
                    }

                    modelState.Remove(key);
                    foreach (var error in errors)
                    {
                        modelState.AddModelError(fieldKey, error.ErrorMessage);
                    }
                }

                return defaultFactory(context);
            };
        });

        return services;
    }

    private static bool IsJsonPath(string key) => key.StartsWith("$.", StringComparison.Ordinal);

    /// <summary>
    /// Rewrites each segment of <paramref name="path"/> to the canonical JSON property name of the body
    /// type, so differently cased input (<c>MONTH</c>) and CLR names (<c>Amount</c>) both report the
    /// configured name, including explicit <c>JsonPropertyName</c> aliases.
    /// </summary>
    private static string ToJsonFieldKey(string path, JsonTypeInfo? typeInfo, JsonSerializerOptions options)
    {
        var segments = path.Split('.');
        for (var i = 0; i < segments.Length && typeInfo is not null; i++)
        {
            var segment = segments[i];
            var indexStart = segment.IndexOf('[');
            var name = indexStart < 0 ? segment : segment[..indexStart];

            var property = FindProperty(typeInfo, name);
            if (property is null)
            {
                break;
            }

            segments[i] = indexStart < 0 ? property.Name : property.Name + segment[indexStart..];

            typeInfo = TryGetTypeInfo(options, property.PropertyType);
            for (var j = indexStart; j >= 0 && typeInfo is not null; j = segment.IndexOf('[', j + 1))
            {
                typeInfo = typeInfo.ElementType is { } elementType ? TryGetTypeInfo(options, elementType) : null;
            }
        }

        return string.Join('.', segments);
    }

    private static JsonPropertyInfo? FindProperty(JsonTypeInfo typeInfo, string name)
    {
        if (typeInfo.Kind != JsonTypeInfoKind.Object || name.Length == 0)
        {
            return null;
        }

        var properties = typeInfo.Properties;
        return properties.FirstOrDefault(p => p.Name == name)
            ?? properties.FirstOrDefault(p =>
                string.Equals((p.AttributeProvider as MemberInfo)?.Name, name, StringComparison.OrdinalIgnoreCase))
            ?? properties.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    private static JsonTypeInfo? TryGetTypeInfo(JsonSerializerOptions options, Type type)
    {
        try
        {
            return options.GetTypeInfo(type);
        }
        catch (Exception e) when (e is NotSupportedException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }
}
