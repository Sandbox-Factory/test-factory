using System.Reflection;
using System.Text;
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
                var parameters = context.ActionDescriptor.Parameters;
                var bodyParameter = parameters.FirstOrDefault(p => p.BindingInfo?.BindingSource == BindingSource.Body);
                var bodyPrefix = bodyParameter is null ? null : bodyParameter.BindingInfo?.BinderModelName ?? bodyParameter.Name;
                var otherParameterNames = parameters
                    .Where(p => p != bodyParameter)
                    .Select(p => p.BindingInfo?.BinderModelName ?? p.Name)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

                // The body could not be read, so the follow-up "The request field is required." error is noise.
                var bodyUnreadable = modelState.Keys.Any(IsJsonPath);

                var serializerOptions = context.HttpContext.RequestServices
                    .GetRequiredService<IOptions<JsonOptions>>().Value.JsonSerializerOptions;
                var bodyTypeInfo = bodyParameter is null
                    ? null
                    : TryGetTypeInfo(serializerOptions, bodyParameter.ParameterType);

                // MVC's model state is case-insensitive and keeps a removed key's original spelling, so
                // canonical keys are collected in a fresh dictionary instead of being rewritten in place.
                var normalized = new ModelStateDictionary();
                foreach (var (key, entry) in modelState)
                {
                    if (entry is not { Errors.Count: > 0 })
                    {
                        continue;
                    }

                    if (bodyUnreadable && string.Equals(key, bodyPrefix, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    var fieldKey = ToResponseKey(key, bodyPrefix, otherParameterNames, bodyTypeInfo, serializerOptions);
                    foreach (var error in entry.Errors)
                    {
                        normalized.AddModelError(fieldKey, error.ErrorMessage);
                    }
                }

                return defaultFactory(new ActionContext(
                    context.HttpContext, context.RouteData, context.ActionDescriptor, normalized));
            };
        });

        return services;
    }

    private static bool IsJsonPath(string key) =>
        key == "$" || key.StartsWith("$.", StringComparison.Ordinal) || key.StartsWith("$[", StringComparison.Ordinal);

    private static string ToResponseKey(
        string key,
        string? bodyPrefix,
        HashSet<string> otherParameterNames,
        JsonTypeInfo? bodyTypeInfo,
        JsonSerializerOptions options)
    {
        // JSON deserialization errors are keyed by JSON path ("$.amount", "$[0].month"); use the field name instead.
        if (IsJsonPath(key))
        {
            var path = key.Length > 1 && key[1] == '.' ? key[2..] : key[1..];
            return path.Length == 0 ? key : ToJsonFieldKey(path, bodyTypeInfo, options, isJsonPath: true) ?? path;
        }

        // MVC prefixes body validation keys with the parameter name when any value provider (such as an
        // unrelated query value) contains that name; the prefix is not part of the JSON body.
        if (bodyPrefix is { Length: > 0 }
            && TryStripPrefix(key, bodyPrefix, out var bodyPath)
            && (bodyTypeInfo is null || FindProperty(bodyTypeInfo, bodyPrefix, isJsonPath: false) is null))
        {
            return ToJsonFieldKey(bodyPath, bodyTypeInfo, options, isJsonPath: false) ?? bodyPath;
        }

        // Route and query errors are keyed by their own parameter names and must not take body aliases.
        if (otherParameterNames.Contains(FirstSegment(key)))
        {
            return key;
        }

        return ToJsonFieldKey(key, bodyTypeInfo, options, isJsonPath: false) ?? key;
    }

    private static bool TryStripPrefix(string key, string prefix, out string rest)
    {
        if (key.Length > prefix.Length
            && key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            && key[prefix.Length] is '.' or '[')
        {
            rest = key[prefix.Length] == '.' ? key[(prefix.Length + 1)..] : key[prefix.Length..];
            return true;
        }

        rest = key;
        return false;
    }

    private static string FirstSegment(string key)
    {
        var end = key.IndexOfAny(['.', '[']);
        return end < 0 ? key : key[..end];
    }

    /// <summary>
    /// Rewrites each property segment of <paramref name="path"/> to the canonical JSON property name of the
    /// body type, so differently cased input (<c>MONTH</c>) and CLR names (<c>Amount</c>) both report the
    /// configured name, including explicit <c>JsonPropertyName</c> aliases. Returns <c>null</c> when the
    /// path cannot be parsed.
    /// </summary>
    private static string? ToJsonFieldKey(string path, JsonTypeInfo? typeInfo, JsonSerializerOptions options, bool isJsonPath)
    {
        var segments = ParsePath(path);
        if (segments is null)
        {
            return null;
        }

        for (var i = 0; i < segments.Count && typeInfo is not null; i++)
        {
            var (text, isIndex) = segments[i];
            if (isIndex)
            {
                typeInfo = typeInfo.ElementType is { } elementType ? TryGetTypeInfo(options, elementType) : null;
                continue;
            }

            var property = FindProperty(typeInfo, text, isJsonPath);
            if (property is null)
            {
                break;
            }

            segments[i] = (property.Name, false);
            typeInfo = TryGetTypeInfo(options, property.PropertyType);
        }

        var key = new StringBuilder();
        foreach (var (text, isIndex) in segments)
        {
            if (isIndex)
            {
                key.Append('[').Append(text).Append(']');
            }
            else
            {
                if (key.Length > 0)
                {
                    key.Append('.');
                }

                key.Append(text);
            }
        }

        return key.ToString();
    }

    /// <summary>
    /// Splits a model-state key or JSON path (without the leading <c>$</c>) into property names and
    /// indices. Quoted names (<c>['billing.month']</c>) are kept whole.
    /// </summary>
    private static List<(string Text, bool IsIndex)>? ParsePath(string path)
    {
        var segments = new List<(string Text, bool IsIndex)>();
        var i = 0;
        while (i < path.Length)
        {
            if (path[i] == '[')
            {
                if (i + 1 < path.Length && path[i + 1] is '\'' or '"')
                {
                    var quote = path[i + 1];
                    var close = path.IndexOf(quote, i + 2);
                    if (close < 0 || close + 1 >= path.Length || path[close + 1] != ']')
                    {
                        return null;
                    }

                    segments.Add((path[(i + 2)..close], false));
                    i = close + 2;
                }
                else
                {
                    var close = path.IndexOf(']', i + 1);
                    if (close < 0)
                    {
                        return null;
                    }

                    segments.Add((path[(i + 1)..close], true));
                    i = close + 1;
                }

                continue;
            }

            if (path[i] == '.')
            {
                if (segments.Count == 0)
                {
                    return null;
                }

                i++;
            }
            else if (segments.Count > 0)
            {
                return null;
            }

            var end = path.IndexOfAny(['.', '['], i);
            if (end < 0)
            {
                end = path.Length;
            }

            if (end == i)
            {
                return null;
            }

            segments.Add((path[i..end], false));
            i = end;
        }

        return segments;
    }

    /// <summary>
    /// Finds the property a path segment refers to. Formatter paths name JSON properties, so only JSON
    /// names are matched for them; validation keys can also carry CLR member names.
    /// </summary>
    private static JsonPropertyInfo? FindProperty(JsonTypeInfo typeInfo, string name, bool isJsonPath)
    {
        if (typeInfo.Kind != JsonTypeInfoKind.Object || name.Length == 0)
        {
            return null;
        }

        var properties = typeInfo.Properties;
        var exact = properties.FirstOrDefault(p => p.Name == name);
        if (exact is not null)
        {
            return exact;
        }

        if (!isJsonPath)
        {
            var clrMatch = properties.FirstOrDefault(p =>
                string.Equals((p.AttributeProvider as MemberInfo)?.Name, name, StringComparison.OrdinalIgnoreCase));
            if (clrMatch is not null)
            {
                return clrMatch;
            }
        }

        return properties.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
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
