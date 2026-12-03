using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace Microsoft.Extensions.Hosting.Security;

public sealed class JwtSettings
{
    public const string Section = "Jwt";
    public string Issuer { get; set; } = "platform-auth";
    public string Audience { get; set; } = "platform-api";
    public string SecretKey { get; set; } = "";          // задається параметром-секретом AppHost (Jwt__SecretKey), ≥ 32 символи
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 7;

    public static SymmetricSecurityKey Key(JwtSettings s) => new(Encoding.UTF8.GetBytes(s.SecretKey));
    public static TokenValidationParameters Parameters(JwtSettings s) => new()
    {
        ValidateIssuer = true, ValidIssuer = s.Issuer,
        ValidateAudience = true, ValidAudience = s.Audience,
        ValidateIssuerSigningKey = true, IssuerSigningKey = Key(s),
        ValidateLifetime = true, ClockSkew = TimeSpan.FromSeconds(30)
    };
}

public static class JwtAuthenticationExtensions
{
    /// <summary>Валідація JWT, виданих Auth Service (Лаб. 09) — однакова для всіх мікросервісів.</summary>
    public static TBuilder AddJwtAuthentication<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        var s = builder.Configuration.GetSection(JwtSettings.Section).Get<JwtSettings>() ?? new JwtSettings();
        if (string.IsNullOrWhiteSpace(s.SecretKey) || s.SecretKey.Length < 32)
            s.SecretKey = "dev-only-insecure-key-change-me-0123456789";   // лише для запуску без AppHost
        builder.Services.Configure<JwtSettings>(o =>
        {
            o.Issuer = s.Issuer; o.Audience = s.Audience; o.SecretKey = s.SecretKey;
            o.AccessTokenMinutes = s.AccessTokenMinutes; o.RefreshTokenDays = s.RefreshTokenDays;
        });
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(o => { o.TokenValidationParameters = JwtSettings.Parameters(s); o.MapInboundClaims = true; });
        builder.Services.AddAuthorizationBuilder()
            .AddPolicy("Admin", p => p.RequireRole("Admin"))
            .AddPolicy("User", p => p.RequireRole("User", "Admin"));
        return builder;
    }

    /// <summary>
    /// Захист REST API мікросервісів без змін у контролерах: читання (GET) — публічне (guest);
    /// POST/PUT/PATCH — автентифікований користувач; DELETE — лише Admin. gRPC (внутрішній порт) не зачіпається.
    /// </summary>
    public static WebApplication UseApiWriteProtection(this WebApplication app)
    {
        app.UseAuthentication();
        app.UseAuthorization();
        app.Use(async (ctx, next) =>
        {
            var path = ctx.Request.Path;
            var method = ctx.Request.Method;
            if (path.StartsWithSegments("/api") && !HttpMethods.IsGet(method) && !HttpMethods.IsHead(method) && !HttpMethods.IsOptions(method))
            {
                if (ctx.User.Identity?.IsAuthenticated != true)
                {
                    ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    await ctx.Response.WriteAsJsonAsync(new { title = "Unauthorized", status = 401, detail = "Bearer token required for write operations" });
                    return;
                }
                if (HttpMethods.IsDelete(method) && !ctx.User.IsInRole("Admin"))
                {
                    ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                    await ctx.Response.WriteAsJsonAsync(new { title = "Forbidden", status = 403, detail = "Admin role required" });
                    return;
                }
            }
            await next();
        });
        return app;
    }
}
