using Auth.Api.Controllers;
using Auth.Api.Data;
using Auth.Api.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting.Security;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.AddJwtAuthentication();   // ті самі налаштування валідації, що й у мікросервісах

// Окрема база IdentityDb (Aspire передає ConnectionStrings:IdentityDb)
builder.Services.AddDbContext<AuthDbContext>(o => o.UseSqlServer(builder.Configuration.GetConnectionString("IdentityDb")
    ?? throw new InvalidOperationException("Connection string 'IdentityDb' is missing")));
builder.Services.AddHealthChecks().AddDbContextCheck<AuthDbContext>("identity-db", tags: ["ready"]);

// AddIdentityCore + ролі + стандартні провайдери одноразових токенів (email confirmation, password reset)
builder.Services.AddIdentityCore<ApplicationUser>(o =>
    {
        o.Password.RequiredLength = 8;
        o.Password.RequireDigit = true;
        o.Password.RequireUppercase = true;
        o.Password.RequireNonAlphanumeric = false;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        o.User.RequireUniqueEmail = true;
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<AuthDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders();

builder.Services.AddSingleton<IJwtTokenService, JwtTokenService>();
builder.Services.AddSingleton<LogEmailSender>();
builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();
app.MapDefaultEndpoints();

// Міграції + ролі User/Admin + адміністратор (пароль — параметр-секрет AppHost Auth__AdminPassword)
using (var scope = app.Services.CreateScope())
{
    await scope.ServiceProvider.GetRequiredService<AuthDbContext>().Database.MigrateAsync();
    var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
    foreach (var role in new[] { Roles.User, Roles.Admin })
        if (!await roles.RoleExistsAsync(role)) await roles.CreateAsync(new IdentityRole(role));

    var adminEmail = app.Configuration["Auth:AdminEmail"] ?? "admin@platform.local";
    var adminPassword = app.Configuration["Auth:AdminPassword"];
    var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
    if (!string.IsNullOrWhiteSpace(adminPassword) && await users.FindByEmailAsync(adminEmail) is null)
    {
        var admin = new ApplicationUser { UserName = adminEmail, Email = adminEmail, EmailConfirmed = true, FullName = "Administrator" };
        var created = await users.CreateAsync(admin, adminPassword);
        if (created.Succeeded) await users.AddToRolesAsync(admin, [Roles.User, Roles.Admin]);
        else app.Logger.LogWarning("Admin seed failed: {Errors}", string.Join("; ", created.Errors.Select(e => e.Description)));
    }
}

app.UseExceptionHandler();
app.UseSwagger();
app.UseSwaggerUI();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
app.Run();
