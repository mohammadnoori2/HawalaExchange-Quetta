using HawalaExchange.Application.DTOs;
using HawalaExchange.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace HawalaExchange.Application.Services;

public partial class HawalaService
{
    private async Task<bool> IsNonFinancialUpdateAsync(Hawala h, UpdateHawalaDto d)
    {
        var sameCurrency = h.FromCurrencyId == h.ToCurrencyId;
        var sameAmount = d.ToAmount == h.ToAmount ||
            (sameCurrency && (d.ToAmount ?? h.FromAmount) == (h.ToAmount ?? h.FromAmount));
        var sameRate = d.ExchangeRate == h.ExchangeRate ||
            (sameCurrency && (d.ExchangeRate ?? 1) == (h.ExchangeRate ?? 1));
        // Match ApplyUpdate's nullable-field semantics. A submitted financial change
        // always follows the existing validation and posting path, even on closed periods.
        if ((d.CorrespondentId ?? h.CorrespondentId) != h.CorrespondentId ||
            (d.FromCurrencyId ?? h.FromCurrencyId) != h.FromCurrencyId ||
            (d.FromAmount ?? h.FromAmount) != h.FromAmount ||
            (d.ToCurrencyId ?? h.ToCurrencyId) != h.ToCurrencyId ||
            d.PaymentLocationId != h.PaymentLocationId || !sameAmount || !sameRate ||
            (d.CommissionAmount ?? 0) != (h.CommissionAmount ?? 0) ||
            (h.CommissionAmount > 0 && d.CommissionCurrencyId != h.CommissionCurrencyId) ||
            (d.AgentCommissionAmount ?? 0) != (h.AgentCommissionAmount ?? 0) ||
            (h.AgentCommissionAmount > 0 && d.AgentCommissionCurrencyId != h.AgentCommissionCurrencyId) ||
            (d.Status is not null && d.Status != h.Status)) return false;

        if (d.FromAccountId.HasValue && d.FromAccountId != await ResolveExistingFromAccountIdAsync(h)) return false;
        if (d.GeneratedSendHawalaNumber.HasValue &&
            !await _context.Hawalas.AnyAsync(x => x.SourceHawalaId == h.Id && x.Number == d.GeneratedSendHawalaNumber)) return false;
        return true;
    }

    private async Task UpdateMetadataAsync(Hawala h, UpdateHawalaDto d)
    {
        // Explicit allow-list: adding a DTO field cannot silently bypass financial checks.
        var values = new Dictionary<string, string?>
        {
            [nameof(Hawala.SenderName)] = d.SenderName,
            [nameof(Hawala.SenderFatherName)] = d.SenderFatherName,
            [nameof(Hawala.SenderPhone)] = d.SenderPhone,
            [nameof(Hawala.SenderTazkiraNumber)] = d.SenderTazkiraNumber,
            [nameof(Hawala.SenderTazkiraImagePath)] = d.SenderTazkiraImagePath,
            [nameof(Hawala.SenderAddress)] = d.SenderAddress,
            [nameof(Hawala.ReceiverName)] = d.ReceiverName,
            [nameof(Hawala.ReceiverFatherName)] = d.ReceiverFatherName,
            [nameof(Hawala.ReceiverPhone)] = d.ReceiverPhone,
            [nameof(Hawala.ReceiverTazkiraNumber)] = d.ReceiverTazkiraNumber,
            [nameof(Hawala.ReceiverTazkiraImagePath)] = d.ReceiverTazkiraImagePath,
            [nameof(Hawala.ReceiverAddress)] = d.ReceiverAddress,
            [nameof(Hawala.ReferenceNumber)] = d.ReferenceNumber,
            [nameof(Hawala.Notes)] = d.Notes
        };
        var changes = values.Where(x => !Equals(_context.Entry(h).Property(x.Key).CurrentValue, x.Value)).ToArray();
        if (changes.Length == 0) return;
        var children = await _context.Hawalas.Where(x => x.SourceHawalaId == h.Id && !x.IsDeleted && x.Status != "Cancel").ToListAsync();
        foreach (var change in changes)
        {
            _context.Entry(h).Property(change.Key).CurrentValue = change.Value;
            // The child has its own reference number and may have independently entered
            // recipient details. Mirror only the fields actually changed on the source.
            if (change.Key != nameof(Hawala.ReferenceNumber))
                foreach (var child in children) _context.Entry(child).Property(change.Key).CurrentValue = change.Value;
        }
        var imports = await _context.HawalaImportRows.Where(x => x.HawalaId == h.Id).ToListAsync();
        foreach (var row in imports)
        {
            if (changes.Any(x => x.Key == nameof(Hawala.SenderName))) row.SenderName = h.SenderName;
            if (changes.Any(x => x.Key == nameof(Hawala.ReceiverName))) row.ReceiverName = h.ReceiverName;
            if (changes.Any(x => x.Key == nameof(Hawala.ReferenceNumber))) row.ReferenceNumber = h.ReferenceNumber;
        }
    }
}
