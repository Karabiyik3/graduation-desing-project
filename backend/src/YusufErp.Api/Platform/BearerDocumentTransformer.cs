using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace YusufErp.Api.Platform;

public sealed class BearerDocumentTransformer : IOpenApiDocumentTransformer
{
    public Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        document.Components ??= new();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT",
            Description = "Use the accessToken from local Supabase sign-in. ERP permissions are checked on every request."
        };
        foreach (var path in document.Paths.Where(x => x.Key.StartsWith("/api/v1/", StringComparison.Ordinal)))
            foreach (var operation in path.Value.Operations?.Values.AsEnumerable() ?? Enumerable.Empty<OpenApiOperation>())
            {
                operation.Security ??= [];
                operation.Security.Add(new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("Bearer", document)] = [] });
            }
        return Task.CompletedTask;
    }
}
