using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace FStore.Common.Auth;

public static class JwtAuthenticationExtensions
{
  /// <summary>
  /// Registers validated <see cref="JwtOptions"/> (section <c>Jwt</c>), JWT bearer authentication,
  /// the shared authorization policies and <see cref="ICurrentUser"/>.
  /// The app fails at startup when the configuration is missing or invalid.
  /// </summary>
  public static IServiceCollection AddFStoreJwtAuth(this IServiceCollection services, IConfiguration configuration)
  {
    services.AddJwtOptions(configuration);

    services
      .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
      .AddJwtBearer();

    services
      .AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
      .Configure<IOptions<JwtOptions>>((bearer, jwt) =>
      {
        var options = jwt.Value;
        bearer.MapInboundClaims = false;
        bearer.TokenValidationParameters = new TokenValidationParameters
        {
          ValidateIssuer = true,
          ValidIssuer = options.Issuer,
          ValidateAudience = true,
          ValidAudience = options.Audience,
          ValidateLifetime = true,
          ValidateIssuerSigningKey = true,
          IssuerSigningKey = new SymmetricSecurityKey(Convert.FromBase64String(options.SigningKeyBase64)),
          NameClaimType = "name",
          RoleClaimType = "role",
          ClockSkew = TimeSpan.FromSeconds(30)
        };
      });

    services.AddAuthorization(options =>
    {
      options.AddPolicy(AuthPolicies.Authenticated, policy => policy.RequireAuthenticatedUser());
      options.AddPolicy(AuthPolicies.AdminOnly, policy =>
      {
        policy.RequireAuthenticatedUser();
        policy.RequireRole(AuthPolicies.AdminRole);
      });
      options.AddPolicy(AuthPolicies.ServiceOnly, policy =>
      {
        policy.RequireAuthenticatedUser();
        policy.RequireRole(AuthPolicies.ServiceRole);
      });
      options.AddPolicy(AuthPolicies.CustomerOrAdmin, policy =>
      {
        policy.RequireAuthenticatedUser();
        policy.RequireRole(AuthPolicies.CustomerRole, AuthPolicies.AdminRole);
      });
      options.AddPolicy(AuthPolicies.VendorOrAdmin, policy =>
      {
        policy.RequireAuthenticatedUser();
        policy.RequireRole(AuthPolicies.VendorRole, AuthPolicies.AdminRole);
      });

      // One policy per permission, named after it (for example "products.edit.own").
      foreach (var permission in Permissions.All)
      {
        options.AddPolicy(permission, policy => policy.AddRequirements(new PermissionRequirement(permission)));
      }
    });

    services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();
    services.AddSingleton<IServiceTokenProvider, ServiceTokenProvider>();
    services.AddHttpContextAccessor();
    services.AddScoped<ICurrentUser, HttpContextCurrentUser>();

    return services;
  }

  /// <summary>Binds and validates <see cref="JwtOptions"/> only. Identity uses this to issue tokens.</summary>
  public static IServiceCollection AddJwtOptions(this IServiceCollection services, IConfiguration configuration)
  {
    services
      .AddOptions<JwtOptions>()
      .Bind(configuration.GetSection(JwtOptions.SectionName))
      .Validate(o => !string.IsNullOrWhiteSpace(o.Issuer), "Jwt:Issuer is required.")
      .Validate(o => !string.IsNullOrWhiteSpace(o.Audience), "Jwt:Audience is required.")
      .Validate(o => o.AccessTokenMinutes > 0, "Jwt:AccessTokenMinutes must be positive.")
      .Validate(o => o.RefreshTokenDays > 0, "Jwt:RefreshTokenDays must be positive.")
      .Validate(o => IsValidKey(o.SigningKeyBase64),
        "Jwt:SigningKeyBase64 is required, must be valid Base64 and decode to at least 32 bytes.")
      .ValidateOnStart();

    return services;
  }

  internal static bool IsValidKey(string? value)
  {
    if (string.IsNullOrWhiteSpace(value)) return false;
    var buffer = new byte[value.Length];
    return Convert.TryFromBase64String(value, buffer, out var written) && written >= 32;
  }
}
