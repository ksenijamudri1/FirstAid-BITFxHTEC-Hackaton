using System.Data;
using Npgsql;

namespace MindCare.Api.Data;

/// <summary>Fabrika konekcija ka PostgreSQL bazi.</summary>
public class Db
{
    private readonly string _connectionString;

    public Db(IConfiguration config)
    {
        _connectionString = config.GetConnectionString("Default")
            ?? throw new InvalidOperationException("ConnectionStrings:Default is missing in appsettings.json");
    }

    public string ConnectionString => _connectionString;

    public async Task<NpgsqlConnection> OpenAsync(CancellationToken ct = default)
    {
        var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        return conn;
    }
}
