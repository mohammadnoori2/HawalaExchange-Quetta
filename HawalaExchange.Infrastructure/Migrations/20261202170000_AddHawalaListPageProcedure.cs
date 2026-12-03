using HawalaExchange.Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace HawalaExchange.Infrastructure.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261202170000_AddHawalaListPageProcedure")]
public sealed class AddHawalaListPageProcedure : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        if (ActiveProvider != "Microsoft.EntityFrameworkCore.SqlServer") return;
        const string procedure = """
            CREATE OR ALTER PROCEDURE dbo.usp_HawalaListPage @TenantId bigint, @Filter nvarchar(max)
            AS
            BEGIN
                SET NOCOUNT ON;
                DECLARE @SearchNumber bigint, @Number bigint, @Serial bigint, @CorrespondentId bigint, @PaymentLocationId bigint, @CurrencyId bigint, @PeriodId bigint, @ExtraCorrespondentId bigint, @ExtraPaymentLocationId bigint, @ExtraCurrencyId bigint, @MinNumber bigint, @MaxNumber bigint, @Offset bigint, @PageSize bigint, @SearchAmount decimal(28,8), @MinAmount decimal(28,8), @MaxAmount decimal(28,8), @ExtraMinAmount decimal(28,8), @ExtraMaxAmount decimal(28,8), @FromDate datetime2, @ToDate datetime2, @ExtraFrom datetime2, @ExtraTo datetime2, @Term nvarchar(max), @ExactReference nvarchar(max), @Sender nvarchar(max), @Receiver nvarchar(max), @Reference nvarchar(max), @HawalaType nvarchar(max), @Status nvarchar(max), @SortColumn nvarchar(max), @PreferExact bit, @Ascending bit, @IncludeTotalAmount bit, @Bulk bit, @WithCommission bit, @Converted bit;
                SELECT @SearchNumber=SearchNumber, @Number=Number, @Serial=Serial, @CorrespondentId=CorrespondentId, @PaymentLocationId=PaymentLocationId, @CurrencyId=CurrencyId, @PeriodId=PeriodId, @ExtraCorrespondentId=ExtraCorrespondentId, @ExtraPaymentLocationId=ExtraPaymentLocationId, @ExtraCurrencyId=ExtraCurrencyId, @MinNumber=MinNumber, @MaxNumber=MaxNumber, @Offset=[Offset], @PageSize=PageSize, @SearchAmount=SearchAmount, @MinAmount=MinAmount, @MaxAmount=MaxAmount, @ExtraMinAmount=ExtraMinAmount, @ExtraMaxAmount=ExtraMaxAmount, @FromDate=FromDate, @ToDate=ToDate, @ExtraFrom=ExtraFrom, @ExtraTo=ExtraTo, @Term=Term, @ExactReference=ExactReference, @Sender=Sender, @Receiver=Receiver, @Reference=Reference, @HawalaType=HawalaType, @Status=Status, @SortColumn=SortColumn, @PreferExact=PreferExact, @Ascending=Ascending, @IncludeTotalAmount=IncludeTotalAmount, @Bulk=[Bulk], @WithCommission=WithCommission, @Converted=Converted
                FROM OPENJSON(@Filter) WITH (SearchNumber bigint, Number bigint, Serial bigint, CorrespondentId bigint, PaymentLocationId bigint, CurrencyId bigint, PeriodId bigint, ExtraCorrespondentId bigint, ExtraPaymentLocationId bigint, ExtraCurrencyId bigint, MinNumber bigint, MaxNumber bigint, [Offset] bigint, PageSize bigint, SearchAmount decimal(28,8), MinAmount decimal(28,8), MaxAmount decimal(28,8), ExtraMinAmount decimal(28,8), ExtraMaxAmount decimal(28,8), FromDate datetime2, ToDate datetime2, ExtraFrom datetime2, ExtraTo datetime2, Term nvarchar(max), ExactReference nvarchar(max), Sender nvarchar(max), Receiver nvarchar(max), Reference nvarchar(max), HawalaType nvarchar(max), Status nvarchar(max), SortColumn nvarchar(max), PreferExact bit, Ascending bit, IncludeTotalAmount bit, [Bulk] bit, WithCommission bit, Converted bit);

                SELECT h.Id,h.Number,h.HawalaType,COALESCE(h.SenderName,N'') SenderName,
                    COALESCE(h.ReceiverName,N'') ReceiverName,h.FromAmount,h.Status,h.CreatedAt,
                    CASE WHEN @PreferExact=1 AND (h.Number=@Serial OR h.ReferenceNumber=@Term) THEN 1 ELSE 0 END ExactMatch
                INTO #Matches
                FROM dbo.Hawalas h
                LEFT JOIN dbo.Correspondents c ON c.Id=h.CorrespondentId AND c.TenantId=@TenantId
                WHERE h.TenantId=@TenantId AND h.IsDeleted=0
                  AND (@HawalaType IS NULL OR h.HawalaType=@HawalaType)
                  AND (@Status IS NULL OR h.Status=@Status)
                  AND (@CorrespondentId IS NULL OR h.CorrespondentId=@CorrespondentId)
                  AND (@PaymentLocationId IS NULL OR h.PaymentLocationId=@PaymentLocationId)
                  AND (@CurrencyId IS NULL OR h.FromCurrencyId=@CurrencyId)
                  AND (@MinAmount IS NULL OR h.FromAmount>=@MinAmount)
                  AND (@MaxAmount IS NULL OR h.FromAmount<=@MaxAmount)
                  AND (@FromDate IS NULL OR h.CreatedAt>=@FromDate)
                  AND (@ToDate IS NULL OR h.CreatedAt<@ToDate)
                  AND (@ExtraFrom IS NULL OR h.CreatedAt>=@ExtraFrom)
                  AND (@ExtraTo IS NULL OR h.CreatedAt<@ExtraTo)
                  AND (@ExtraCorrespondentId IS NULL OR h.CorrespondentId=@ExtraCorrespondentId)
                  AND (@ExtraPaymentLocationId IS NULL OR h.PaymentLocationId=@ExtraPaymentLocationId)
                  AND (@ExtraCurrencyId IS NULL OR CASE WHEN h.HawalaType='HawalaSend' THEN h.ToCurrencyId ELSE h.FromCurrencyId END=@ExtraCurrencyId)
                  AND (@ExtraMinAmount IS NULL OR CASE WHEN h.HawalaType='HawalaSend' THEN COALESCE(h.ToAmount,h.FromAmount) ELSE h.FromAmount END>=@ExtraMinAmount)
                  AND (@ExtraMaxAmount IS NULL OR CASE WHEN h.HawalaType='HawalaSend' THEN COALESCE(h.ToAmount,h.FromAmount) ELSE h.FromAmount END<=@ExtraMaxAmount)
                  AND (@MinNumber IS NULL OR h.Number>=@MinNumber)
                  AND (@MaxNumber IS NULL OR h.Number<=@MaxNumber)
                  AND (@Sender IS NULL OR CHARINDEX(@Sender,h.SenderName)>0)
                  AND (@Receiver IS NULL OR CHARINDEX(@Receiver,h.ReceiverName)>0)
                  AND (@Reference IS NULL OR CHARINDEX(@Reference,h.ReferenceNumber)>0)
                  AND (@ExactReference IS NULL OR h.ReferenceNumber=@ExactReference)
                  AND (@Number IS NULL OR h.Number=@Number)
                  AND (@Term IS NULL OR CHARINDEX(@Term,h.SenderName)>0 OR CHARINDEX(@Term,h.ReceiverName)>0
                    OR CHARINDEX(@Term,h.ReferenceNumber)>0 OR CHARINDEX(@Term,c.Name)>0
                    OR h.Number=@SearchNumber OR h.FromAmount=@SearchAmount
                    OR (@PreferExact=1 AND (h.Number=@Serial OR h.ReferenceNumber=@Term)))
                  AND (@PeriodId IS NULL OR (@PeriodId=0 AND NOT EXISTS (
                    SELECT 1 FROM dbo.CorrespondentAccountPeriodHawalas p WHERE p.TenantId=@TenantId AND p.HawalaId=h.Id))
                    OR (@PeriodId>0 AND EXISTS (SELECT 1 FROM dbo.CorrespondentAccountPeriodHawalas p
                      JOIN dbo.CorrespondentAccountPeriods cp ON cp.Id=p.PeriodId AND cp.TenantId=@TenantId
                      WHERE p.TenantId=@TenantId AND p.HawalaId=h.Id AND p.PeriodId=@PeriodId AND cp.CorrespondentId=h.CorrespondentId)))
                  AND (@Converted IS NULL OR @Converted=CASE WHEN EXISTS (
                    SELECT 1 FROM dbo.MoneyExchangeOperations m WHERE m.TenantId=@TenantId AND m.IsDeleted=0 AND m.LinkedHawalaId=h.Id) THEN 1 ELSE 0 END)
                  AND (@Bulk IS NULL OR @Bulk=CASE WHEN EXISTS (
                    SELECT 1 FROM dbo.HawalaImportRows r WHERE r.TenantId=@TenantId AND
                      (r.HawalaId=h.Id OR r.GeneratedSendHawalaId=h.Id OR r.HawalaId=h.SourceHawalaId)) THEN 1 ELSE 0 END)
                  AND (@WithCommission IS NULL OR @WithCommission=CASE WHEN h.CommissionAmount>0 OR h.AgentCommissionAmount>0 OR EXISTS (
                    SELECT 1 FROM dbo.CorrespondentCommissionBatchItems i
                    JOIN dbo.CorrespondentCommissionBatches b ON b.Id=i.BatchId AND b.TenantId=@TenantId
                    WHERE i.TenantId=@TenantId AND i.HawalaId=h.Id AND i.IsActive=1 AND b.Status='Posted') THEN 1 ELSE 0 END)
                OPTION (RECOMPILE);

                IF @PreferExact=1 AND EXISTS (SELECT 1 FROM #Matches WHERE ExactMatch=1)
                    DELETE FROM #Matches WHERE ExactMatch=0;

                SELECT (SELECT (SELECT COUNT(*) FROM #Matches) TotalCount,
                    CASE WHEN @IncludeTotalAmount=1 THEN (SELECT COALESCE(SUM(FromAmount),0) FROM #Matches) ELSE 0 END TotalFromAmount,
                    JSON_QUERY((SELECT Id FROM #Matches
                        ORDER BY CASE WHEN @SortColumn='Number' AND @Ascending=1 THEN Number END ASC,
                            CASE WHEN @SortColumn='Number' AND @Ascending=0 THEN Number END DESC,
                            CASE WHEN @SortColumn='HawalaType' AND @Ascending=1 THEN HawalaType END ASC,
                            CASE WHEN @SortColumn='HawalaType' AND @Ascending=0 THEN HawalaType END DESC,
                            CASE WHEN @SortColumn='SenderName' AND @Ascending=1 THEN SenderName END ASC,
                            CASE WHEN @SortColumn='SenderName' AND @Ascending=0 THEN SenderName END DESC,
                            CASE WHEN @SortColumn='ReceiverName' AND @Ascending=1 THEN ReceiverName END ASC,
                            CASE WHEN @SortColumn='ReceiverName' AND @Ascending=0 THEN ReceiverName END DESC,
                            CASE WHEN @SortColumn='FromAmount' AND @Ascending=1 THEN FromAmount END ASC,
                            CASE WHEN @SortColumn='FromAmount' AND @Ascending=0 THEN FromAmount END DESC,
                            CASE WHEN @SortColumn='Status' AND @Ascending=1 THEN Status END ASC,
                            CASE WHEN @SortColumn='Status' AND @Ascending=0 THEN Status END DESC,
                            CASE WHEN @SortColumn='CreatedAt' AND @Ascending=1 THEN CreatedAt END ASC,
                            CASE WHEN @SortColumn='CreatedAt' AND @Ascending=0 THEN CreatedAt END DESC,
                            CASE WHEN @Ascending=1 THEN Id END ASC,
                            Id DESC
                        OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY FOR JSON PATH)) PageRows
                    FOR JSON PATH, WITHOUT_ARRAY_WRAPPER) [Value];
            END
            """;
        migrationBuilder.Sql("EXEC(N'" + procedure.Replace("'", "''") + "');");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        if (ActiveProvider == "Microsoft.EntityFrameworkCore.SqlServer")
            migrationBuilder.Sql("DROP PROCEDURE IF EXISTS dbo.usp_HawalaListPage;");
    }
}
