using HeapCare.Application.Billing;
using HeapCare.Application.Inpatient;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HeapCare.Infrastructure.Billing;

public sealed partial class BillingService
{
    public async Task<BillingResult<PatientAdvanceDepositDto>> GetPatientDepositAsync(
        Guid hospitalId, Guid patientId, CancellationToken ct)
    {
        if (hospitalId == Guid.Empty || patientId == Guid.Empty)
            return BillingResult<PatientAdvanceDepositDto>.Failure("Patient advance wallet not found.", 404);

        if (!roleAssignmentContext.CanAccessHospital(BillingPermissions.DepositRead, hospitalId) &&
            !roleAssignmentContext.CanAccessHospital(BillingPermissions.DepositManage, hospitalId))
            return BillingResult<PatientAdvanceDepositDto>.Failure("Patient advance wallet not found.", 404);

        if (!await db.HospitalPatientRegistrations.AsNoTracking()
            .AnyAsync(x => x.HospitalId == hospitalId && x.PatientId == patientId, ct))
            return BillingResult<PatientAdvanceDepositDto>.Failure("Patient registration not found at this hospital.", 404);

        var deposit = await db.PatientAdvanceDeposits.AsNoTracking()
            .FirstOrDefaultAsync(x => x.HospitalId == hospitalId && x.PatientId == patientId, ct);

        if (deposit is null)
        {
            return BillingResult<PatientAdvanceDepositDto>.Success(new PatientAdvanceDepositDto(
                Guid.Empty, hospitalId, patientId, 0m, 0m, 0m, 0m, 0, DateTimeOffset.UtcNow,
                Array.Empty<PatientDepositTransactionDto>()));
        }

        var transactions = await db.PatientDepositTransactions.AsNoTracking()
            .Where(x => x.DepositId == deposit.Id && x.HospitalId == hospitalId)
            .OrderByDescending(x => x.OccurredAtUtc)
            .ThenByDescending(x => x.Id)
            .Take(100)
            .Select(x => ToDto(x))
            .ToListAsync(ct);

        return BillingResult<PatientAdvanceDepositDto>.Success(new PatientAdvanceDepositDto(
            deposit.Id, deposit.HospitalId, deposit.PatientId, deposit.CurrentBalance,
            deposit.TotalCollected, deposit.TotalApplied, deposit.TotalRefunded,
            deposit.TransactionSequence, deposit.UpdatedAtUtc, transactions));
    }

    public async Task<BillingResult<PatientDepositTransactionDto>> CollectPatientDepositAsync(
        Guid hospitalId, Guid patientId, DepositCollectInput input, CancellationToken ct)
    {
        if (!HasActor())
            return BillingResult<PatientDepositTransactionDto>.Failure("Validated actor identity is required.", 401);

        if (hospitalId == Guid.Empty || patientId == Guid.Empty ||
            !roleAssignmentContext.CanManageHospital(BillingPermissions.DepositManage, hospitalId))
            return BillingResult<PatientDepositTransactionDto>.Failure("Hospital or patient not found.", 404);

        if (input is null || !BillingCalculations.HasValidPositiveCurrencyScale(input.Amount))
            return BillingResult<PatientDepositTransactionDto>.Failure("Deposit amount must be positive with at most two decimal places.", 400);

        if (string.IsNullOrWhiteSpace(input.Method) || !PaymentMethods.IsSupported(input.Method.Trim()))
            return BillingResult<PatientDepositTransactionDto>.Failure("Payment method must be Cash, UPI, Card or BankTransfer.", 400);

        if (input.Reference?.Trim().Length > 80)
            return BillingResult<PatientDepositTransactionDto>.Failure("Payment reference must be at most 80 characters.", 400);

        if (BillingCalculations.ContainsSensitivePaymentSecret(input.Reference))
            return BillingResult<PatientDepositTransactionDto>.Failure("Payment reference cannot contain full card numbers, CVV, PIN or raw UPI URIs.", 400);

        if (input.Notes?.Trim().Length > 240)
            return BillingResult<PatientDepositTransactionDto>.Failure("Notes must be at most 240 characters.", 400);

        if (input.IdempotencyKey?.Trim().Length > 80)
            return BillingResult<PatientDepositTransactionDto>.Failure("Idempotency key must be at most 80 characters.", 400);

        if (!await db.HospitalPatientRegistrations.AsNoTracking()
            .AnyAsync(x => x.HospitalId == hospitalId && x.PatientId == patientId, ct))
            return BillingResult<PatientDepositTransactionDto>.Failure("Patient registration not found at this hospital.", 404);

        if (input.AdmissionId is Guid admissionId)
        {
            var validAdmission = await db.InpatientAdmissions.AsNoTracking()
                .AnyAsync(x => x.Id == admissionId && x.HospitalId == hospitalId && x.PatientId == patientId &&
                               x.Status != InpatientAdmissionStatuses.Cancelled, ct);
            if (!validAdmission)
                return BillingResult<PatientDepositTransactionDto>.Failure("Inpatient admission not found for this patient.", 404);
        }

        var depositLock = $"billing-deposit:{db.CurrentTenantId}:{hospitalId}:{patientId}";
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({depositLock}, 0))", ct);

        var idemKey = NormalizeOptionalText(input.IdempotencyKey, 80);
        if (idemKey is not null)
        {
            var existing = await db.PatientDepositTransactions.AsNoTracking()
                .FirstOrDefaultAsync(x =>
                    x.HospitalId == hospitalId &&
                    x.PatientId == patientId &&
                    x.TransactionType == DepositTransactionTypes.Collect &&
                    x.IdempotencyKey == idemKey, ct);
            if (existing is not null)
                return BillingResult<PatientDepositTransactionDto>.Success(ToDto(existing));
        }

        var deposit = await db.PatientAdvanceDeposits
            .FirstOrDefaultAsync(x => x.HospitalId == hospitalId && x.PatientId == patientId, ct);
        if (deposit is null)
        {
            deposit = new PatientAdvanceDeposit
            {
                HospitalId = hospitalId,
                PatientId = patientId,
                CurrentBalance = 0m,
                TotalCollected = 0m,
                TotalApplied = 0m,
                TotalRefunded = 0m,
                TransactionSequence = 0
            };
            db.PatientAdvanceDeposits.Add(deposit);
        }

        deposit.CurrentBalance = decimal.Round(deposit.CurrentBalance + input.Amount, 2, MidpointRounding.AwayFromZero);
        deposit.TotalCollected = decimal.Round(deposit.TotalCollected + input.Amount, 2, MidpointRounding.AwayFromZero);
        deposit.TransactionSequence = checked(deposit.TransactionSequence + 1);

        var now = DateTimeOffset.UtcNow;
        var tx = new PatientDepositTransaction
        {
            HospitalId = hospitalId,
            DepositId = deposit.Id,
            PatientId = patientId,
            TransactionType = DepositTransactionTypes.Collect,
            Amount = input.Amount,
            BalanceAfter = deposit.CurrentBalance,
            PaymentMethod = input.Method.Trim(),
            Reference = NormalizeOptionalText(input.Reference, 80),
            ReceiptNumber = string.Empty,
            AdmissionId = input.AdmissionId,
            IdempotencyKey = idemKey,
            ActorIssuer = ActorIssuer!,
            ActorSubject = ActorSubject!,
            OccurredAtUtc = now,
            Notes = NormalizeOptionalText(input.Notes, 240)
        };
        tx.ReceiptNumber = $"DEP-{now:yyyyMMdd}-{tx.Id.ToString("N")[..8].ToUpperInvariant()}";

        db.PatientDepositTransactions.Add(tx);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return BillingResult<PatientDepositTransactionDto>.Failure("The deposit wallet changed concurrently. Refresh and retry.", 409);
        }

        return BillingResult<PatientDepositTransactionDto>.Success(ToDto(tx));
    }

    public async Task<BillingResult<PatientDepositTransactionDto>> AllocatePatientDepositToInvoiceAsync(
        Guid hospitalId, Guid patientId, DepositAllocateInput input, CancellationToken ct)
    {
        if (!HasActor())
            return BillingResult<PatientDepositTransactionDto>.Failure("Validated actor identity is required.", 401);

        if (hospitalId == Guid.Empty || patientId == Guid.Empty ||
            !roleAssignmentContext.CanManageHospital(BillingPermissions.DepositManage, hospitalId))
            return BillingResult<PatientDepositTransactionDto>.Failure("Hospital or patient not found.", 404);

        if (input is null || input.InvoiceId == Guid.Empty || !BillingCalculations.HasValidPositiveCurrencyScale(input.Amount))
            return BillingResult<PatientDepositTransactionDto>.Failure("An invoice and positive amount with at most two decimal places are required.", 400);

        if (input.IdempotencyKey?.Trim().Length > 80)
            return BillingResult<PatientDepositTransactionDto>.Failure("Idempotency key must be at most 80 characters.", 400);

        // Always lock Deposit BEFORE Invoice to preserve consistent lock ordering.
        var depositLock = $"billing-deposit:{db.CurrentTenantId}:{hospitalId}:{patientId}";
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({depositLock}, 0))", ct);

        var invoiceLock = $"billing-invoice-pay:{db.CurrentTenantId}:{input.InvoiceId}";
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({invoiceLock}, 0))", ct);

        var idemKey = NormalizeOptionalText(input.IdempotencyKey, 80);
        if (idemKey is not null)
        {
            var existing = await db.PatientDepositTransactions.AsNoTracking()
                .FirstOrDefaultAsync(x =>
                    x.HospitalId == hospitalId &&
                    x.PatientId == patientId &&
                    x.TransactionType == DepositTransactionTypes.Allocate &&
                    x.IdempotencyKey == idemKey, ct);
            if (existing is not null)
                return BillingResult<PatientDepositTransactionDto>.Success(ToDto(existing));
        }

        var deposit = await db.PatientAdvanceDeposits
            .FirstOrDefaultAsync(x => x.HospitalId == hospitalId && x.PatientId == patientId, ct);
        if (deposit is null || deposit.CurrentBalance < input.Amount)
            return BillingResult<PatientDepositTransactionDto>.Failure("Insufficient patient advance deposit balance.", 409);

        var invoice = await db.BillingInvoices
            .FirstOrDefaultAsync(x => x.Id == input.InvoiceId && x.HospitalId == hospitalId && x.PatientId == patientId, ct);
        if (invoice is null || !roleAssignmentContext.CanManageDepartment(BillingPermissions.DepositManage, hospitalId, invoice.DepartmentId))
            return BillingResult<PatientDepositTransactionDto>.Failure("Invoice not found for this patient.", 404);

        var (grossPaid, refunded, credited) = await LoadInvoiceFinancialTotalsAsync(invoice.Id, ct);
        var due = BillingCalculations.ComputeBalanceDue(invoice.NetTotal, grossPaid, refunded, credited);
        if (due <= 0m)
            return BillingResult<PatientDepositTransactionDto>.Failure("The invoice is already fully settled.", 409);
        if (input.Amount > due)
            return BillingResult<PatientDepositTransactionDto>.Failure("Advance allocation exceeds the outstanding invoice balance.", 409);

        deposit.CurrentBalance = decimal.Round(deposit.CurrentBalance - input.Amount, 2, MidpointRounding.AwayFromZero);
        deposit.TotalApplied = decimal.Round(deposit.TotalApplied + input.Amount, 2, MidpointRounding.AwayFromZero);
        deposit.TransactionSequence = checked(deposit.TransactionSequence + 1);

        var now = DateTimeOffset.UtcNow;
        var tx = new PatientDepositTransaction
        {
            HospitalId = hospitalId,
            DepositId = deposit.Id,
            PatientId = patientId,
            TransactionType = DepositTransactionTypes.Allocate,
            Amount = input.Amount,
            BalanceAfter = deposit.CurrentBalance,
            PaymentMethod = PaymentMethods.AdvanceAdjustment,
            Reference = invoice.InvoiceNumber,
            ReceiptNumber = string.Empty,
            InvoiceId = invoice.Id,
            AdmissionId = invoice.AdmissionId,
            IdempotencyKey = idemKey,
            ActorIssuer = ActorIssuer!,
            ActorSubject = ActorSubject!,
            OccurredAtUtc = now,
            Notes = NormalizeOptionalText(input.Notes, 240)
        };
        tx.ReceiptNumber = $"ADJ-{now:yyyyMMdd}-{tx.Id.ToString("N")[..8].ToUpperInvariant()}";

        var newGrossPaid = grossPaid + input.Amount;
        invoice.PaymentSequence = checked(invoice.PaymentSequence + 1);
        invoice.Status = ComputeInvoiceSettlementStatus(invoice.NetTotal, newGrossPaid, refunded, credited);

        var payment = new BillingPayment
        {
            HospitalId = hospitalId,
            InvoiceId = invoice.Id,
            PatientDepositTransactionId = tx.Id,
            ReceiptNumber = string.Empty,
            Amount = input.Amount,
            Method = PaymentMethods.AdvanceAdjustment,
            Reference = tx.ReceiptNumber,
            PaidAtUtc = now
        };
        payment.ReceiptNumber = $"RCT-{now:yyyyMMdd}-{payment.Id.ToString("N")[..8].ToUpperInvariant()}";

        db.PatientDepositTransactions.Add(tx);
        db.BillingPayments.Add(payment);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return BillingResult<PatientDepositTransactionDto>.Failure("The deposit balance or invoice changed concurrently. Refresh and retry.", 409);
        }

        return BillingResult<PatientDepositTransactionDto>.Success(ToDto(tx));
    }

    public async Task<BillingResult<PatientDepositTransactionDto>> RefundPatientDepositAsync(
        Guid hospitalId, Guid patientId, DepositRefundInput input, CancellationToken ct)
    {
        if (!HasActor())
            return BillingResult<PatientDepositTransactionDto>.Failure("Validated actor identity is required.", 401);

        if (hospitalId == Guid.Empty || patientId == Guid.Empty ||
            !roleAssignmentContext.CanManageHospital(BillingPermissions.DepositManage, hospitalId))
            return BillingResult<PatientDepositTransactionDto>.Failure("Hospital or patient not found.", 404);

        if (input is null || !BillingCalculations.HasValidPositiveCurrencyScale(input.Amount))
            return BillingResult<PatientDepositTransactionDto>.Failure("Refund amount must be positive with at most two decimal places.", 400);

        if (string.IsNullOrWhiteSpace(input.Method) || !PaymentMethods.IsSupported(input.Method.Trim()))
            return BillingResult<PatientDepositTransactionDto>.Failure("Refund method must be Cash, UPI, Card or BankTransfer.", 400);

        if (BillingCalculations.ContainsSensitivePaymentSecret(input.Reference))
            return BillingResult<PatientDepositTransactionDto>.Failure("Reference cannot contain full card numbers, CVV, PIN or raw UPI URIs.", 400);

        var reason = NormalizeOptionalText(input.Reason, 240);
        if (reason is null)
            return BillingResult<PatientDepositTransactionDto>.Failure("A refund reason of 1 to 240 characters is required.", 400);

        var depositLock = $"billing-deposit:{db.CurrentTenantId}:{hospitalId}:{patientId}";
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({depositLock}, 0))", ct);

        var idemKey = NormalizeOptionalText(input.IdempotencyKey, 80);
        if (idemKey is not null)
        {
            var existing = await db.PatientDepositTransactions.AsNoTracking()
                .FirstOrDefaultAsync(x =>
                    x.HospitalId == hospitalId &&
                    x.PatientId == patientId &&
                    x.TransactionType == DepositTransactionTypes.Refund &&
                    x.IdempotencyKey == idemKey, ct);
            if (existing is not null)
                return BillingResult<PatientDepositTransactionDto>.Success(ToDto(existing));
        }

        var deposit = await db.PatientAdvanceDeposits
            .FirstOrDefaultAsync(x => x.HospitalId == hospitalId && x.PatientId == patientId, ct);
        if (deposit is null || deposit.CurrentBalance < input.Amount)
            return BillingResult<PatientDepositTransactionDto>.Failure("Refund exceeds available unapplied advance deposit balance.", 409);

        deposit.CurrentBalance = decimal.Round(deposit.CurrentBalance - input.Amount, 2, MidpointRounding.AwayFromZero);
        deposit.TotalRefunded = decimal.Round(deposit.TotalRefunded + input.Amount, 2, MidpointRounding.AwayFromZero);
        deposit.TransactionSequence = checked(deposit.TransactionSequence + 1);

        var now = DateTimeOffset.UtcNow;
        var tx = new PatientDepositTransaction
        {
            HospitalId = hospitalId,
            DepositId = deposit.Id,
            PatientId = patientId,
            TransactionType = DepositTransactionTypes.Refund,
            Amount = input.Amount,
            BalanceAfter = deposit.CurrentBalance,
            PaymentMethod = input.Method.Trim(),
            Reference = NormalizeOptionalText(input.Reference, 80),
            ReceiptNumber = string.Empty,
            IdempotencyKey = idemKey,
            ActorIssuer = ActorIssuer!,
            ActorSubject = ActorSubject!,
            OccurredAtUtc = now,
            Notes = reason
        };
        tx.ReceiptNumber = $"DRF-{now:yyyyMMdd}-{tx.Id.ToString("N")[..8].ToUpperInvariant()}";

        db.PatientDepositTransactions.Add(tx);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return BillingResult<PatientDepositTransactionDto>.Failure("The deposit wallet changed concurrently. Refresh and retry.", 409);
        }

        return BillingResult<PatientDepositTransactionDto>.Success(ToDto(tx));
    }

    private static PatientDepositTransactionDto ToDto(PatientDepositTransaction x) =>
        new(x.Id, x.HospitalId, x.DepositId, x.PatientId, x.TransactionType, x.Amount, x.BalanceAfter,
            x.PaymentMethod, x.Reference, x.ReceiptNumber, x.InvoiceId, x.AdmissionId, x.OccurredAtUtc, x.Notes);
}
