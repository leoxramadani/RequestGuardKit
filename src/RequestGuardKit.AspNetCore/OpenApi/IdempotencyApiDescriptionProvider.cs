using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;
using Microsoft.Extensions.Options;
using RequestGuardKit.Core;

namespace RequestGuardKit.AspNetCore;

/// <summary>
/// Automatically enriches OpenAPI / Swagger <see cref="ApiDescription"/> metadata
/// with the <c>Idempotency-Key</c> header parameter and <c>409</c> / <c>422</c>
/// responses for guarded endpoints.
/// </summary>
public sealed class IdempotencyApiDescriptionProvider(IOptions<IdempotencyOptions> options) : IApiDescriptionProvider
{
    private readonly IdempotencyOptions _options = options.Value;

    /// <inheritdoc />
    public int Order => 1000;

    /// <inheritdoc />
    public void OnProvidersExecuting(ApiDescriptionProviderContext context)
    {
        foreach (var description in context.Results)
        {
            if (!IsInterceptableMethod(description.HttpMethod))
                continue;

            var endpointMetadata = description.ActionDescriptor.EndpointMetadata
                .OfType<IdempotentAttribute>()
                .FirstOrDefault();

            if (!_options.ApplyGlobally && endpointMetadata is null)
                continue;

            var requireKey = endpointMetadata is { HasRequireKeyOverride: true }
                ? endpointMetadata.RequireKey
                : _options.RequireKey;

            if (!description.ParameterDescriptions.Any(p =>
                    string.Equals(p.Name, _options.HeaderName, StringComparison.OrdinalIgnoreCase)
                    && p.Source == BindingSource.Header))
            {
                description.ParameterDescriptions.Add(new ApiParameterDescription
                {
                    Name = _options.HeaderName,
                    Source = BindingSource.Header,
                    Type = typeof(string),
                    IsRequired = requireKey,
                    DefaultValue = null
                });
            }

            AddResponseTypeIfMissing(description, _options.ConflictStatusCode);
            AddResponseTypeIfMissing(description, _options.FingerprintMismatchStatusCode);
        }
    }

    /// <inheritdoc />
    public void OnProvidersExecuted(ApiDescriptionProviderContext context)
    {
    }

    private static bool IsInterceptableMethod(string? method)
        => string.Equals(method, HttpMethods.Post, StringComparison.OrdinalIgnoreCase)
        || string.Equals(method, HttpMethods.Put, StringComparison.OrdinalIgnoreCase)
        || string.Equals(method, HttpMethods.Patch, StringComparison.OrdinalIgnoreCase);

    private static void AddResponseTypeIfMissing(ApiDescription description, int statusCode)
    {
        if (description.SupportedResponseTypes.Any(r => r.StatusCode == statusCode))
            return;

        description.SupportedResponseTypes.Add(new ApiResponseType
        {
            StatusCode = statusCode,
            Type = typeof(ProblemDetails),
            ModelMetadata = null!
        });
    }
}
