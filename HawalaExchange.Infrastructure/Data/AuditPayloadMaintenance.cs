using System.Data;
using System.Reflection;
using Microsoft.EntityFrameworkCore;

namespace HawalaExchange.Infrastructure.Data;

public static class AuditPayloadMaintenance
{
    public static async Task<long> CompactAsync(ApplicationDbContext context, string expectedDatabaseName, CancellationToken ct = default)
    {
        if (!context.Database.IsSqlServer()) throw new NotSupportedException("Audit compaction requires SQL Server.");
        if (context.Database.CurrentTransaction is not null) throw new InvalidOperationException("Audit compaction must run outside a financial transaction.");
        var connection = context.Database.GetDbConnection();
        if (!string.Equals(connection.Database, expectedDatabaseName, StringComparison.Ordinal))
            throw new InvalidOperationException("Unexpected database; audit compaction refused.");
        using var resource = typeof(AuditPayloadMaintenance).Assembly.GetManifestResourceStream("HawalaExchange.Infrastructure.Sql.Maintenance.CompactAuditPayloads.sql")!;
        using var reader = new StreamReader(resource);
        var sql = await reader.ReadToEndAsync(ct);
        var opened = connection.State != ConnectionState.Open;
        if (opened) await connection.OpenAsync(ct);
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.CommandTimeout = 600;
            var database = command.CreateParameter(); database.ParameterName = "@ExpectedDatabaseName"; database.Value = expectedDatabaseName; command.Parameters.Add(database);
            var batch = command.CreateParameter(); batch.ParameterName = "@BatchSize"; batch.Value = 50; command.Parameters.Add(batch);
            return Convert.ToInt64(await command.ExecuteScalarAsync(ct));
        }
        finally { if (opened) await connection.CloseAsync(); }
    }
}
