using System;
using System.Collections.Generic;

using HawalaExchange.Application.Services;

namespace HawalaExchange.Application.DTOs
{
    public class HawalaSettlementRateInfoDto
    {
        public long SourceCurrencyId { get; set; }
        public string SourceCurrencyCode { get; set; } = string.Empty;
        public decimal SourceAmount { get; set; }
        public decimal ExchangeRate { get; set; }
        public decimal TargetAmount { get; set; }
        public string TargetCurrencyCode { get; set; } = string.Empty;
    }

    public class HawalaDto
    {
        public bool HasIndependentExchange { get; set; }
        public decimal? SettlementConvertedPrincipal { get; set; }
        public string? SettlementConvertedCurrency { get; set; }
        public decimal? IndependentExchangeAmount { get; set; }
        public string? IndependentExchangeCurrency { get; set; }
        public string? CancellationAccountingMode { get; set; }
        public long? CompensatesHawalaId { get; set; }
        public long Id { get; set; }
        public long Number { get; set; }
        public string HawalaType { get; set; } = string.Empty;
        public string HawalaTypeName => AppDisplayText.HawalaType(HawalaType);
        public long? FromAccountId { get; set; }
        public string? FromAccountName { get; set; }
        public long? CorrespondentId { get; set; }
        // در CreateHawalaDto
        public long? PaymentLocationId { get; set; }

        // در HawalaDto
        public string? PaymentLocationName { get; set; }
        public string? PaymentLocationAddress { get; set; }
        public string? CorrespondentName { get; set; }
        public string? SenderName { get; set; }
        public string? SenderFatherName { get; set; }
        public string? SenderPhone { get; set; }
        public string? SenderTazkiraNumber { get; set; }
        public string? SenderTazkiraImagePath { get; set; }
        public string? SenderAddress { get; set; }
        public string? ReceiverName { get; set; }
        public string? ReceiverFatherName { get; set; }
        public string? ReceiverPhone { get; set; }
        public string? ReceiverTazkiraNumber { get; set; }
        public string? ReceiverTazkiraImagePath { get; set; }
        public string? ReceiverAddress { get; set; }
        public long FromCurrencyId { get; set; }
        public string FromCurrencyCode { get; set; } = string.Empty;
        public string FromCurrencyName { get; set; } = string.Empty;
        public decimal FromAmount { get; set; }
        public long ToCurrencyId { get; set; }
        public string ToCurrencyCode { get; set; } = string.Empty;
        public string ToCurrencyName { get; set; } = string.Empty;
        public decimal? ToAmount { get; set; }
        public decimal? ExchangeRate { get; set; }
        public decimal? CommissionAmount { get; set; }
        public long? CommissionCurrencyId { get; set; }
        public string? CommissionCurrencyCode { get; set; }
        public string? CommissionCurrencyName { get; set; }
        public decimal? AgentCommissionAmount { get; set; }
        public long? AgentCommissionCurrencyId { get; set; }
        public string? AgentCommissionCurrencyCode { get; set; }
        public string? AgentCommissionCurrencyName { get; set; }
        public decimal? CommissionBaseUsdAmount { get; set; }
        public decimal? CommissionUsdToAfnRate { get; set; }
        public DateTime? CommissionValuationDate { get; set; }
        public DateTime? CommissionValuedAt { get; set; }
        public string? ReferenceNumber { get; set; }
        public string? Notes { get; set; }
        public string Status { get; set; } = "Pending";
        public string StatusName => Status == "Cancel" && CancellationAccountingMode == "ManualPending" ? "لغوشده — در انتظار حواله جبرانی"
            : Status == "Cancel" && CancellationAccountingMode == "Compensated" ? "لغوشده — جبران‌شده"
            : AppDisplayText.Status(Status, HawalaType);
        public DateTime CreatedAt { get; set; }
        public long CreatedBy { get; set; }
        public string? CreatedByName { get; set; }
        public DateTime? PaidAt { get; set; }
        public long? PaidBy { get; set; }
        public long? PaidFromAccountId { get; set; }
        public string? PaidFromAccountName { get; set; }
        public string? PaidFromAccountType { get; set; }
        public long? SourceHawalaId { get; set; }
        public bool IsSystemGenerated { get; set; }
        public bool IsBulkImportGeneratedSend { get; set; }
        public bool HasPeriodicCommissionHistory { get; set; }
        public bool IsBulkImported { get; set; }
        public decimal? PeriodicCommissionAfn { get; set; }
        public string PeriodicCommissionCurrencyCode =>
            HawalaType == "HawalaReceive" ? "USD" : ToCurrencyCode;
        public long? GeneratedSendHawalaNumber { get; set; }
        public string? PaymentLocation { get; set; }
        public DateTime? CancelledAt { get; set; }
        public long? CancelledBy { get; set; }
        public string? CancelReason { get; set; }
        public long? SettlementCurrencyId { get; set; }
        public string? SettlementCurrencyCode { get; set; }
        public bool IsSettlementConverted { get; set; }
        public List<HawalaSettlementRateInfoDto> SettlementRates { get; set; } = [];
        public bool CanEditSettlementRate { get; set; }
        public long SettlementSourceCurrencyId => HawalaType == "HawalaSend" ? ToCurrencyId : FromCurrencyId;
        public string SettlementSourceCurrencyCode => HawalaType == "HawalaSend" ? ToCurrencyCode : FromCurrencyCode;
        public decimal? SettlementExchangeRate => SettlementRates.FirstOrDefault(x => x.SourceCurrencyId == SettlementSourceCurrencyId)?.ExchangeRate;
        public decimal? SettlementTargetAmount => SettlementRates.FirstOrDefault(x => x.SourceCurrencyId == SettlementSourceCurrencyId)?.TargetAmount;
        public string SettlementState => Status == "Cancel" || !SettlementCurrencyId.HasValue
            ? "None"
            : SettlementSourceCurrencyId == SettlementCurrencyId
                ? "Native"
                : IsSettlementConverted ? "Converted" : "Pending";
    }

    public class CreateHawalaDto
    {
        public long Number { get; set; }
        public string HawalaType { get; set; } = string.Empty;
        public long? CorrespondentId { get; set; }
        public long? PaymentLocationId { get; set; }
        public long? FromAccountId { get; set; }
        public string? SenderName { get; set; }
        public string? SenderFatherName { get; set; }
        public string? SenderPhone { get; set; }
        public string? SenderTazkiraNumber { get; set; }
        public string? SenderTazkiraImagePath { get; set; }
        public string? SenderAddress { get; set; }
        public string? ReceiverName { get; set; }
        public string? ReceiverFatherName { get; set; }
        public string? ReceiverPhone { get; set; }
        public string? ReceiverTazkiraNumber { get; set; }
        public string? ReceiverTazkiraImagePath { get; set; }
        public string? ReceiverAddress { get; set; }
        public long FromCurrencyId { get; set; }
        public decimal FromAmount { get; set; }
        public long ToCurrencyId { get; set; }
        public decimal? ToAmount { get; set; }
        public decimal? ExchangeRate { get; set; }
        public decimal? CommissionAmount { get; set; }
        public long? CommissionCurrencyId { get; set; }
        public decimal? AgentCommissionAmount { get; set; }
        public long? AgentCommissionCurrencyId { get; set; }
        public string? ReferenceNumber { get; set; }
        public string? Notes { get; set; }
        public string Status { get; set; } = "Pending";
        public string? PaymentLocation { get; set; }
        public long? GeneratedSendHawalaNumber { get; set; }
        public decimal? GeneratedSendAgentCommissionAmount { get; set; }
        public long? GeneratedSendAgentCommissionCurrencyId { get; set; }
        public string? GeneratedSendReferenceNumber { get; set; }
        public bool HasPeriodicCommissionHistory { get; set; }
        public bool IsBulkImported { get; set; }
    }

    public class UpdateHawalaDto
    {
        public long? CorrespondentId { get; set; }
        public long? FromCurrencyId { get; set; }
        public decimal? FromAmount { get; set; }
        public long? ToCurrencyId { get; set; }
        public long? PaymentLocationId { get; set; }
        public long? FromAccountId { get; set; }
        public string? SenderName { get; set; }
        public string? SenderFatherName { get; set; }
        public string? SenderPhone { get; set; }
        public string? SenderTazkiraNumber { get; set; }
        public string? SenderTazkiraImagePath { get; set; }
        public string? SenderAddress { get; set; }
        public string? ReceiverName { get; set; }
        public string? ReceiverFatherName { get; set; }
        public string? ReceiverPhone { get; set; }
        public string? ReceiverTazkiraNumber { get; set; }
        public string? ReceiverTazkiraImagePath { get; set; }
        public string? ReceiverAddress { get; set; }
        public decimal? ToAmount { get; set; }
        public decimal? ExchangeRate { get; set; }
        public decimal? CommissionAmount { get; set; }
        public long? CommissionCurrencyId { get; set; }
        public decimal? AgentCommissionAmount { get; set; }
        public long? AgentCommissionCurrencyId { get; set; }
        public string? ReferenceNumber { get; set; }
        public string? Notes { get; set; }
        public string? PaymentLocation { get; set; }
        public long? GeneratedSendHawalaNumber { get; set; }
        public string? PeriodicCommissionHandling { get; set; }
        public string? Status { get; set; }
       
    }

    public class PayHawalaDto
    {
        public bool SaveReceiver { get; set; }
        public long PaidFromAccountId { get; set; }
        public decimal? AgentCommissionAmount { get; set; }
        public long? AgentCommissionCurrencyId { get; set; }
        public string ReceiverName { get; set; } = string.Empty;
        public string? ReceiverFatherName { get; set; }
        public string? ReceiverPhone { get; set; }
        public string? ReceiverTazkiraNumber { get; set; }
        public string? ReceiverTazkiraImagePath { get; set; }
        public string? ReceiverAddress { get; set; }
    }

    public class AddHawalaAgentCommissionDto
    {
        public decimal Amount { get; set; }
        public long CurrencyId { get; set; }
    }

    public class UpdateHawalaAgentCommissionDto : AddHawalaAgentCommissionDto
    {
        public decimal PreviousAmount { get; set; }
        public long? PreviousCurrencyId { get; set; }
    }

    public class CancelHawalaDto
    {
        public string ConfirmationToken { get; set; } = string.Empty;
        public string CompensationMode { get; set; } = "Manual";
        public string CancelReason { get; set; } = string.Empty;
        // Compatibility field: the cancellation workflow always preserves registered commissions.
        public bool ReverseCommission { get; set; } = true;
    }

    public class HawalaFilterDto
    {
        public HawalaIdentifierSearch Identifier { get; set; } = new();
        public HawalaExtraFilter Extra { get; set; } = new();
        public long Number { get; set; }
        public string? SearchTerm { get; set; }
        public decimal? SearchAmount { get; set; }
        public string? HawalaType { get; set; }
        public string? Status { get; set; }
        public long? CorrespondentId { get; set; }
        public long? PaymentLocationId { get; set; }
        public long? CurrencyId { get; set; }
        public decimal? MinAmount { get; set; }
        public decimal? MaxAmount { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
        public int PageNumber { get; set; } = 1;
        public int PageSize { get; set; } = 10;
        public string SortColumn { get; set; } = "CreatedAt";
        public string SortDirection { get; set; } = "desc";
        public bool IncludeTotalAmount { get; set; }
        public bool IncludeDirectCommissionTotals { get; set; }
        public bool IncludeBrowserAmounts { get; set; }
        public bool OmitPartyDetails { get; set; }
        public bool PreferExactIdentifiers { get; set; }
    }

    public class HawalaListResultDto
    {
        public List<HawalaBrowserAmountRow> AmountRows { get; set; } = [];
        public List<HawalaDirectCommissionTotalDto> DirectCommissionTotals { get; set; } = [];
        public List<HawalaDto> Items { get; set; } = new();
        public int TotalCount { get; set; }
        public int TotalPages { get; set; }
        public decimal TotalFromAmount { get; set; }
    }

    public class HawalaDirectCommissionTotalDto
    {
        public long CurrencyId { get; set; }
        public string Currency { get; set; } = "";
        public decimal Received { get; set; }
        public decimal Paid { get; set; }
    }

    public class HawalaStatisticsDto
    {
        public int HawalaSendCount { get; set; }
        public int HawalaReceiveCount { get; set; }
        public int HawalaOtherCount { get; set; }
        public int PendingCount { get; set; }
        public int PaidCount { get; set; }
    }


}
