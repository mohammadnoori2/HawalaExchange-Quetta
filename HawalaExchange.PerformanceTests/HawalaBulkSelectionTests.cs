using HawalaExchange.Application.DTOs;
using HawalaExchange.Domain.Entities;
using HawalaExchange.Infrastructure.Services;
using HawalaExchange.PerformanceTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using System.Diagnostics;
using Xunit.Abstractions;

namespace HawalaExchange.PerformanceTests;

[Collection(SqlServerPerformanceCollection.Name)]
public class HawalaBulkSelectionTests(SqlServerPerformanceFixture fixture, ITestOutputHelper output)
{
    [Fact]
    public async Task Bulk_selection_filters_in_SQL_and_revalidation_reads_only_selected_ids()
    {
        await using var db = fixture.CreateContext(); using var bypass = db.BypassSubscriptionEnforcement();
        await using var tx = await db.Database.BeginTransactionAsync();
        var key = "BulkSelection-" + Guid.NewGuid().ToString("N");
        Hawala Row(int number, string status = "Paid", long currency = 1) => new() {
            Number = number, HawalaType = "HawalaReceive", CorrespondentId = fixture.SourceCorrespondent.Id,
            FromCurrencyId = currency, ToCurrencyId = currency, FromAmount = 100, ToAmount = 100,
            Status = status, ReferenceNumber = key, SenderName = "not needed for selection", CreatedBy = fixture.UserId };
        var rows = Enumerable.Range(1, 1200).Select(x => Row(x)).ToList();
        var cancelled = Row(1201, "Cancel"); var native = Row(1202, "Pending", currency: 2);
        var wrongOwner = Row(1203); wrongOwner.CorrespondentId = fixture.DestinationCorrespondent.Id;
        var wrongType = Row(1204); wrongType.HawalaType = "HawalaSend";
        db.AddRange(rows); db.AddRange(cancelled, native, wrongOwner, wrongType); await db.SaveChangesAsync();
        var document = new Transaction { TransactionNo = key, TransactionType = "CorrespondentSettlement", Status = "Paid",
            CreatedBy = fixture.UserId, BranchId = await db.GetDefaultBranchIdAsync() };
        db.Transactions.Add(document); await db.SaveChangesAsync();
        var conversion = new CorrespondentSettlementConversion { CorrespondentId = fixture.SourceCorrespondent.Id,
            TargetCurrencyId = 2, TransactionId = document.Id, CreatedBy = fixture.UserId };
        db.Add(conversion); await db.SaveChangesAsync();
        db.CorrespondentSettlementConversionHawalas.Add(new() { ConversionId = conversion.Id, HawalaId = rows[^1].Id });
        await db.SaveChangesAsync();
        var service = fixture.CreateService(db);
        var filter = new HawalaFilterDto { CorrespondentId = fixture.SourceCorrespondent.Id, HawalaType = "HawalaReceive",
            Identifier = HawalaIdentifierSearch.Create("Reference", key), PageSize = 1 };
        fixture.Commands.Reset();
        var selected = await service.GetPendingSettlementSelectionAsync(filter);
        var allIds = await service.GetFilteredHawalaSelectionIdsAsync(filter);
        Assert.Equal(1202, allIds.Length);
        Assert.Contains(cancelled.Id, allIds);
        Assert.Contains(native.Id, allIds);
        Assert.DoesNotContain(wrongOwner.Id, allIds);
        Assert.DoesNotContain(wrongType.Id, allIds);
        var allPendingIds = await service.GetFilteredHawalaSelectionIdsAsync(new()
        {
            Identifier = filter.Identifier, HawalaType = "HawalaReceive", Status = "Pending", PageSize = 1
        });
        Assert.Equal(native.Id, Assert.Single(allPendingIds));
        Assert.Equal(1199, selected.Count);
        Assert.InRange(fixture.Commands.Count, 1, 4);
        Assert.All(selected, x => { Assert.Equal("Pending", x.SettlementState); Assert.Null(x.SenderName); Assert.Empty(x.SettlementRates); });
        rows[0].Status = "Cancel"; await db.SaveChangesAsync();
        var refreshed = await service.GetPendingSettlementSelectionAsync(filter, [rows[0].Id, rows[1].Id, wrongOwner.Id, wrongType.Id]);
        Assert.Equal(rows[1].Id, Assert.Single(refreshed).Id);
        using (db.UseTenantScope(999999)) Assert.Empty(await service.GetPendingSettlementSelectionAsync(filter));
        Assert.Equal("Hawalas.View", PermissionOperationMap.Resolve("IHawalaService", "GetPendingSettlementSelectionAsync"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.GetPendingSettlementSelectionAsync(new()));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.GetPendingSettlementSelectionAsync(filter, Enumerable.Range(1, 10001).Select(x => (long)x).ToArray()));
        using var cancelledRead = new CancellationTokenSource(); cancelledRead.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.GetPendingSettlementSelectionAsync(filter, cancellationToken: cancelledRead.Token));
    }

    [Fact]
    public async Task Quetta_selection_on_copied_data_uses_a_bounded_read_without_accounting_writes()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HAWALA_TEST_TEMPLATE_BACKUP"))) return;
        await using var db = fixture.CreateContext();
        var owner = await db.Correspondents.FirstAsync(x => x.Name.Contains("کویته"));
        var ledger = await db.LedgerEntries.CountAsync(); var audits = await db.AuditLogs.CountAsync();
        var service = fixture.CreateService(db);
        var filter = new HawalaFilterDto { CorrespondentId = owner.Id, HawalaType = "HawalaReceive",
            PageSize = 10, IncludeBrowserAmounts = true };
        var page = await service.GetHawalasAsync(filter);
        Assert.Equal(page.Items.Select(x => x.Id).Order(), page.AmountRows.Select(x => x.Id).Order());
        var totals = await service.GetDirectCommissionTotalsAsync(filter);
        filter.IncludeDirectCommissionTotals = true;
        var combined = await service.GetHawalasAsync(filter);
        Assert.Equal(combined.DirectCommissionTotals.Select(x => (x.CurrencyId, x.Received, x.Paid)).Order(),
            totals.Select(x => (x.CurrencyId, x.Received, x.Paid)).Order());
        fixture.Commands.Reset(); var watch = Stopwatch.StartNew();
        var selected = await fixture.CreateService(db).GetPendingSettlementSelectionAsync(new() { CorrespondentId = owner.Id, HawalaType = "HawalaReceive" });
        watch.Stop(); var commands = fixture.Commands.Count;
        output.WriteLine($"Quetta: {selected.Count} eligible rows; {commands} SQL reads; {watch.ElapsedMilliseconds} ms");
        Assert.InRange(commands, 1, 2);
        watch.Restart();
        var amounts = await fixture.CreateService(db).GetSelectionAmountsAsync(selected.Select(x => x.Id).ToArray());
        var summary = System.Text.Json.JsonSerializer.SerializeToElement(
            HawalaSelectionTotals.Calculate(selected.Count, amounts));
        Assert.Equal(selected.Count, summary.GetProperty("count").GetInt32());
        Assert.Equal(0, summary.GetProperty("missing").GetInt32());
        fixture.Commands.Reset();
        var stored = await service.GetSelectionTotalsAsync(selected.Select(x => x.Id).ToArray());
        Assert.Equal(1, fixture.Commands.Count);
        Assert.Equal(selected.Count, stored.GetProperty("count").GetInt32());
        Assert.Equal(0, stored.GetProperty("missing").GetInt32());
        foreach (var section in new[] { "originals", "grand", "unconverted", "effectiveTotals" })
        {
            static string Normalize(System.Text.Json.JsonElement row, string currency, string amount) =>
                row.GetProperty(currency).GetString() + ":" +
                decimal.Parse(row.GetProperty(amount).GetString()!, System.Globalization.CultureInfo.InvariantCulture)
                    .ToString("G29", System.Globalization.CultureInfo.InvariantCulture);
            Assert.Equal(summary.GetProperty(section).EnumerateArray().Select(x => Normalize(x,"Currency","Amount")).Order(),
                stored.GetProperty(section).EnumerateArray().Select(x => Normalize(x,"currency","amount")).Order());
        }
        var expected = amounts.Where(x => !x.Cancelled && !x.HasIndependentExchange)
            .GroupBy(x => x.Currency).ToDictionary(g => g.Key,
                g => g.Sum(x => decimal.Parse(x.Original, System.Globalization.CultureInfo.InvariantCulture)));
        if (amounts.All(x => !x.HasIndependentExchange))
            Assert.All(summary.GetProperty("effectiveTotals").EnumerateArray(), row =>
                Assert.Equal(expected[row.GetProperty("Currency").GetString()!],
                    decimal.Parse(row.GetProperty("Amount").GetString()!, System.Globalization.CultureInfo.InvariantCulture)));
        output.WriteLine($"Quetta amounts: {amounts.Count} rows; {watch.ElapsedMilliseconds} ms");
        watch.Restart();
        var settlement = new CorrespondentSettlementService(db);
        await settlement.GetPreviewAsync(owner.Id);
        output.WriteLine($"Quetta balance preview: {watch.ElapsedMilliseconds} ms");
        watch.Restart();
        await settlement.GetHawalaPreviewAsync(owner.Id, selected.Select(x => x.Id).ToArray());
        output.WriteLine($"Quetta selected payment preview: {watch.ElapsedMilliseconds} ms");
        Assert.Equal(ledger, await db.LedgerEntries.CountAsync()); Assert.Equal(audits, await db.AuditLogs.CountAsync());
    }
}
