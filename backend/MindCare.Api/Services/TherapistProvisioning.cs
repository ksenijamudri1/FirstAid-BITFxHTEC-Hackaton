using System.Net.Mail;
using System.Text.RegularExpressions;
using Npgsql;

namespace MindCare.Api.Services;

/// <summary>
/// Kreiranje naloga psihoterapeuta (poziva se pri kupovini proizvoda - registracije u aplikaciji nema).
///
///   dotnet run -- create-therapist --email dr@firma.rs --password "Lozinka123" --pib 123456789 --mb 12345678
///                 [--name "Ime Prezime"] [--company "Naziv firme"]
/// </summary>
public static class TherapistProvisioning
{
    public const string Command = "create-therapist";

    public static async Task<int> RunAsync(string[] args, string connectionString)
    {
        var opts = ParseOptions(args.Skip(1).ToArray());
        string Get(string key) => opts.TryGetValue(key, out var v) ? v.Trim() : "";

        var email = Get("email");
        var password = opts.TryGetValue("password", out var pw) ? pw : "";
        var pib = Get("pib");
        var mb = Get("mb");
        var name = Get("name");
        var company = Get("company");

        var errors = new List<string>();
        if (!IsValidEmail(email)) errors.Add("--email: invalid email address");
        if (password.Length < 8) errors.Add("--password: at least 8 characters");
        if (!Regex.IsMatch(pib, "^[0-9]{9}$")) errors.Add("--pib: the tax ID (PIB) must have exactly 9 digits");
        if (!Regex.IsMatch(mb, "^[0-9]{8}$")) errors.Add("--mb: the company registration number must have exactly 8 digits");

        if (errors.Count > 0)
        {
            Console.Error.WriteLine("Errors:\n  " + string.Join("\n  ", errors));
            Console.Error.WriteLine(
                "\nUsage: dotnet run -- create-therapist --email dr@company.com --password \"Password123\" " +
                "--pib 123456789 --mb 12345678 [--name \"First Last\"] [--company \"Company name\"]");
            return 1;
        }

        if (name.Length == 0) name = email.Split('@')[0];

        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        try
        {
            await using var insertUser = new NpgsqlCommand(
                """
                INSERT INTO users (email, password_hash, full_name, date_of_birth, role)
                VALUES (@email, @hash, @name, NULL, 'psychotherapist') RETURNING id
                """, conn, tx);
            insertUser.Parameters.AddWithValue("email", email);
            insertUser.Parameters.AddWithValue("hash", PasswordHasher.Hash(password));
            insertUser.Parameters.AddWithValue("name", name);
            var id = (int)(await insertUser.ExecuteScalarAsync())!;

            await using var insertProfile = new NpgsqlCommand(
                """
                INSERT INTO therapist_profiles (user_id, company_pib, company_registration_no, company_name)
                VALUES (@id, @pib, @mb, @company)
                """, conn, tx);
            insertProfile.Parameters.AddWithValue("id", id);
            insertProfile.Parameters.AddWithValue("pib", pib);
            insertProfile.Parameters.AddWithValue("mb", mb);
            insertProfile.Parameters.AddWithValue("company", company.Length == 0 ? DBNull.Value : company);
            await insertProfile.ExecuteNonQueryAsync();

            await tx.CommitAsync();
            Console.WriteLine($"Created psychotherapist account #{id}: {email} (tax ID {pib}, reg. no. {mb})");
            return 0;
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            Console.Error.WriteLine($"An account with the email address {email} already exists.");
            return 1;
        }
    }

    private static Dictionary<string, string> ParseOptions(string[] args)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--")) continue;
            var key = args[i][2..];
            result[key] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "";
        }
        return result;
    }

    private static bool IsValidEmail(string email)
    {
        try { return email.Length > 3 && new MailAddress(email).Address == email; }
        catch { return false; }
    }
}
