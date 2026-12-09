using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

var jwtSection = builder.Configuration.GetSection("JwtSettings");

var issuer = jwtSection["Issuer"]
    ?? throw new InvalidOperationException("JWT Issuer missing.");

var audience = jwtSection["Audience"]
    ?? throw new InvalidOperationException("JWT Audience missing.");

var signingKeyBase64 = jwtSection["Key"]
    ?? throw new InvalidOperationException("JWT Signing Key missing.");

var keyBytes = Convert.FromBase64String(signingKeyBase64);

if (keyBytes.Length < 32)
{
  throw new InvalidOperationException(
      "JWT signing key must contain at least 32 bytes."
  );
}

var signingKey = new SymmetricSecurityKey(keyBytes);

builder.Services
    .AddAuthentication(options =>
    {
      options.DefaultAuthenticateScheme =
          JwtBearerDefaults.AuthenticationScheme;

      options.DefaultChallengeScheme =
          JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
      options.MapInboundClaims = false;

      options.TokenValidationParameters =
          new TokenValidationParameters
          {
            ValidateIssuer = true,
            ValidIssuer = issuer,

            ValidateAudience = true,
            ValidAudience = audience,

            ValidateLifetime = true,

            ValidateIssuerSigningKey = true,
            IssuerSigningKey = signingKey,

            NameClaimType = "name",
            RoleClaimType = "role",

            ClockSkew = TimeSpan.FromSeconds(30)
          };
    });

builder.Services.AddAuthorization(options =>
{
  options.AddPolicy("Authenticated", policy =>
  {
    policy.RequireAuthenticatedUser();
  });

  options.AddPolicy("AdminOnly", policy =>
  {
    policy.RequireAuthenticatedUser();
    policy.RequireRole("Admin");
  });

  options.AddPolicy("CustomerOrAdmin", policy =>
  {
    policy.RequireAuthenticatedUser();
    policy.RequireRole("Customer", "Admin");
  });
});

builder.Services.AddCors(options =>
{
  options.AddPolicy("Frontend", policy =>
  {
    policy.WithOrigins(
              "http://localhost:5173",
              "http://localhost:80",
              "http://localhost",
              "https://fstore.com"
          )
          .AllowAnyHeader()
          .AllowAnyMethod()
          .AllowCredentials();
  });
});

var app = builder.Build();

app.UseCors("Frontend");
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.MapReverseProxy();
app.Run();