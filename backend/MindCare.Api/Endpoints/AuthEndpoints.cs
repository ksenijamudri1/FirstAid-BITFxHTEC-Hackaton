using System.Net.Mail;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Dapper;
using Microsoft.AspNetCore.WebUtilities;
using MindCare.Api.Data;
using MindCare.Api.Models;
using MindCare.Api.Services;
using Npgsql;

namespace MindCare.Api.Endpoints;

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth");

        group.MapPost("/register", Register);
        group.MapPost("/login", Login);
        group.MapPost("/password-reset/request", RequestPasswordReset)
            .RequireRateLimiting("password-reset");
        group.MapPost("/password-reset/complete", CompletePasswordReset);

        app.MapGet("/api/me", async (HttpContext http, Db db) =>
        {
            await using var conn = await db.OpenAsync();
            var user = await conn.QuerySingleOrDefaultAsync<UserRow>(
                "SELECT * FROM users WHERE id = @id", new { id = http.User.UserId() });
            return user is null ? Results.Unauthorized() : Results.Ok(UserDto.From(user));
        }).RequireAuthorization();
    }

    private static async Task<IResult> Register(RegisterRequest req, Db db, TokenService tokens)
    {
        var errors = new Dictionary<string, string[]>();
        var email = req.Email?.Trim() ?? "";
        var name = req.FullName?.Trim() ?? "";
        var role = req.Role?.Trim().ToLowerInvariant() ?? "";

        if (!IsValidEmail(email)) errors["email"] = new[] { "Enter a valid email address." };
        if (string.IsNullOrWhiteSpace(req.Password) || req.Password.Length < 8)
            errors["password"] = new[] { "Password must be at least 8 characters long." };
        if (req.Password != req.ConfirmPassword)
            errors["confirmPassword"] = new[] { "Passwords do not match." };
        if (name.Length < 2) errors["fullName"] = new[] { "Enter your name." };
        if (req.DateOfBirth is null || req.DateOfBirth.Value.Date >= DateTime.Today ||
            req.DateOfBirth.Value.Date < DateTime.Today.AddYears(-120))
            errors["dateOfBirth"] = new[] { "Enter a valid date of birth." };
        if (!Roles.IsValid(role)) errors["role"] = new[] { "Choose a role." };
        // Psihoterapeuti nemaju registraciju - nalog se kreira prilikom kupovine proizvoda
        // (email, lozinka, PIB i matični broj firme), vidi "create-therapist" u README.
        if (role == Roles.Psychotherapist)
            errors["role"] = new[] { "Psychotherapist accounts are not registered here - they are provided when the product is purchased." };

        if (errors.Count > 0) return Results.ValidationProblem(errors);

        await using var conn = await db.OpenAsync();
        try
        {
            var user = await conn.QuerySingleAsync<UserRow>(
                """
                INSERT INTO users (email, password_hash, full_name, date_of_birth, role)
                VALUES (@email, @hash, @name, @dob, @role)
                RETURNING *
                """,
                new { email, hash = PasswordHasher.Hash(req.Password), name, dob = req.DateOfBirth!.Value.Date, role });

            return Results.Ok(new AuthResponse(tokens.CreateToken(user), UserDto.From(user)));
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["email"] = new[] { "An account with this email address already exists." }
            });
        }
    }

    private static async Task<IResult> Login(LoginRequest req, Db db, TokenService tokens)
    {
        await using var conn = await db.OpenAsync();
        var user = await conn.QuerySingleOrDefaultAsync<UserRow>(
            "SELECT * FROM users WHERE LOWER(email) = LOWER(@email)", new { email = req.Email?.Trim() ?? "" });

        if (user is null || !PasswordHasher.Verify(req.Password ?? "", user.PasswordHash))
            return Results.Problem("Incorrect email or password.", statusCode: 401);

        var requestedRole = req.Role?.Trim().ToLowerInvariant();
        if (requestedRole is not null &&
            (!Roles.IsValid(requestedRole) || !string.Equals(user.Role, requestedRole, StringComparison.OrdinalIgnoreCase)))
            return Results.Problem("Incorrect email or password.", statusCode: 401);

        return Results.Ok(new AuthResponse(tokens.CreateToken(user), UserDto.From(user)));
    }

    private static async Task<IResult> RequestPasswordReset(
        PasswordResetRequest request,
        Db db,
        PasswordResetEmailSender emailSender,
        IConfiguration config,
        ILoggerFactory loggerFactory,
        CancellationToken ct)
    {
        var logger = loggerFactory.CreateLogger("PasswordReset");
        var email = request.Email?.Trim() ?? "";
        if (!IsValidEmail(email))
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["email"] = new[] { "Enter a valid email address." }
            });

        var publicBaseUrl = config["Email:PublicBaseUrl"];
        if (!emailSender.IsConfigured || !Uri.TryCreate(publicBaseUrl, UriKind.Absolute, out var publicUri) ||
            (publicUri.Scheme != Uri.UriSchemeHttps && !(publicUri.IsLoopback && publicUri.Scheme == Uri.UriSchemeHttp)))
            return Results.Problem("Email delivery is not configured. Please contact the administrator.", statusCode: 503);

        const string genericMessage = "If the account exists, we will send an email with a link to reset your password.";
        await using var conn = await db.OpenAsync(ct);
        var userId = await conn.QuerySingleOrDefaultAsync<int?>(
            "SELECT id FROM users WHERE LOWER(email) = LOWER(@email)", new { email });
        if (userId is null) return Results.Ok(new { message = genericMessage });

        var token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var tokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        await using (var tx = await conn.BeginTransactionAsync(ct))
        {
            await conn.ExecuteAsync(
                "UPDATE password_reset_tokens SET used_at = NOW() WHERE user_id = @userId AND used_at IS NULL",
                new { userId }, tx);
            await conn.ExecuteAsync("""
                INSERT INTO password_reset_tokens (user_id, token_hash, expires_at)
                VALUES (@userId, @tokenHash, NOW() + INTERVAL '30 minutes')
                """, new { userId, tokenHash }, tx);
            await tx.CommitAsync(ct);
        }

        var resetUrl = $"{publicUri.ToString().TrimEnd('/')}/forgot-password.html?token={Uri.EscapeDataString(token)}";
        try
        {
            await emailSender.SendAsync(email, resetUrl, ct);
        }
        catch (SmtpException ex)
        {
            logger.LogError(ex, "Password reset email delivery failed.");
        }
        catch (SocketException ex)
        {
            logger.LogError(ex, "Password reset email delivery failed.");
        }

        return Results.Ok(new { message = genericMessage });
    }

    private static async Task<IResult> CompletePasswordReset(CompletePasswordResetRequest request, Db db)
    {
        if (string.IsNullOrWhiteSpace(request.Token) || request.Token.Length > 256)
            return Results.Problem("The password reset link is invalid or has expired.", statusCode: 400);
        if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 8)
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["password"] = new[] { "Password must be at least 8 characters long." }
            });

        var tokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(request.Token)));
        await using var conn = await db.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var userId = await conn.QuerySingleOrDefaultAsync<int?>("""
            SELECT user_id FROM password_reset_tokens
            WHERE token_hash = @tokenHash AND used_at IS NULL AND expires_at > NOW()
            FOR UPDATE
            """, new { tokenHash }, tx);
        if (userId is null)
        {
            await tx.RollbackAsync();
            return Results.Problem("The password reset link is invalid or has expired.", statusCode: 400);
        }

        await conn.ExecuteAsync("UPDATE users SET password_hash = @passwordHash WHERE id = @userId",
            new { passwordHash = PasswordHasher.Hash(request.Password), userId }, tx);
        await conn.ExecuteAsync("UPDATE password_reset_tokens SET used_at = NOW() WHERE token_hash = @tokenHash",
            new { tokenHash }, tx);
        await tx.CommitAsync();

        return Results.Ok(new { message = "Your password has been changed. You can now sign in." });
    }

    private sealed record PasswordResetRequest(string? Email);
    private sealed record CompletePasswordResetRequest(string? Token, string? Password);

    private static bool IsValidEmail(string email)
    {
        if (email.Length is < 3 or > 255) return false;
        try { return new MailAddress(email).Address == email; }
        catch { return false; }
    }
}
