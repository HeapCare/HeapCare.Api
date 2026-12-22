using System.Text.RegularExpressions;

namespace HeapCare.Application.Billing;

public sealed record BillingLineCalculation(
    decimal GrossAmount,
    decimal DiscountAmount,
    decimal TaxableAmount,
    decimal ProvisionalTaxRatePercent,
    decimal ProvisionalTaxAmount,
    decimal NetAmount);

public static partial class BillingCalculations
{
    public const decimal MaxMoneyAmount = 9_999_999_999_999_999.99m;

    public static bool HasValidCurrencyScale(decimal value) =>
        value >= 0m && value <= MaxMoneyAmount && decimal.Round(value, 2) == value;

    public static bool HasValidPositiveCurrencyScale(decimal value) =>
        value > 0m && value <= MaxMoneyAmount && decimal.Round(value, 2) == value;

    public static BillingLineCalculation CalculateLine(
        decimal unitPrice,
        int quantity,
        decimal discountAmount,
        decimal taxRatePercent)
    {
        var gross = decimal.Round(unitPrice * quantity, 2, MidpointRounding.AwayFromZero);
        var discount = decimal.Round(discountAmount, 2, MidpointRounding.AwayFromZero);
        var taxable = Math.Max(0m, gross - discount);
        var rate = decimal.Round(taxRatePercent, 2, MidpointRounding.AwayFromZero);
        var tax = decimal.Round(taxable * rate / 100m, 2, MidpointRounding.AwayFromZero);
        var net = taxable + tax;
        return new BillingLineCalculation(gross, discount, taxable, rate, tax, net);
    }

    public static decimal ComputeRefundableCeiling(decimal grossPaid, decimal committedRefunds) =>
        Math.Max(0m, decimal.Round(grossPaid - committedRefunds, 2, MidpointRounding.AwayFromZero));

    public static decimal ComputeCreditNoteCeiling(decimal netTotal, decimal committedCreditNotes) =>
        Math.Max(0m, decimal.Round(netTotal - committedCreditNotes, 2, MidpointRounding.AwayFromZero));

    public static decimal ComputeBalanceDue(
        decimal netTotal,
        decimal grossPaid,
        decimal settledRefunds,
        decimal settledCreditNotes)
    {
        var netPaid = grossPaid - settledRefunds;
        return Math.Max(0m, decimal.Round(netTotal - settledCreditNotes - netPaid, 2, MidpointRounding.AwayFromZero));
    }

    public static decimal ComputeReconciliationVariance(
        decimal expectedCash,
        decimal expectedUpi,
        decimal expectedCard,
        decimal expectedBankTransfer,
        decimal expectedRefundsOut,
        decimal countedCash,
        decimal countedUpi,
        decimal countedCard,
        decimal countedBankTransfer)
    {
        var expectedNet = expectedCash + expectedUpi + expectedCard + expectedBankTransfer - expectedRefundsOut;
        var countedNet = countedCash + countedUpi + countedCard + countedBankTransfer;
        return decimal.Round(countedNet - expectedNet, 2, MidpointRounding.AwayFromZero);
    }

    public static bool ContainsSensitivePaymentSecret(string? reference)
    {
        if (string.IsNullOrWhiteSpace(reference))
            return false;

        var trimmed = reference.Trim();
        var digitsOnly = DigitsRegex().Replace(trimmed, string.Empty);
        if (digitsOnly.Length is >= 13 and <= 19 && LuhnPasses(digitsOnly))
            return true;

        return SensitiveKeywordRegex().IsMatch(trimmed);
    }

    private static bool LuhnPasses(string digits)
    {
        var sum = 0;
        var alternate = false;
        for (var i = digits.Length - 1; i >= 0; i--)
        {
            var digit = digits[i] - '0';
            if (alternate)
            {
                digit *= 2;
                if (digit > 9) digit -= 9;
            }
            sum += digit;
            alternate = !alternate;
        }
        return sum % 10 == 0;
    }

    [GeneratedRegex("[^0-9]")]
    private static partial Regex DigitsRegex();

    [GeneratedRegex(@"\b(cvv|cvc|pin|mpin|upi://)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SensitiveKeywordRegex();
}
