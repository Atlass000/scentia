using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Scentia.Identity.Domain;

namespace Scentia.Identity.Infrastructure;

public sealed class ShortLivedTokenOptions : DataProtectionTokenProviderOptions
{
    public ShortLivedTokenOptions()
    {
        Name = ProviderName;
        TokenLifespan = TimeSpan.FromHours(1);
    }

    public const string ProviderName = "ShortLived";
}

/// <summary>Token provider for password reset links: valid for one hour instead of the 24 hours of confirmation links.</summary>
public sealed class ShortLivedTokenProvider(
    IDataProtectionProvider dataProtection,
    IOptions<ShortLivedTokenOptions> options,
    ILogger<DataProtectorTokenProvider<AppUser>> logger)
    : DataProtectorTokenProvider<AppUser>(dataProtection, options, logger);
