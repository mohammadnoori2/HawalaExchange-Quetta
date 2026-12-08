using System.Text.RegularExpressions;
using HawalaExchange.Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace HawalaExchange.Infrastructure.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261208180000_DefaultDestinationCommissionPreviewRates")]
public sealed class DefaultDestinationCommissionPreviewRates : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => Apply(migrationBuilder, restoreOldPreview: false);

    protected override void Down(MigrationBuilder migrationBuilder) => Apply(migrationBuilder, restoreOldPreview: true);

    private static void Apply(MigrationBuilder builder, bool restoreOldPreview)
    {
        if (builder.ActiveProvider != "Microsoft.EntityFrameworkCore.SqlServer") return;

        using var stream = typeof(DefaultDestinationCommissionPreviewRates).Assembly
            .GetManifestResourceStream("HawalaExchange.Infrastructure.Sql.ConsolidatedDatabaseObjects.sql")!;
        using var reader = new StreamReader(stream);
        var procedure = Regex.Split(reader.ReadToEnd(), @"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)
            .Single(batch => batch.Contains("PROCEDURE [dbo].[usp_ProcessPeriodicCommission_v1]", StringComparison.OrdinalIgnoreCase));
        procedure = Regex.Replace(procedure.Trim(), @"^CREATE\s+PROCEDURE", "CREATE OR ALTER PROCEDURE", RegexOptions.IgnoreCase);
        if (restoreOldPreview)
            procedure = procedure.Replace("CASE WHEN @Mode = N'Preview' THEN @CommissionPerLakhAfn ELSE 0 END", "0", StringComparison.Ordinal);
        builder.Sql("SET ANSI_NULLS ON; SET QUOTED_IDENTIFIER ON; EXEC(N'" +
            procedure.Replace("'", "''", StringComparison.Ordinal) + "');");
    }
}
