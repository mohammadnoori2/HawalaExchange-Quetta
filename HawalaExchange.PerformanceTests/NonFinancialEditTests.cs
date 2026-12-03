using System.Text.Json;
using System.Text;
using System.Security.Cryptography;
using AutoMapper;
using HawalaExchange.Application.DTOs;
using HawalaExchange.Application.Interfaces.Services;
using HawalaExchange.Application.Services;
using HawalaExchange.Domain.Entities;
using HawalaExchange.Infrastructure.Data;
using HawalaExchange.Infrastructure.Services;
using HawalaExchange.PerformanceTests.Infrastructure;
using HawalaSystem.Mappings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace HawalaExchange.PerformanceTests;

[Collection(SqlServerPerformanceCollection.Name)]
public sealed class NonFinancialEditTests(SqlServerPerformanceFixture fixture)
{
    private static IMapper Mapper() => new MapperConfiguration(c => c.AddProfile<MappingProfile>(), NullLoggerFactory.Instance).CreateMapper();
    private static T Copy<T>(object source) where T : new()
    {
        var result = new T();
        foreach (var p in typeof(T).GetProperties())
        {
            var from = source.GetType().GetProperty(p.Name);
            if (from is not null && (Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType) ==
                (Nullable.GetUnderlyingType(from.PropertyType) ?? from.PropertyType)) p.SetValue(result, from.GetValue(source));
        }
        return result;
    }
    private static async Task<string> Ledger(ApplicationDbContext db) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(
        await db.LedgerEntries.AsNoTracking().OrderBy(x => x.Id).Select(x => new {
            x.Id, x.HawalaId, x.TransactionId, x.MoneyExchangeOperationId, x.AccountMoneyOperationId,
            x.TransferId, x.CapitalInvestmentId, x.TenantId, x.RowVersion,
            x.ExpenseId, x.AccountId, x.CurrencyId, x.TalabKar, x.BadehKar, x.Description, x.CreatedAt,
            x.SettlementHawalaItemId }).ToListAsync()))));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Hawala_metadata_and_noop_preserve_ledger_and_audit_only_changed_fields(bool change)
    {
        await using var db = fixture.CreateContext(); using var bypass = db.BypassSubscriptionEnforcement();
        var h = await db.Hawalas.FirstOrDefaultAsync(x => !x.IsSystemGenerated && x.Status == "Paid" && !x.IsDeleted);
        if (h is null)
        {
            var sample = await LocationCorrectionScenarios.Seed(db);
            h = await db.Hawalas.SingleAsync(x => x.Id == sample.Root);
        }
        var dto = Copy<UpdateHawalaDto>(h);
        if (change) dto.Notes = "Metadata test " + Guid.NewGuid().ToString("N");
        var before = await Ledger(db);
        var auditId = await db.AuditLogs.MaxAsync(x => x.Id);
        var service = new HawalaService(db, Mapper(), Mock.Of<ILedgerService>(), Mock.Of<IAccountService>(), Mock.Of<IAuditLogService>(), Mock.Of<IFileService>());
        await service.UpdateHawalaAsync(h.Id, dto);
        Assert.Equal(before, await Ledger(db));
        var logs = await db.AuditLogs.AsNoTracking().Where(x => x.Id > auditId).ToListAsync();
        if (!change) Assert.Empty(logs);
        else
        {
            Assert.NotEmpty(logs);
            foreach (var log in logs)
            {
                using var json = JsonDocument.Parse(log.NewValue!);
                Assert.DoesNotContain(json.RootElement.EnumerateObject(), p => p.Name.StartsWith("LedgerEntries\u001f"));
                Assert.DoesNotContain(json.RootElement.EnumerateObject(), p => p.Name.EndsWith("\u001fFromAmount"));
            }
            Assert.Equal(dto.Notes, (await db.Hawalas.AsNoTracking().SingleAsync(x => x.Id == h.Id)).Notes);
        }
    }

    [Theory]
    [InlineData("receipt")]
    [InlineData("expense")]
    [InlineData("exchange")]
    public async Task Description_changes_preserve_ledger_and_repeated_save_is_a_noop(string kind)
    {
        await using var db = fixture.CreateContext(); using var bypass = db.BypassSubscriptionEnforcement();
        var mapper = Mapper(); var costs = new Mock<ICurrencyCostService>(MockBehavior.Strict);
        var settings = await db.CompanySettings.FirstOrDefaultAsync();
        if (settings is null) db.CompanySettings.Add(new() { CompanyName = "Metadata test", DefaultProfitCurrencyId = 1 });
        else settings.DefaultProfitCurrencyId ??= 1;
        await db.SaveChangesAsync();
        Func<Task> save;
        if (kind == "receipt")
        {
            var row = await db.AccountMoneyOperations.FirstOrDefaultAsync(x => !x.IsDeleted);
            if (row is null)
            {
                var cash = await db.Accounts.FirstAsync(x => x.AccountType == "Cash");
                var created = await new AccountMoneyOperationService(db, mapper).CreateAsync(new() {
                    AccountId = fixture.SourceAccount.Id, CashOrBankAccountId = cash.Id, CurrencyId = 1,
                    Amount = 100, OperationType = "Deposit", OperationDate = DateTime.UtcNow });
                row = await db.AccountMoneyOperations.SingleAsync(x => x.Id == created.Id);
            }
            var dto = Copy<UpdateAccountMoneyOperationDto>(row); dto.Description = "Metadata " + Guid.NewGuid();
            save = async () => { await new AccountMoneyOperationService(db, mapper).UpdateAsync(row.Id, dto); };
        }
        else if (kind == "expense")
        {
            var row = await db.Expenses.FirstOrDefaultAsync(x => !x.IsDeleted);
            if (row is null)
            {
                var cash = await db.Accounts.FirstAsync(x => x.AccountType == "Cash");
                var expense = await db.Accounts.FirstAsync(x => x.AccountCode == "4001");
                var created = await new ExpenseService(db, mapper).CreateExpenseAsync(new() {
                    ExpenseAccountId = expense.Id, PaidFromAccountId = cash.Id, CurrencyId = 1,
                    Amount = 10, Title = "Test expense", ExpenseDate = DateTime.UtcNow });
                row = await db.Expenses.SingleAsync(x => x.Id == created.Id);
            }
            var dto = Copy<UpdateExpenseDto>(row); dto.Title = "Metadata " + Guid.NewGuid(); dto.Description = dto.Title;
            save = async () => { await new ExpenseService(db, mapper).UpdateExpenseAsync(row.Id, dto); };
        }
        else
        {
            var row = await db.MoneyExchangeOperations.FirstOrDefaultAsync(x => !x.IsDeleted && x.ProfitCurrencyId != null);
            if (row is null)
            {
                await db.EnsureSystemAccountsAsync(db.CurrentTenantId);
                var cash = await db.Accounts.FirstAsync(x => x.AccountType == "Cash");
                var created = await new MoneyExchangeOperationService(db, mapper, new CurrencyCostService(db)).CreateAsync(new() {
                    FromAccountId = cash.Id, ToAccountId = cash.Id, FromCurrencyId = 1, ToCurrencyId = 2,
                    FromAmount = 6500, ToAmount = 100, ExchangeRate = 65, ProfitCurrencyId = 1,
                    ExchangeDate = DateTime.UtcNow, OperationType = "Treasury" });
                row = await db.MoneyExchangeOperations.SingleAsync(x => x.Id == created.Id);
            }
            var dto = Copy<UpdateMoneyExchangeOperationDto>(row); dto.Description = "Metadata " + Guid.NewGuid();
            dto.ProfitCurrencyId = 0; // This input is ignored for existing documents, including old callers.
            save = async () => { await new MoneyExchangeOperationService(db, mapper, costs.Object).UpdateAsync(row.Id, dto); };
        }
        var before = await Ledger(db); await save(); Assert.Equal(before, await Ledger(db));
        var count = await db.AuditLogs.CountAsync();
        await save(); Assert.Equal(count, await db.AuditLogs.CountAsync()); Assert.Equal(before, await Ledger(db));
        costs.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("transfer")]
    [InlineData("capital")]
    public async Task Other_documents_keep_postings_when_only_text_changes(string kind)
    {
        await using var db = fixture.CreateContext(); using var bypass = db.BypassSubscriptionEnforcement();
        var mapper = Mapper(); var costs = new Mock<ICurrencyCostService>(MockBehavior.Strict);
        var cash = await db.Accounts.FirstAsync(x => x.AccountType == "Cash");
        var other = new Account { AccountCode = "META-" + Guid.NewGuid().ToString("N"), AccountName = "Metadata equity", AccountType = "Equity" };
        db.Accounts.Add(other); await db.SaveChangesAsync();
        var currency = await db.Currencies.Select(x => x.Id).FirstAsync();
        Func<Task> save;
        if (kind == "transfer")
        {
            var row = new Transfer { FromAccountId = cash.Id, ToAccountId = other.Id, CurrencyId = currency,
                Amount = 100, TransferMethod = "Cash", ReferenceNumber = "TEST-METADATA" };
            db.Transfers.Add(row); await db.SaveChangesAsync();
            db.LedgerEntries.Add(new() { TransferId = row.Id, AccountId = cash.Id, CurrencyId = currency, TalabKar = 100 });
            await db.SaveChangesAsync();
            var dto = Copy<UpdateTransferDto>(row); dto.Remarks = "New note";
            save = async () => { await new TransferService(db, Mock.Of<ILedgerService>(), costs.Object, mapper).UpdateTransferAsync(row.Id, dto); };
        }
        else
        {
            var row = new CapitalInvestment { ReceivingAccountId = cash.Id, CapitalAccountId = other.Id,
                CurrencyId = currency, Amount = 100, ProfitCurrencyId = currency, ProfitCurrencyAmount = 100,
                InvestmentDate = DateTime.UtcNow, CreatedBy = fixture.UserId };
            db.CapitalInvestments.Add(row); await db.SaveChangesAsync();
            db.LedgerEntries.Add(new() { CapitalInvestmentId = row.Id, AccountId = cash.Id, CurrencyId = currency, BadehKar = 100 });
            await db.SaveChangesAsync();
            var dto = Copy<UpdateCapitalInvestmentDto>(row); dto.Description = "New note";
            save = () => new CapitalInvestmentService(db, mapper, Mock.Of<IAuditLogService>(), costs.Object).UpdateAsync(row.Id, dto);
        }
        var before = await Ledger(db); await save(); Assert.Equal(before, await Ledger(db));
        var logs = await db.AuditLogs.CountAsync(); await save(); Assert.Equal(logs, await db.AuditLogs.CountAsync());
        costs.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Settled_billed_forwarded_hawala_keeps_financial_history_and_prior_audits()
    {
        await using var db = fixture.CreateContext(); using var bypass = db.BypassSubscriptionEnforcement();
        var s = await LocationCorrectionScenarios.Seed(db);
        await new CorrespondentSettlementService(db).ConvertHawalasAsync(new() { CorrespondentId = s.Source,
            HawalaIds = [s.Root], HawalaRates = [new() { HawalaId = s.Root, SourceCurrencyId = s.Currency, Rate = 70 }] });
        var child = await db.Hawalas.SingleAsync(x => x.Id == s.Child);
        child.ReceiverPhone = "independently entered";
        db.AgentPaymentBills.Add(new() { CorrespondentId = s.OldOwner, CreatedBy = fixture.UserId,
            Items = [new() { HawalaId = s.Child }] });
        var posting = new Transaction { TransactionNo = "METADATA-" + Guid.NewGuid().ToString("N"),
            TransactionType = "PeriodicIncomingCommission", Status = "Paid", CreatedBy = fixture.UserId,
            BranchId = await db.GetDefaultBranchIdAsync() };
        db.Transactions.Add(posting); await db.SaveChangesAsync();
        db.CorrespondentCommissionBatches.Add(new() { CorrespondentId = s.Source, CommissionScope = "Incoming",
            AccountingVersion = 3, Status = "Posted", PeriodFrom = DateTime.Today, PeriodTo = DateTime.Today,
            PostingTransactionId = posting.Id, CreatedBy = fixture.UserId,
            Items = [new() { HawalaId = s.Root, CommissionScope = "Incoming", SourceCurrencyId = s.Currency, SourceAmount = 70000, IsActive = true }] });
        db.CorrespondentAccountPeriods.Add(new() { CorrespondentId = s.Source, PeriodNumber = 1,
            PeriodFrom = DateTime.UtcNow.AddDays(-1), PeriodTo = DateTime.UtcNow, ClosedAt = DateTime.UtcNow, ClosedBy = fixture.UserId });
        await db.SaveChangesAsync();
        var root = await db.Hawalas.SingleAsync(x => x.Id == s.Root);
        var dto = Copy<UpdateHawalaDto>(root); dto.FromAccountId = s.OldAccount; dto.GeneratedSendHawalaNumber = child.Number;
        dto.SenderName = "Corrected sender"; dto.ReceiverName = "Corrected receiver"; dto.Notes = "Corrected note";
        var before = await Ledger(db);
        var conversion = JsonSerializer.Serialize(await db.CorrespondentSettlementConversionHawalaItems.AsNoTracking().Where(x => x.HawalaId == s.Root)
            .Select(x => new { x.Id, x.ConversionId, x.ExchangeRate, x.SourceBadehKar, x.TargetBadehKar, x.TargetTalabKar }).ToListAsync());
        var lastAudit = await db.AuditLogs.MaxAsync(x => x.Id);
        var historyHash = await AuditHash(db, lastAudit);
        await LocationCorrectionScenarios.Service(db).UpdateHawalaAsync(s.Root, dto);
        Assert.Equal(before, await Ledger(db));
        Assert.Equal(historyHash, await AuditHash(db, lastAudit));
        Assert.Equal(conversion, JsonSerializer.Serialize(await db.CorrespondentSettlementConversionHawalaItems.AsNoTracking().Where(x => x.HawalaId == s.Root)
            .Select(x => new { x.Id, x.ConversionId, x.ExchangeRate, x.SourceBadehKar, x.TargetBadehKar, x.TargetTalabKar }).ToListAsync()));
        await db.Entry(child).ReloadAsync(); Assert.Equal(dto.SenderName, child.SenderName);
        Assert.Equal(dto.ReceiverName, child.ReceiverName); Assert.Equal("independently entered", child.ReceiverPhone);
        var log = Assert.Single(await db.AuditLogs.AsNoTracking().Where(x => x.Id > lastAudit).ToListAsync());
        using var changes = JsonDocument.Parse(log.NewValue!);
        Assert.All(changes.RootElement.EnumerateObject(), p => Assert.True(
            p.Name.Contains("\u001f__") || p.Name.EndsWith("\u001fSenderName") ||
            p.Name.EndsWith("\u001fReceiverName") || p.Name.EndsWith("\u001fNotes"), p.Name));
        // A genuine financial change must still hit the bill protection, not this fast path.
        dto.FromAmount += 1;
        await Assert.ThrowsAsync<InvalidOperationException>(() => LocationCorrectionScenarios.Service(db).UpdateHawalaAsync(s.Root, dto));
        Assert.Equal(before, await Ledger(db));
    }

    private static async Task<string> AuditHash(ApplicationDbContext db, long maximum)
    {
        await db.Database.OpenConnectionAsync();
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandTimeout = 180;
        command.CommandText = """
            SELECT CONVERT(varchar(64),HASHBYTES('SHA2_256',(
                SELECT Id,TenantId,UserId,ProcessId,Action,TableName,RecordId,CreatedAt,
                    HASHBYTES('SHA2_256',OldValueRead) OldHash,HASHBYTES('SHA2_256',NewValueRead) NewHash
                FROM dbo.AuditLogs WHERE Id<=@id ORDER BY Id FOR JSON PATH,INCLUDE_NULL_VALUES)),2)
            """;
        command.Parameters.Add(new SqlParameter("@id", maximum));
        return (string)(await command.ExecuteScalarAsync())!;
    }

    [Fact]
    public async Task Real_amount_change_still_updates_postings_and_cancelled_or_other_tenant_edits_are_rejected()
    {
        await using var db = fixture.CreateContext(); using var bypass = db.BypassSubscriptionEnforcement();
        var s = await LocationCorrectionScenarios.Seed(db);
        var service = LocationCorrectionScenarios.Service(db);
        var root = await db.Hawalas.SingleAsync(x => x.Id == s.Root);
        var dto = Copy<UpdateHawalaDto>(root); dto.Status = "Pending"; dto.FromAmount = 80000; dto.ToAmount = 80000;
        await service.UpdateHawalaAsync(root.Id, dto);
        Assert.Contains(await db.LedgerEntries.Where(x => x.HawalaId == root.Id).ToListAsync(), x => x.BadehKar == 80000);
        var before = await Ledger(db);
        using (db.UseTenantScope(999999))
            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.UpdateHawalaAsync(root.Id, dto));
        root.Status = "Cancel"; await db.SaveChangesAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateHawalaAsync(root.Id, dto));
        Assert.Equal(before, await Ledger(db));
    }

    [Fact]
    public async Task Every_financial_input_still_uses_bill_protection()
    {
        await using var db = fixture.CreateContext(); using var bypass = db.BypassSubscriptionEnforcement();
        var s = await LocationCorrectionScenarios.Seed(db);
        db.AgentPaymentBills.Add(new() { CorrespondentId = s.OldOwner, CreatedBy = fixture.UserId,
            Items = [new() { HawalaId = s.Child }] });
        await db.SaveChangesAsync();
        var root = await db.Hawalas.SingleAsync(x => x.Id == s.Root);
        Action<UpdateHawalaDto>[] changes = [
            d => d.CorrespondentId = s.NewOwner, d => d.FromCurrencyId = s.Usd,
            d => d.FromAmount += 1, d => d.ToCurrencyId = s.Usd, d => d.ToAmount += 1,
            d => d.ExchangeRate = 71, d => { d.CommissionAmount = 1; d.CommissionCurrencyId = s.Usd; },
            d => { d.AgentCommissionAmount = 1; d.AgentCommissionCurrencyId = s.Usd; },
            d => d.PaymentLocationId = s.NewLocation, d => d.FromAccountId = s.NewAccount,
            d => d.GeneratedSendHawalaNumber = -1, d => d.Status = "Pending" ];
        var before = await Ledger(db);
        foreach (var change in changes)
        {
            var dto = Copy<UpdateHawalaDto>(root); change(dto);
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => LocationCorrectionScenarios.Service(db).UpdateHawalaAsync(root.Id, dto));
            Assert.Contains("بیل", error.Message);
        }
        Assert.Equal(before, await Ledger(db));
    }

    [Fact]
    public async Task Nonfinancial_edit_cannot_attach_another_tenants_upload()
    {
        await using var db = fixture.CreateContext(); using var bypass = db.BypassSubscriptionEnforcement();
        var s = await LocationCorrectionScenarios.Seed(db);
        var root = await db.Hawalas.SingleAsync(x => x.Id == s.Root);
        var dto = Copy<UpdateHawalaDto>(root); dto.SenderTazkiraImagePath = "/uploads/tazkira/tenant_999999/foreign.png";
        var before = await Ledger(db);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => LocationCorrectionScenarios.Service(db).UpdateHawalaAsync(root.Id, dto));
        Assert.Equal(before, await Ledger(db));
        Assert.Null((await db.Hawalas.AsNoTracking().SingleAsync(x => x.Id == s.Root)).SenderTazkiraImagePath);
    }

    [Fact]
    public async Task Replaced_identity_image_is_not_deleted_if_still_used_by_a_dependent_hawala()
    {
        await using var db = fixture.CreateContext(); using var bypass = db.BypassSubscriptionEnforcement();
        var s = await LocationCorrectionScenarios.Seed(db);
        var root = await db.Hawalas.SingleAsync(x => x.Id == s.Root);
        var child = await db.Hawalas.SingleAsync(x => x.Id == s.Child);
        var oldPath = $"uploads/tazkira/tenant_{db.CurrentTenantId}/shared-test.png";
        root.SenderTazkiraImagePath = oldPath; child.ReceiverTazkiraImagePath = oldPath;
        await db.SaveChangesAsync();
        var dto = Copy<UpdateHawalaDto>(root); dto.SenderTazkiraImagePath = $"uploads/tazkira/tenant_{db.CurrentTenantId}/new-test.png";
        var files = new Mock<IFileService>(MockBehavior.Strict);
        var service = new HawalaService(db, Mapper(), Mock.Of<ILedgerService>(), Mock.Of<IAccountService>(), Mock.Of<IAuditLogService>(), files.Object);
        await service.UpdateHawalaAsync(root.Id, dto);
        files.VerifyNoOtherCalls();
        Assert.Equal(oldPath, (await db.Hawalas.AsNoTracking().SingleAsync(x => x.Id == s.Child)).ReceiverTazkiraImagePath);
    }

    [Fact]
    public async Task Form_defaults_for_zero_fees_and_same_currency_do_not_trigger_reposting()
    {
        await using var db = fixture.CreateContext(); using var bypass = db.BypassSubscriptionEnforcement();
        var s = await LocationCorrectionScenarios.Seed(db);
        var root = await db.Hawalas.SingleAsync(x => x.Id == s.Root);
        root.ToAmount = null; root.ExchangeRate = null; await db.SaveChangesAsync();
        var dto = Copy<UpdateHawalaDto>(root);
        dto.ToAmount = root.FromAmount; dto.ExchangeRate = 1;
        dto.CommissionAmount = 0; dto.AgentCommissionAmount = 0; dto.AgentCommissionCurrencyId = s.Currency;
        dto.Notes = "Text edit with normal form defaults";
        var before = await Ledger(db);
        await LocationCorrectionScenarios.Service(db).UpdateHawalaAsync(root.Id, dto);
        Assert.Equal(before, await Ledger(db));
        await db.Entry(root).ReloadAsync(); Assert.Null(root.ExchangeRate); Assert.Null(root.ToAmount);
        Assert.Equal(dto.Notes, root.Notes);
    }
}
