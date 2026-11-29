using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace RaceAggregator.Infrastructure.Auth;

// Fails startup rather than the first authenticated request; Development may leave the key empty.
internal sealed class SigningKeyValidation(IHostEnvironment environment) : IValidateOptions<JwtOptions>
{
    public ValidateOptionsResult Validate(string? name, JwtOptions options)
    {
        if (environment.IsDevelopment() && string.IsNullOrEmpty(options.SigningKey))
        {
            return ValidateOptionsResult.Success;
        }

        return SigningKey.HasMinimumLength(options.SigningKey)
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail($"Jwt:SigningKey must be at least {SigningKey.MinimumBytes} bytes.");
    }
}
