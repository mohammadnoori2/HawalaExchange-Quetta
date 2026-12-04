using System.Globalization;

namespace HawalaExchange.Application.DTOs;

public static class HawalaSelectionTotals
{
    public static object Calculate(int count, IReadOnlyList<HawalaBrowserAmountRow> values)
    {
        static decimal Read(string value) => decimal.Parse(value, CultureInfo.InvariantCulture);
        static string Write(decimal value) => value.ToString("0.########", CultureInfo.InvariantCulture);
        var rows = values.Select(row => (Row: row, Amount: Read(row.Original),
            Converted: row.Converted is null ? (decimal?)null : Read(row.Converted))).ToArray();
        var active = rows.Where(x => !x.Row.Cancelled).ToArray();
        var agreements = rows.Where(x => !string.IsNullOrEmpty(x.Row.SettlementCurrency))
            .GroupBy(x => new { x.Row.CorrespondentId, x.Row.SettlementCurrency, x.Row.Cancelled })
            .Select(g => new {
                Correspondent = g.First().Row.Correspondent, Currency = g.Key.SettlementCurrency, g.Key.Cancelled,
                Native = g.Sum(x => x.Row.Currency == g.Key.SettlementCurrency ? x.Amount : 0m),
                Converted = g.Sum(x => x.Row.Currency != g.Key.SettlementCurrency ? x.Converted ?? 0m : 0m)
            }).ToArray();
        bool HasIndependentAmount(HawalaBrowserAmountRow row) =>
            row.IndependentConverted is not null && !string.IsNullOrEmpty(row.IndependentCurrency);
        bool HasSettlementAmount(HawalaBrowserAmountRow row) =>
            row.Converted is not null && !string.IsNullOrEmpty(row.SettlementCurrency) && row.Currency != row.SettlementCurrency;
        return new {
            count,
            missing = Math.Max(0, count - rows.Select(x => x.Row.Id).Distinct().Count()),
            originals = rows.GroupBy(x => new { x.Row.Currency, x.Row.Cancelled })
                .Select(g => new { g.Key.Currency, g.Key.Cancelled, Amount = Write(g.Sum(x => x.Amount)) }).ToArray(),
            conversions = rows.Where(x => x.Converted.HasValue && !string.IsNullOrEmpty(x.Row.SettlementCurrency) && x.Row.Currency != x.Row.SettlementCurrency)
                .GroupBy(x => new { From = x.Row.Currency, To = x.Row.SettlementCurrency, x.Row.Cancelled })
                .Select(g => new { g.Key.From, g.Key.To, g.Key.Cancelled, Source = Write(g.Sum(x => x.Amount)), Target = Write(g.Sum(x => x.Converted!.Value)) }).ToArray(),
            independentConversions = rows.Where(x => x.Row.HasIndependentExchange && HasIndependentAmount(x.Row))
                .GroupBy(x => new { From = x.Row.Currency, To = x.Row.IndependentCurrency, x.Row.Cancelled })
                .Select(g => new { g.Key.From, g.Key.To, g.Key.Cancelled, Source = Write(g.Sum(x => x.Amount)), Target = Write(g.Sum(x => Read(x.Row.IndependentConverted!))) }).ToArray(),
            agreements = agreements.Select(x => new { x.Correspondent, x.Currency, x.Cancelled, Native = Write(x.Native), Converted = Write(x.Converted) }).ToArray(),
            grand = agreements.Where(x => !x.Cancelled).GroupBy(x => x.Currency)
                .Select(g => new { Currency = g.Key, Amount = Write(g.Sum(x => x.Native + x.Converted)) }).ToArray(),
            effectiveTotals = active.Where(x => !x.Row.HasIndependentExchange || HasIndependentAmount(x.Row))
                .GroupBy(x => x.Row.HasIndependentExchange ? x.Row.IndependentCurrency : HasSettlementAmount(x.Row) ? x.Row.SettlementCurrency : x.Row.Currency)
                .Select(g => new { Currency = g.Key, Amount = Write(g.Sum(x => x.Row.HasIndependentExchange ? Read(x.Row.IndependentConverted!) : HasSettlementAmount(x.Row) ? x.Converted!.Value : x.Amount)) }).ToArray(),
            unconverted = active.Where(x => !x.Row.HasConversion && !x.Converted.HasValue && x.Row.Currency != x.Row.SettlementCurrency)
                .GroupBy(x => x.Row.Currency).Select(g => new { Currency = g.Key, Amount = Write(g.Sum(x => x.Amount)) }).ToArray(),
            independentIncomplete = active.Count(x => x.Row.HasIndependentExchange && !HasIndependentAmount(x.Row)),
            withoutAgreement = active.Count(x => string.IsNullOrEmpty(x.Row.SettlementCurrency)),
            pending = active.Count(x => IsPending(x.Row, x.Converted) && !x.Row.HasConversion),
            incomplete = active.Count(x => IsPending(x.Row, x.Converted) && x.Row.HasConversion)
        };
    }

    private static bool IsPending(HawalaBrowserAmountRow row, decimal? converted) =>
        !string.IsNullOrEmpty(row.SettlementCurrency) && row.Currency != row.SettlementCurrency && !converted.HasValue;
}
