using Microsoft.Extensions.Options;
using YusufErp.Api.Domain;

namespace YusufErp.Api.Configuration;

public sealed class ErpOptionsValidator(IHostEnvironment environment, IOptions<AuthOptions> auth) : IValidateOptions<ErpOptions>
{
    public ValidateOptionsResult Validate(string? name, ErpOptions options)
    {
        if (!options.Enabled) return ValidateOptionsResult.Success;
        try
        {
            ConnectionRules.ValidateRuntime(options.RuntimeConnection, environment.IsDevelopment(), auth.Value.Issuer);
            auth.Value.Validate(environment.IsDevelopment());
            return ValidateOptionsResult.Success;
        }
        catch (DomainException exception) { return ValidateOptionsResult.Fail(exception.Message); }
    }
}
