using Dapper;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.FileProviders;
using System.Threading.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using MindCare.Api.Ai;
using MindCare.Api.Data;
using MindCare.Api.Endpoints;
using MindCare.Api.Services;

// Dapper: kolone snake_case (full_name) -> svojstva PascalCase (FullName)
DefaultTypeMap.MatchNamesWithUnderscores = true;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

// ---------------------------------------------------------------------
// Servisi
// ---------------------------------------------------------------------
builder.Services.AddSingleton<Db>();
builder.Services.AddSingleton<TokenService>();
builder.Services.AddSingleton<PasswordResetEmailSender>();
builder.Services.AddRateLimiter(options => options.AddPolicy("password-reset", context =>
    RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5,
            Window = TimeSpan.FromHours(1),
            QueueLimit = 0,
            AutoReplenishment = true
        })));

// Tekstualni AI chat ostaje na postojećem servisu; emocije u sesijama uživo analiziraju audio modelom.
builder.Services.AddSingleton<IAiChatService, PlaceholderAiChatService>();
builder.Services.AddHttpClient<IAudioEmotionRecognizer, Emotion2VecClient>((_, client) =>
{
    client.BaseAddress = new Uri(config["Ai:EmotionServiceUrl"] ?? "http://127.0.0.1:8001/", UriKind.Absolute);
    client.Timeout = TimeSpan.FromSeconds(Math.Clamp(config.GetValue("Ai:EmotionTimeoutSeconds", 45), 1, 300));
});

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = config["Jwt:Issuer"],
            ValidateAudience = true,
            ValidAudience = config["Jwt:Audience"],
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = TokenService.GetKey(config),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1),
            NameClaimType = System.Security.Claims.ClaimTypes.Name,
            RoleClaimType = System.Security.Claims.ClaimTypes.Role,
        };
    });
builder.Services.AddAuthorization();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<BadRequestExceptionHandler>();

// CORS - da bi frontend mogao da se otvori i sa drugog servera (npr. VS Code Live Server)
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));

var app = builder.Build();

// ---------------------------------------------------------------------
// Baza: kreiranje baze i šeme pri startu
// ---------------------------------------------------------------------
try
{
    await DatabaseInitializer.InitializeAsync(config, app.Environment, app.Logger);
}
catch (Exception ex)
{
    app.Logger.LogCritical(ex,
        "Neuspešno povezivanje sa PostgreSQL bazom. Proverite ConnectionStrings:Default u appsettings.json.");
    throw;
}

// ---------------------------------------------------------------------
// Komanda: kreiranje naloga psihoterapeuta (pri kupovini proizvoda)
//   dotnet run -- create-therapist --email ... --password ... --pib ... --mb ...
// ---------------------------------------------------------------------
if (args.Length > 0 && args[0] == TherapistProvisioning.Command)
{
    Environment.ExitCode = await TherapistProvisioning.RunAsync(args, config.GetConnectionString("Default")!);
    return;
}

if (args.Length > 0 && args[0] == DemoDataSeeder.Command)
{
    Environment.ExitCode = await DemoDataSeeder.RunAsync(args, config.GetConnectionString("Default")!, app.Environment);
    return;
}

// ---------------------------------------------------------------------
// Middleware
// ---------------------------------------------------------------------
app.UseExceptionHandler();
app.UseCors();
app.UseRateLimiter();

// Frontend (HTML/CSS/JS) se servira iz foldera ../../frontend
var frontendPath = Path.GetFullPath(Path.Combine(app.Environment.ContentRootPath, config["Frontend:Path"] ?? "../../frontend"));
if (Directory.Exists(frontendPath))
{
    var files = new PhysicalFileProvider(frontendPath);
    app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = files,
        // Pregledač uvek proverava da li postoji nova verzija (ETag) - izmene se vide odmah
        OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = "no-cache"
    });
    app.Logger.LogInformation("Frontend se servira iz {Path}", frontendPath);
}
else
{
    app.Logger.LogWarning("Frontend folder nije pronađen: {Path}", frontendPath);
}

app.UseAuthentication();
app.UseAuthorization();

// ---------------------------------------------------------------------
// API
// ---------------------------------------------------------------------
app.MapGet("/api/health", () => Results.Ok(new { status = "ok", time = DateTime.UtcNow }));
app.MapAuthEndpoints();
app.MapSessionEndpoints();
app.MapTherapistEndpoints();
app.MapTherapySessionEndpoints();

app.Run();

// Potrebno za ILogger<Program> u endpointima
public partial class Program;

/// <summary>Neispravan zahtev (npr. loš JSON) vraća 400 umesto 500.</summary>
internal sealed class BadRequestExceptionHandler : Microsoft.AspNetCore.Diagnostics.IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception ex, CancellationToken ct)
    {
        if (ex is not BadHttpRequestException bad) return false;
        http.Response.StatusCode = bad.StatusCode;
        await http.Response.WriteAsJsonAsync(new
        {
            title = "Neispravan zahtev.",
            status = bad.StatusCode,
            detail = "Podaci u zahtevu nisu ispravni."
        }, ct);
        return true;
    }
}
