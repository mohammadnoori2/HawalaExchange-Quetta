namespace HawalaExchange.Application.DTOs;

public sealed class CustomerActivityReportDto
{
    public long CustomerId { get; set; }
    public long? CorrespondentId { get; set; }
    public long? AccountId { get; set; }
    public string OwnerType => AccountId.HasValue ? "حساب" : CorrespondentId.HasValue ? "نمایندگی" : "مشتری";
    public string CustomerName { get; set; } = "";
    public string CustomerCode { get; set; } = "";
    public DateTime? FromDate { get; set; }
    public DateTime? ToDate { get; set; }
    public bool HasOperationFilter { get; set; }
    public string TotalsLabel => HasOperationFilter ? "جمع عملیات انتخاب‌شده" : "جمع بازه";
    public string BalanceExplanation => HasOperationFilter
        ? "جمع بدهکاری و طلبکاری مربوط به عملیات انتخاب‌شده است. مانده ابتدا و پایان بر اساس تمام فعالیت‌های حساب در بازه است."
        : "خلاصه حساب شامل تمام فعالیت‌های بازه است؛ فیلترهای جزئی فقط ردیف‌های جدول را محدود می‌کنند.";
    public List<CustomerActivityRowDto> Rows { get; set; } = [];
    public List<CustomerActivityBalanceDto> Balances { get; set; } = [];
}

public sealed class CustomerActivityBalanceDto
{
    public string Currency { get; set; } = "";
    public decimal Opening { get; set; }
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
    public decimal? OperationDebit { get; set; }
    public decimal? OperationCredit { get; set; }
    public decimal DisplayDebit => OperationDebit ?? Debit;
    public decimal DisplayCredit => OperationCredit ?? Credit;
    public decimal PendingCredit { get; set; }
    public decimal PendingDebit { get; set; }
    public decimal Closing => Opening + Credit - Debit;
}

public sealed class CustomerActivityRowDto
{
    public long? HawalaId { get; init; }
    public long? AccountMoneyOperationId { get; init; }
    public string? MoneyOperationType { get; set; }
    public string? HawalaType { get; set; }
    public DateTime Date { get; init; }
    public string Type { get; init; } = "";
    public string? Reference { get; init; }
    public decimal TalabKar { get; init; }
    public decimal BadehKar { get; init; }
    public string Currency { get; init; } = "";
    public string? AccountFrom { get; init; }
    public string? AccountTo { get; init; }
    public string? Description { get; init; }
    public string DisplayDescription { get; set; } = "";
    public decimal RunningBalance { get; set; }
}
