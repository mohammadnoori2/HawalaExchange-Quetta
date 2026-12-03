using HawalaExchange.Application.DTOs;
using Microsoft.EntityFrameworkCore;

namespace HawalaExchange.Application.Services;

public partial class HawalaService
{
    public async Task<long[]> GetFilteredHawalaSelectionIdsAsync(HawalaFilterDto filter, CancellationToken cancellationToken = default)
    {
        var (query, _) = await ResolveHawalaSearchAsync(filter, cancellationToken);
        var ids = await query.OrderBy(h => h.Id).Select(h => h.Id).Take(10001).ToArrayAsync(cancellationToken);
        if (ids.Length > 10000)
            throw new InvalidOperationException("حداکثر 10000 حواله قابل انتخاب است؛ محدوده فیلتر را کوچک‌تر کنید.");
        return ids;
    }

    public async Task<List<HawalaDto>> GetPendingSettlementSelectionAsync(HawalaFilterDto filter,
        long[]? selectedIds = null, CancellationToken cancellationToken = default)
    {
        if (filter.CorrespondentId is not > 0 || filter.HawalaType is not ("HawalaReceive" or "HawalaSend"))
            throw new InvalidOperationException("نمایندگی و نوع حواله برای انتخاب گروهی الزامی است.");
        var ids = selectedIds?.Distinct().ToArray();
        if (ids is not null && (ids.Length > 10000 || ids.Any(x => x <= 0)))
            throw new InvalidOperationException("حداکثر 10000 حواله قابل انتخاب است.");
        if (ids is { Length: 0 }) return [];
        var search = await ResolveHawalaSearchAsync(filter, cancellationToken);
        var query = search.Query.Where(h => h.CorrespondentId == filter.CorrespondentId && h.HawalaType == filter.HawalaType &&
            h.Status != "Cancel" && h.Correspondent != null &&
            h.Correspondent.SettlementCurrencyId.HasValue &&
            (h.HawalaType == "HawalaSend" ? h.ToCurrencyId : h.FromCurrencyId) != h.Correspondent.SettlementCurrencyId &&
            !h.SettlementConversionLinks.Any());
        if (ids is not null) query = query.Where(h => ids.Contains(h.Id));
        // Selection needs identity and eligibility only. Never load party documents,
        // commission subqueries or conversion histories for thousands of records.
        var result = await query.OrderBy(h => h.Id).Take(10001).Select(h => new HawalaDto {
            Id = h.Id, Number = h.Number, HawalaType = h.HawalaType, Status = h.Status,
            CorrespondentId = h.CorrespondentId, FromCurrencyId = h.FromCurrencyId, ToCurrencyId = h.ToCurrencyId,
            SettlementCurrencyId = h.Correspondent!.SettlementCurrencyId
        }).ToListAsync(cancellationToken);
        if (result.Count > 10000) throw new InvalidOperationException("حداکثر 10000 حواله قابل انتخاب است؛ محدوده فیلتر را کوچک‌تر کنید.");
        return result;
    }
}
