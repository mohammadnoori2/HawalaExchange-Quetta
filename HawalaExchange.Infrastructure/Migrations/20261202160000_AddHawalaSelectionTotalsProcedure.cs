using HawalaExchange.Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace HawalaExchange.Infrastructure.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261202160000_AddHawalaSelectionTotalsProcedure")]
public sealed class AddHawalaSelectionTotalsProcedure : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        if (ActiveProvider != "Microsoft.EntityFrameworkCore.SqlServer") return;
        migrationBuilder.Sql(ProcedureSql);
    }

    internal const string ProcedureSql = """
            CREATE OR ALTER PROCEDURE dbo.usp_HawalaSelectionTotals
                @TenantId bigint, @Ids nvarchar(max)
            AS
            BEGIN
                SET NOCOUNT ON;
                SELECT DISTINCT CONVERT(bigint, value) Id INTO #Ids FROM OPENJSON(@Ids);
                CREATE UNIQUE CLUSTERED INDEX IX_Ids ON #Ids(Id);

                SELECT h.Id, h.CorrespondentId, COALESCE(c.Name,N'بدون نمایندگی') Correspondent,
                    CONVERT(bit,CASE WHEN h.Status='Cancel' THEN 1 ELSE 0 END) Cancelled,
                    src.Code Currency, dst.Code SettlementCurrency, v.TargetAmount Converted,
                    CONVERT(decimal(28,8),CASE WHEN h.HawalaType='HawalaSend' THEN COALESCE(h.ToAmount,h.FromAmount) ELSE h.FromAmount END) Amount,
                    CONVERT(bit,CASE WHEN EXISTS (
                        SELECT 1 FROM dbo.CorrespondentSettlementConversionHawalas l
                        JOIN dbo.CorrespondentSettlementConversions sc ON sc.Id=l.ConversionId AND sc.TenantId=@TenantId
                        JOIN dbo.Transactions t ON t.Id=sc.TransactionId AND t.TenantId=@TenantId AND t.Status<>'Cancel'
                        WHERE l.HawalaId=h.Id AND l.TenantId=@TenantId) THEN 1 ELSE 0 END) HasConversion,
                    m.Id IndependentId, mc.Code IndependentCurrency, m.ToAmount IndependentAmount
                INTO #Rows
                FROM #Ids i
                JOIN dbo.Hawalas h ON h.Id=i.Id AND h.TenantId=@TenantId AND h.IsDeleted=0
                LEFT JOIN dbo.Correspondents c ON c.Id=h.CorrespondentId AND c.TenantId=@TenantId
                JOIN dbo.Currencies src ON src.Id=CASE WHEN h.HawalaType='HawalaSend' THEN h.ToCurrencyId ELSE h.FromCurrencyId END
                OUTER APPLY (
                    SELECT TOP (1) val.TargetCurrencyId,val.TargetAmount
                    FROM dbo.CorrespondentSettlementValuations val
                    JOIN dbo.CorrespondentSettlementConversions sc ON sc.Id=val.ConversionId AND sc.TenantId=@TenantId
                    JOIN dbo.Transactions t ON t.Id=sc.TransactionId AND t.TenantId=@TenantId AND t.Status<>'Cancel'
                    WHERE val.TenantId=@TenantId AND val.HawalaId=h.Id
                    ORDER BY val.ConversionId DESC
                ) v
                LEFT JOIN dbo.Currencies dst ON dst.Id=COALESCE(v.TargetCurrencyId,c.SettlementCurrencyId)
                LEFT JOIN dbo.MoneyExchangeOperations m ON m.LinkedHawalaId=h.Id AND m.TenantId=@TenantId AND m.IsDeleted=0
                LEFT JOIN dbo.Currencies mc ON mc.Id=m.ToCurrencyId;

                SELECT CorrespondentId, MAX(Correspondent) correspondent, SettlementCurrency currency, Cancelled cancelled,
                    SUM(CASE WHEN Currency=SettlementCurrency THEN Amount ELSE 0 END) native,
                    SUM(CASE WHEN Currency<>SettlementCurrency THEN COALESCE(Converted,0) ELSE 0 END) converted
                INTO #Agreements FROM #Rows WHERE SettlementCurrency IS NOT NULL
                GROUP BY CorrespondentId,SettlementCurrency,Cancelled;

                SELECT (
                    SELECT (SELECT COUNT(*) FROM #Ids) [count],
                      (SELECT COUNT(*) FROM #Ids)-(SELECT COUNT(*) FROM #Rows) missing,
                      (SELECT COUNT(*) FROM #Rows WHERE Cancelled=0 AND SettlementCurrency IS NULL) withoutAgreement,
                      (SELECT COUNT(*) FROM #Rows WHERE Cancelled=0 AND Currency<>SettlementCurrency AND Converted IS NULL AND HasConversion=0) pending,
                      (SELECT COUNT(*) FROM #Rows WHERE Cancelled=0 AND Currency<>SettlementCurrency AND Converted IS NULL AND HasConversion=1) incomplete,
                      (SELECT COUNT(*) FROM #Rows WHERE Cancelled=0 AND IndependentId IS NOT NULL AND IndependentCurrency IS NULL) independentIncomplete,
                      JSON_QUERY((SELECT Currency currency,Cancelled cancelled,CONVERT(varchar(70),SUM(Amount)) amount FROM #Rows GROUP BY Currency,Cancelled FOR JSON PATH)) originals,
                      JSON_QUERY((SELECT Currency [from],SettlementCurrency [to],Cancelled cancelled,CONVERT(varchar(70),SUM(Amount)) source,CONVERT(varchar(70),SUM(Converted)) target
                        FROM #Rows WHERE Currency<>SettlementCurrency AND Converted IS NOT NULL GROUP BY Currency,SettlementCurrency,Cancelled FOR JSON PATH)) conversions,
                      JSON_QUERY((SELECT Currency [from],IndependentCurrency [to],Cancelled cancelled,CONVERT(varchar(70),SUM(Amount)) source,CONVERT(varchar(70),SUM(IndependentAmount)) target
                        FROM #Rows WHERE IndependentCurrency IS NOT NULL GROUP BY Currency,IndependentCurrency,Cancelled FOR JSON PATH)) independentConversions,
                      JSON_QUERY((SELECT correspondent,currency,cancelled,CONVERT(varchar(70),native) native,CONVERT(varchar(70),converted) converted FROM #Agreements FOR JSON PATH)) agreements,
                      JSON_QUERY((SELECT currency,CONVERT(varchar(70),SUM(CONVERT(decimal(28,8),native)+CONVERT(decimal(28,8),converted))) amount FROM #Agreements WHERE cancelled=0 GROUP BY currency FOR JSON PATH)) grand,
                      JSON_QUERY((SELECT Currency currency,CONVERT(varchar(70),SUM(Amount)) amount FROM #Rows WHERE Cancelled=0 AND Converted IS NULL AND HasConversion=0 AND (SettlementCurrency IS NULL OR Currency<>SettlementCurrency) GROUP BY Currency FOR JSON PATH)) unconverted,
                      JSON_QUERY((SELECT COALESCE(IndependentCurrency,Currency) currency,
                        CONVERT(varchar(70),SUM(CASE WHEN IndependentId IS NULL THEN Amount ELSE IndependentAmount END)) amount FROM #Rows
                        WHERE Cancelled=0 AND (IndependentId IS NULL OR IndependentCurrency IS NOT NULL) GROUP BY COALESCE(IndependentCurrency,Currency) FOR JSON PATH)) effectiveTotals
                    FOR JSON PATH, WITHOUT_ARRAY_WRAPPER
                ) AS [Value];
            END
            """;

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        if (ActiveProvider == "Microsoft.EntityFrameworkCore.SqlServer")
            migrationBuilder.Sql("DROP PROCEDURE IF EXISTS dbo.usp_HawalaSelectionTotals;");
    }
}
