using Npgsql;

namespace MindCare.Api.Data;

/// <summary>
/// Pri startu aplikacije: kreira bazu ako ne postoji i izvršava database/schema.sql
/// (skripta je idempotentna - CREATE ... IF NOT EXISTS).
/// </summary>
public static class DatabaseInitializer
{
    public static async Task InitializeAsync(IConfiguration config, IHostEnvironment env, ILogger logger)
    {
        if (!config.GetValue("Database:ApplySchemaOnStartup", true))
        {
            logger.LogInformation("Automatic schema creation is disabled.");
            return;
        }

        var cs = new NpgsqlConnectionStringBuilder(config.GetConnectionString("Default"));
        var dbName = cs.Database ?? throw new InvalidOperationException("The connection string has no Database.");

        // 1) Kreiraj bazu ako ne postoji (povezivanje na sistemsku bazu 'postgres')
        var adminCs = new NpgsqlConnectionStringBuilder(cs.ConnectionString) { Database = "postgres" };
        await using (var admin = new NpgsqlConnection(adminCs.ConnectionString))
        {
            await admin.OpenAsync();
            await using var check = new NpgsqlCommand("SELECT 1 FROM pg_database WHERE datname = @n", admin);
            check.Parameters.AddWithValue("n", dbName);
            if (await check.ExecuteScalarAsync() is null)
            {
                // Ime baze ne može biti parametar - dozvoljavamo samo bezbedne znakove
                if (!dbName.All(c => char.IsLetterOrDigit(c) || c == '_'))
                    throw new InvalidOperationException($"Invalid database name: {dbName}");
                await using var create = new NpgsqlCommand($"CREATE DATABASE \"{dbName}\"", admin);
                await create.ExecuteNonQueryAsync();
                logger.LogInformation("Created database {Db}", dbName);
            }
        }

        // 2) Izvrši schema.sql
        var schemaPath = Path.GetFullPath(Path.Combine(env.ContentRootPath,
            config["Database:SchemaPath"] ?? "../../database/schema.sql"));
        if (!File.Exists(schemaPath))
        {
            logger.LogWarning("schema.sql not found at {Path} - skipping.", schemaPath);
            return;
        }

        var sql = await File.ReadAllTextAsync(schemaPath);
        await using var conn = new NpgsqlConnection(cs.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync();
        logger.LogInformation("Schema applied from {Path}", schemaPath);
    }
}
