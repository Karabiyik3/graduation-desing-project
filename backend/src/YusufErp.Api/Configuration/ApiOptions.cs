using Microsoft.Extensions.Options;

namespace YusufErp.Api.Configuration;

public sealed class ApiOptions
{
    public const string SectionName = "Api";
    public string ServiceName { get; set; } = string.Empty;
    public string[] AllowedOrigins { get; set; } = [];
}

public sealed class ApiOptionsValidator(IHostEnvironment environment) : IValidateOptions<ApiOptions>
{
    public ValidateOptionsResult Validate(string? name, ApiOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.ServiceName) || options.ServiceName.Length > 80)
            return ValidateOptionsResult.Fail("Api:ServiceName is required and must be at most 80 characters.");
        foreach (var origin in options.AllowedOrigins)
            if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri) || origin != uri.GetLeftPart(UriPartial.Authority) ||
                !string.IsNullOrEmpty(uri.UserInfo) || !(uri.Scheme == "https" || environment.IsDevelopment() && uri.Scheme == "http" && AuthOptions.IsLoopback(uri)))
                return ValidateOptionsResult.Fail("Api:AllowedOrigins requires explicit HTTPS origins or local development loopback origins.");
        return ValidateOptionsResult.Success;
    }
}
