using HawalaExchange.Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace HawalaExchange.Infrastructure.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261204120000_UseConvertedPrincipalInSelectionTotals")]
public sealed class UseConvertedPrincipalInSelectionTotals : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        if (ActiveProvider != "Microsoft.EntityFrameworkCore.SqlServer") return;
        const string currency = "COALESCE(IndependentCurrency,Currency)";
        const string amount = "CASE WHEN IndependentId IS NULL THEN Amount ELSE IndependentAmount END";
        const string settlement = "Converted IS NOT NULL AND SettlementCurrency<>Currency";
        Apply(migrationBuilder, AddHawalaSelectionTotalsProcedure.ProcedureSql
            .Replace(currency, $"CASE WHEN IndependentId IS NOT NULL THEN IndependentCurrency WHEN {settlement} THEN SettlementCurrency ELSE Currency END")
            .Replace(amount, $"CASE WHEN IndependentId IS NOT NULL THEN IndependentAmount WHEN {settlement} THEN CONVERT(decimal(28,8),Converted) ELSE Amount END"));
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        if (ActiveProvider == "Microsoft.EntityFrameworkCore.SqlServer")
            Apply(migrationBuilder, AddHawalaSelectionTotalsProcedure.ProcedureSql);
    }

    private static void Apply(MigrationBuilder migrationBuilder, string procedure) =>
        migrationBuilder.Sql("EXEC(N'" + procedure.Replace("'", "''") + "');");
}
