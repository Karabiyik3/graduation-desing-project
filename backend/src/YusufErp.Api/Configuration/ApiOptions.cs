using Microsoft.Extensions.Options;

namespace YusufErp.Api.Configuration;

public sealed class ApiOptions
{
    public const string SectionName = "Api";
    public string ServiceName { get; set; } = string.Empty;
}

public sealed class ApiOptionsValidator : IValidateOptions<ApiOptions>
{
    public ValidateOptionsResult Validate(string? name, ApiOptions options)
    {
        return string.IsNullOrWhiteSpace(options.ServiceName) || options.ServiceName.Length > 80
            ? ValidateOptionsResult.Fail("Api:ServiceName is required and must be at most 80 characters.")
            : ValidateOptionsResult.Success;
    }
}
