using System.Text.Json.Nodes;
using Microsoft.OpenApi;

namespace SarifDesk.Web.Api;

/// <summary>
/// The parts of <c>/openapi/v1.json</c> the generator cannot work out from the endpoints (FR-014).
/// </summary>
public static class OpenApiSetup
{
    private const string Scheme = "ApiKey";

    /// <summary>Registers document generation with the bearer scheme and the triage state values.</summary>
    public static IServiceCollection AddSarifDeskOpenApi(this IServiceCollection services) =>
        services.AddOpenApi(options =>
        {
            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Components ??= new OpenApiComponents();
                document.Components.SecuritySchemes = new Dictionary<string, IOpenApiSecurityScheme>
                {
                    [Scheme] = new OpenApiSecurityScheme
                    {
                        Type = SecuritySchemeType.Http,
                        Scheme = "bearer",
                        Description = "API key: sdk_<keyId>_<secret>.",
                    },
                };

                // Every documented route is under /api/v1 and needs a key.
                document.Security = [new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(Scheme, document)] = [] }];
                return Task.CompletedTask;
            });

            options.AddSchemaTransformer((schema, context, _) =>
            {
                // State is a string in C# so that a bad value gets a field error; document what it accepts.
                if (context.JsonTypeInfo.Type == typeof(TriageUpdate) && schema.Properties is not null)
                {
                    schema.Properties["state"] = new OpenApiSchema
                    {
                        Type = JsonSchemaType.String,
                        Enum = [.. Enum.GetNames<Core.Findings.TriageState>().Select(name => (JsonNode)JsonValue.Create(name)!)],
                    };
                }

                return Task.CompletedTask;
            });
        });
}
