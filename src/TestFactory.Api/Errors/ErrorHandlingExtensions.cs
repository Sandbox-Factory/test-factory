using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;

namespace TestFactory.Api.Errors;

public static class ErrorHandlingExtensions
{
    /// <summary>
    /// Registers ProblemDetails (with a <c>traceId</c> on every error), the global exception handler,
    /// and validation errors keyed by JSON field names.
    /// </summary>
    public static IServiceCollection AddApiErrorHandling(this IServiceCollection services)
    {
        services.AddProblemDetails(options =>
            options.CustomizeProblemDetails = context =>
                context.ProblemDetails.Extensions["traceId"] = GlobalExceptionHandler.GetTraceId(context.HttpContext));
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
                // JSON deserialization errors are keyed by JSON path ("$.amount"); use the field name instead.
                var jsonPathKeys = context.ModelState.Keys.Where(k => k.StartsWith("$.", StringComparison.Ordinal)).ToList();
                if (jsonPathKeys.Count > 0)
                {
                    // The body could not be read, so the follow-up "The request field is required." error is noise.
                    foreach (var parameter in context.ActionDescriptor.Parameters
                                 .Where(p => p.BindingInfo?.BindingSource == BindingSource.Body))
                    {
                        context.ModelState.Remove(parameter.BindingInfo?.BinderModelName ?? parameter.Name);
                    }
                }

                foreach (var key in jsonPathKeys)
                {
                    var errors = context.ModelState[key]!.Errors.ToList();
                    context.ModelState.Remove(key);
                    foreach (var error in errors)
                    {
                        context.ModelState.AddModelError(key[2..], error.ErrorMessage);
                    }
                }

                return defaultFactory(context);
            };
        });

        return services;
    }
}
