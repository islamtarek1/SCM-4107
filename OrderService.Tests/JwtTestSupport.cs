using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace OrderService.Tests;

public static class JwtTestConstants
{
    public const string SigningKey = "Stage-4-Test-Secret-Key-4107-Long-Enough";
    public const string Issuer = "scm-4107-order-service";
    public const string Audience = "scm-4107-clients";
}

public static class JwtTestTokenFactory
{
    public static string CreateUserToken() =>
        CreateToken("user", "User", DateTime.UtcNow.AddMinutes(30));

    public static string CreateAdministratorToken() =>
        CreateToken("admin", "Administrator", DateTime.UtcNow.AddMinutes(30));

    public static string CreateExpiredToken() =>
        CreateToken("admin", "Administrator", DateTime.UtcNow.AddMinutes(-30));

    public static string CreateInvalidIssuerToken() =>
        CreateToken("admin", "Administrator", DateTime.UtcNow.AddMinutes(30), issuer: "invalid-issuer");

    public static string CreateInvalidAudienceToken() =>
        CreateToken("admin", "Administrator", DateTime.UtcNow.AddMinutes(30), audience: "invalid-audience");

    public static string CreateInvalidSignatureToken()
    {
        var token = CreateToken(
            "admin",
            "Administrator",
            DateTime.UtcNow.AddMinutes(30),
            signingKey: "Different-Test-Secret-Key-4107-Invalid");
        return token;
    }

    private static string CreateToken(
        string subject,
        string role,
        DateTime expires,
        string? issuer = null,
        string? audience = null,
        string? signingKey = null)
    {
        var notBefore = expires > DateTime.UtcNow
            ? DateTime.UtcNow.AddMinutes(-1)
            : expires.AddMinutes(-10);

        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(signingKey ?? JwtTestConstants.SigningKey)),
            SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: issuer ?? JwtTestConstants.Issuer,
            audience: audience ?? JwtTestConstants.Audience,
            claims:
            [
                new Claim(JwtRegisteredClaimNames.Sub, subject),
                new Claim("role", role)
            ],
            notBefore: notBefore,
            expires: expires,
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
