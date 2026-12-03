using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using HawalaExchange.Infrastructure.Data;

namespace HawalaExchange.Infrastructure.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261201180000_CompressAuditPayloads")]
public sealed class CompressAuditPayloads : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        if (ActiveProvider != "Microsoft.EntityFrameworkCore.SqlServer")
            throw new NotSupportedException("Audit payload compression migration currently targets SQL Server only.");
        migrationBuilder.AddColumn<byte[]>("OldValueCompressed", "AuditLogs", type: "varbinary(max)", nullable: true);
        migrationBuilder.AddColumn<byte[]>("NewValueCompressed", "AuditLogs", type: "varbinary(max)", nullable: true);
        migrationBuilder.AddColumn<string>("OldValueRead", "AuditLogs", type: "nvarchar(max)", nullable: true,
            computedColumnSql: "COALESCE([OldValue],CONVERT(nvarchar(max),DECOMPRESS([OldValueCompressed])))", stored: false);
        migrationBuilder.AddColumn<string>("NewValueRead", "AuditLogs", type: "nvarchar(max)", nullable: true,
            computedColumnSql: "COALESCE([NewValue],CONVERT(nvarchar(max),DECOMPRESS([NewValueCompressed])))", stored: false);
        // Existing records are deliberately unchanged. Compact them only after all
        // readers have been deployed, using the separate, verifiable maintenance step.
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Restore every legacy string before removing the compressed representation.
        migrationBuilder.Sql("UPDATE dbo.AuditLogs SET OldValue=COALESCE(OldValue,CONVERT(nvarchar(max),DECOMPRESS(OldValueCompressed))), NewValue=COALESCE(NewValue,CONVERT(nvarchar(max),DECOMPRESS(NewValueCompressed))) WHERE OldValueCompressed IS NOT NULL OR NewValueCompressed IS NOT NULL;");
        migrationBuilder.DropColumn("OldValueRead", "AuditLogs");
        migrationBuilder.DropColumn("NewValueRead", "AuditLogs");
        migrationBuilder.DropColumn("OldValueCompressed", "AuditLogs");
        migrationBuilder.DropColumn("NewValueCompressed", "AuditLogs");
    }
}
