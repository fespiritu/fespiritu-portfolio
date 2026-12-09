// TRAINING SAMPLE: deliberately vulnerable. Not compiled into the app. See README.md.
using Microsoft.IdentityModel.Tokens;

namespace Samples.Vulnerable;

public static class TokenSetup
{
    // TRUE POSITIVE (CWE-347): signature and lifetime are not validated, so a forged or
    // expired token is accepted as long as it parses.
    public static TokenValidationParameters Parameters() => new()
    {
        ValidateIssuer = false,
        ValidateAudience = false,
        ValidateLifetime = false,
        ValidateIssuerSigningKey = false,
        RequireSignedTokens = false,
    };
}
