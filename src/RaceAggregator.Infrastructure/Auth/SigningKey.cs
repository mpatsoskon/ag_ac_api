using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace RaceAggregator.Infrastructure.Auth;

public sealed class SigningKey
{
    internal const int MinimumBytes = 32;
    private const int GeneratedBytes = 64;

    private SigningKey(byte[] bytes)
    {
        Key = new SymmetricSecurityKey(bytes);
    }

    public SymmetricSecurityKey Key { get; }

    internal static bool HasMinimumLength(string key) => Encoding.UTF8.GetByteCount(key) >= MinimumBytes;

    public static SigningKey Create(JwtOptions options, IHostEnvironment environment, ILogger logger)
    {
        if (string.IsNullOrEmpty(options.SigningKey) && environment.IsDevelopment())
        {
            logger.LogWarning("No Jwt:SigningKey configured; tokens stop working when the app restarts.");
            return new SigningKey(RandomNumberGenerator.GetBytes(GeneratedBytes));
        }

        if (!HasMinimumLength(options.SigningKey))
        {
            throw new InvalidOperationException($"Jwt:SigningKey must be at least {MinimumBytes} bytes.");
        }

        return new SigningKey(Encoding.UTF8.GetBytes(options.SigningKey));
    }
}
