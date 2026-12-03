using System.Globalization;
using System.Text.Json;
using HawalaExchange.Application.DTOs;
using Microsoft.EntityFrameworkCore;

namespace HawalaExchange.Application.Services;

public partial class HawalaService
{
    private sealed record HawalaPageRow(long Id);
    private sealed record HawalaPageResult(int TotalCount, decimal TotalFromAmount, List<HawalaPageRow>? PageRows);

    private async Task<HawalaPageResult> ReadHawalaListPageAsync(HawalaFilterDto filter, CancellationToken cancellationToken)
    {
        var extra = filter.Extra;
        // Keep period and range validation identical to the LINQ path.
        _ = BuildHawalaListQuery(filter);
        var identifier = filter.Identifier?.IsActive == true
            ? HawalaIdentifierSearch.Create(filter.Identifier.Kind, filter.Identifier.Value) : null;
        var term = identifier is null ? Trimmed(filter.SearchTerm) : null;
        var preferExact = term is not null && filter.PreferExactIdentifiers;
        var serial = filter.Number;
        if (preferExact && serial <= 0)
        {
            var digits = string.Concat(term!.Select(c => char.IsDigit(c)
                ? ((int)char.GetNumericValue(c)).ToString(CultureInfo.InvariantCulture) : c.ToString()));
            long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out serial);
        }

        var request = JsonSerializer.Serialize(new
        {
            Term = term,
            ExactReference = identifier?.Kind == "Reference" ? identifier.Value : null,
            Number = identifier?.Serial ?? (identifier is null && term is null && filter.Number > 0 ? filter.Number : (long?)null),
            Serial = serial > 0 ? serial : (long?)null,
            SearchNumber = filter.Number > 0 ? filter.Number : (long?)null,
            PreferExact = preferExact,
            HawalaType = string.IsNullOrEmpty(filter.HawalaType) ? null : filter.HawalaType,
            Status = string.IsNullOrEmpty(filter.Status) ? null : filter.Status,
            filter.CorrespondentId, filter.PaymentLocationId, filter.CurrencyId,
            filter.SearchAmount, filter.MinAmount, filter.MaxAmount,
            FromDate = filter.FromDate?.Date,
            ToDate = filter.ToDate?.Date.AddDays(1),
            ExtraFrom = extra.From == DateTime.MinValue ? (DateTime?)null : extra.From.Date.ToUniversalTime(),
            ExtraTo = extra.To == DateTime.MinValue ? (DateTime?)null : extra.To.Date.AddDays(1).ToUniversalTime(),
            extra.PeriodId, extra.MinNumber, extra.MaxNumber,
            ExtraCorrespondentId = extra.CorrespondentId, ExtraPaymentLocationId = extra.PaymentLocationId,
            ExtraCurrencyId = extra.CurrencyId, ExtraMinAmount = extra.MinAmount, ExtraMaxAmount = extra.MaxAmount,
            Sender = Trimmed(extra.Sender), Receiver = Trimmed(extra.Receiver), Reference = Trimmed(extra.Reference),
            Bulk = extra.Registration == "" ? (bool?)null : extra.Registration == "Bulk",
            WithCommission = extra.Commission == "" ? (bool?)null : extra.Commission == "With",
            Converted = string.IsNullOrEmpty(extra.IndependentExchange) ? (bool?)null : extra.IndependentExchange == "Converted",
            filter.SortColumn, Ascending = filter.SortDirection == "asc", filter.IncludeTotalAmount,
            Offset = filter.PageSize > 0 ? (long)(Math.Max(1, filter.PageNumber) - 1) * filter.PageSize : 0,
            PageSize = filter.PageSize > 0 ? filter.PageSize : int.MaxValue
        });

        var tenantId = _context.CurrentTenantId;
        var result = await _context.Database.SqlQuery<string>(
            $"EXEC dbo.usp_HawalaListPage @TenantId={tenantId}, @Filter={request}").ToListAsync(cancellationToken);
        return JsonSerializer.Deserialize<HawalaPageResult>(result.Single())
            ?? throw new InvalidOperationException("نتیجهٔ فهرست حواله‌ها معتبر نیست.");
    }

    private static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
