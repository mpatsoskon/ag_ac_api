using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace RaceAggregator.Infrastructure.Auth;

public sealed class SigningKey
{
    private const int MinimumBytes = 32;
    private const int GeneratedBytes = 64;

    private SigningKey(byte[] bytes)
    {
        Key = new SymmetricSecurityKey(bytes);
    }

    public SymmetricSecurityKey Key { get; }

    public static SigningKey Create(JwtOptions options, IHostEnvironment environment, ILogger logger)
    {
        if (string.IsNullOrEmpty(options.SigningKey) && environment.IsDevelopment())
        {
            logger.LogWarning("No Jwt:SigningKey configured; tokens stop working when the app restarts.");
            return new SigningKey(RandomNumberGenerator.GetBytes(GeneratedBytes));
        }

        var bytes = Encoding.UTF8.GetBytes(options.SigningKey);
        if (bytes.Length < MinimumBytes)
        {
            throw new InvalidOperationException($"Jwt:SigningKey must be at least {MinimumBytes} bytes.");
        }

        return new SigningKey(bytes);
    }
}
