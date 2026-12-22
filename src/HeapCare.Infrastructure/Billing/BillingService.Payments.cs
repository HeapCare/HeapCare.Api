using HeapCare.Application.Billing;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HeapCare.Infrastructure.Billing;

public sealed partial class BillingService
{
    public async Task<BillingResult<PaymentDto>> RecordPaymentAsync(
        Guid hospitalId, Guid invoiceId, PaymentCreateInput input, CancellationToken ct)
    {
        if (input is null || !BillingCalculations.HasValidPositiveCurrencyScale(input.Amount))
            return BillingResult<PaymentDto>.Failure("Payment amount must be positive and have at most two decimal places.", 400);
        if (string.IsNullOrWhiteSpace(input.Method) || !PaymentMethods.IsSupported(input.Method))
            return BillingResult<PaymentDto>.Failure("Payment method must be Cash, UPI, Card or BankTransfer.", 400);
        if (input.Reference?.Trim().Length > 80)
            return BillingResult<PaymentDto>.Failure("Payment reference must be at most 80 characters.", 400);
        if (BillingCalculations.ContainsSensitivePaymentSecret(input.Reference))
            return BillingResult<PaymentDto>.Failure("Payment reference cannot contain full card numbers, CVV, PIN or raw UPI URIs.", 400);

        var invoiceLock = $"billing-invoice-pay:{db.CurrentTenantId}:{invoiceId}";
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({invoiceLock}, 0))", ct);

        var invoice = await db.BillingInvoices.FirstOrDefaultAsync(
            x => x.Id == invoiceId && x.HospitalId == hospitalId, ct);
        if (invoice is null || !roleAssignmentContext.CanManageDepartment(BillingPermissions.PaymentManage, hospitalId, invoice.DepartmentId))
            return BillingResult<PaymentDto>.Failure("Invoice not found.", 404);

        var (grossPaid, refunded, credited) = await LoadInvoiceFinancialTotalsAsync(invoice.Id, ct);
        var due = BillingCalculations.ComputeBalanceDue(invoice.NetTotal, grossPaid, refunded, credited);
        if (due <= 0m)
            return BillingResult<PaymentDto>.Failure("The invoice is already fully paid.", 409);
        if (input.Amount > due)
            return BillingResult<PaymentDto>.Failure("Payment exceeds the outstanding invoice balance.", 409);

        invoice.PaymentSequence = checked(invoice.PaymentSequence + 1);
        invoice.Status = ComputeInvoiceSettlementStatus(invoice.NetTotal, grossPaid + input.Amount, refunded, credited);
        var payment = new BillingPayment
        {
            HospitalId = hospitalId,
            InvoiceId = invoice.Id,
            ReceiptNumber = string.Empty,
            Amount = input.Amount,
            Method = input.Method,
            Reference = string.IsNullOrWhiteSpace(input.Reference) ? null : input.Reference.Trim(),
            PaidAtUtc = DateTimeOffset.UtcNow
        };
        payment.ReceiptNumber = $"RCT-{payment.PaidAtUtc:yyyyMMdd}-{payment.Id.ToString("N")[..8].ToUpperInvariant()}";
        db.BillingPayments.Add(payment);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return BillingResult<PaymentDto>.Failure("The invoice balance changed during payment. Refresh the invoice and retry.", 409);
        }
        return BillingResult<PaymentDto>.Success(ToDto(payment));
    }

    public async Task<BillingResult<PaymentBatchDto>> RecordMultiInvoicePaymentAsync(
        Guid hospitalId, MultiInvoicePaymentCreateInput input, CancellationToken ct)
    {
        if (!HasActor())
            return BillingResult<PaymentBatchDto>.Failure("Validated actor identity is required.", 401);

        if (hospitalId == Guid.Empty || input is null || input.PatientId == Guid.Empty ||
            input.Allocations is null || input.Allocations.Count is < 1 or > 25)
            return BillingResult<PaymentBatchDto>.Failure("A patient and 1 to 25 invoice allocations are required.", 400);

        if (!BillingCalculations.HasValidPositiveCurrencyScale(input.TotalAmount))
            return BillingResult<PaymentBatchDto>.Failure("Total payment amount must be positive with at most two decimal places.", 400);

        if (string.IsNullOrWhiteSpace(input.Method) || !PaymentMethods.IsSupported(input.Method.Trim()))
            return BillingResult<PaymentBatchDto>.Failure("Payment method must be Cash, UPI, Card or BankTransfer.", 400);

        if (input.Reference?.Trim().Length > 80)
            return BillingResult<PaymentBatchDto>.Failure("Payment reference must be at most 80 characters.", 400);
        if (BillingCalculations.ContainsSensitivePaymentSecret(input.Reference))
            return BillingResult<PaymentBatchDto>.Failure("Payment reference cannot contain full card numbers, CVV, PIN or raw UPI URIs.", 400);

        if (input.IdempotencyKey?.Trim().Length > 80)
            return BillingResult<PaymentBatchDto>.Failure("Idempotency key must be at most 80 characters.", 400);

        if (input.Allocations.Any(a => a.InvoiceId == Guid.Empty || !BillingCalculations.HasValidPositiveCurrencyScale(a.Amount)) ||
            input.Allocations.Select(a => a.InvoiceId).Distinct().Count() != input.Allocations.Count)
            return BillingResult<PaymentBatchDto>.Failure("Allocations must specify distinct invoices with positive amounts.", 400);

        var allocatedSum = decimal.Round(input.Allocations.Sum(a => a.Amount), 2, MidpointRounding.AwayFromZero);
        if (allocatedSum != decimal.Round(input.TotalAmount, 2, MidpointRounding.AwayFromZero))
            return BillingResult<PaymentBatchDto>.Failure("The sum of allocated amounts must equal TotalAmount.", 400);

        var idemKey = NormalizeOptionalText(input.IdempotencyKey, 80);
        if (idemKey is not null)
        {
            var idemLock = $"billing-pay-batch-idem:{db.CurrentTenantId}:{hospitalId}:{idemKey}";
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({idemLock}, 0))", ct);
            var existingBatch = await db.BillingPaymentBatches.AsNoTracking()
                .FirstOrDefaultAsync(x => x.HospitalId == hospitalId && x.IdempotencyKey == idemKey, ct);
            if (existingBatch is not null)
            {
                var loaded = await BuildPaymentBatchDtoAsync(hospitalId, existingBatch, ct);
                return loaded is null
                    ? BillingResult<PaymentBatchDto>.Failure("Payment batch not found.", 404)
                    : BillingResult<PaymentBatchDto>.Success(loaded);
            }
        }

        // Lock all targeted invoices in ascending sorted order to prevent deadlocks.
        var sortedInvoiceIds = input.Allocations.Select(a => a.InvoiceId).OrderBy(id => id).ToArray();
        foreach (var invoiceId in sortedInvoiceIds)
        {
            var lockKey = $"billing-invoice-pay:{db.CurrentTenantId}:{invoiceId}";
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))", ct);
        }

        var invoices = await db.BillingInvoices
            .Where(x => x.HospitalId == hospitalId && sortedInvoiceIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, ct);

        if (invoices.Count != sortedInvoiceIds.Length ||
            invoices.Values.Any(inv =>
                inv.PatientId != input.PatientId ||
                !roleAssignmentContext.CanManageDepartment(BillingPermissions.PaymentManage, hospitalId, inv.DepartmentId)))
            return BillingResult<PaymentBatchDto>.Failure("One or more invoices were not found for this patient in your authorized scope.", 404);

        var now = DateTimeOffset.UtcNow;
        var batch = new BillingPaymentBatch
        {
            HospitalId = hospitalId,
            PatientId = input.PatientId,
            MasterReceiptNumber = string.Empty,
            TotalAmount = input.TotalAmount,
            Method = input.Method.Trim(),
            Reference = NormalizeOptionalText(input.Reference, 80),
            IdempotencyKey = idemKey,
            PaidAtUtc = now,
            ActorIssuer = ActorIssuer!,
            ActorSubject = ActorSubject!
        };
        batch.MasterReceiptNumber = $"MRCT-{now:yyyyMMdd}-{batch.Id.ToString("N")[..8].ToUpperInvariant()}";

        var allocationsResult = new List<PaymentBatchAllocationDto>(input.Allocations.Count);
        foreach (var line in input.Allocations)
        {
            var invoice = invoices[line.InvoiceId];
            var (grossPaid, refunded, credited) = await LoadInvoiceFinancialTotalsAsync(invoice.Id, ct);
            var due = BillingCalculations.ComputeBalanceDue(invoice.NetTotal, grossPaid, refunded, credited);
            if (due <= 0m)
                return BillingResult<PaymentBatchDto>.Failure($"Invoice {invoice.InvoiceNumber} is already settled.", 409);
            if (line.Amount > due)
                return BillingResult<PaymentBatchDto>.Failure($"Allocation exceeds balance due on invoice {invoice.InvoiceNumber}.", 409);

            var newGrossPaid = grossPaid + line.Amount;
            var newStatus = ComputeInvoiceSettlementStatus(invoice.NetTotal, newGrossPaid, refunded, credited);
            var newBalance = BillingCalculations.ComputeBalanceDue(invoice.NetTotal, newGrossPaid, refunded, credited);

            invoice.PaymentSequence = checked(invoice.PaymentSequence + 1);
            invoice.Status = newStatus;

            var payment = new BillingPayment
            {
                HospitalId = hospitalId,
                InvoiceId = invoice.Id,
                PaymentBatchId = batch.Id,
                ReceiptNumber = string.Empty,
                Amount = line.Amount,
                Method = batch.Method,
                Reference = batch.Reference ?? batch.MasterReceiptNumber,
                PaidAtUtc = now
            };
            payment.ReceiptNumber = $"RCT-{now:yyyyMMdd}-{payment.Id.ToString("N")[..8].ToUpperInvariant()}";
            db.BillingPayments.Add(payment);

            allocationsResult.Add(new PaymentBatchAllocationDto(
                payment.Id, invoice.Id, invoice.InvoiceNumber, payment.ReceiptNumber,
                line.Amount, newStatus, newBalance));
        }

        db.BillingPaymentBatches.Add(batch);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return BillingResult<PaymentBatchDto>.Failure("One or more invoice balances changed during payment allocation. Refresh and retry.", 409);
        }

        return BillingResult<PaymentBatchDto>.Success(new PaymentBatchDto(
            batch.Id, batch.HospitalId, batch.PatientId, batch.MasterReceiptNumber,
            batch.TotalAmount, batch.Method, batch.Reference, batch.PaidAtUtc, allocationsResult));
    }

    public async Task<BillingResult<PaymentBatchDto>> GetPaymentBatchAsync(
        Guid hospitalId, Guid batchId, CancellationToken ct)
    {
        if (hospitalId == Guid.Empty || batchId == Guid.Empty)
            return BillingResult<PaymentBatchDto>.Failure("Payment batch not found.", 404);

        var batch = await db.BillingPaymentBatches.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == batchId && x.HospitalId == hospitalId, ct);
        if (batch is null)
            return BillingResult<PaymentBatchDto>.Failure("Payment batch not found.", 404);

        var dto = await BuildPaymentBatchDtoAsync(hospitalId, batch, ct);
        return dto is null
            ? BillingResult<PaymentBatchDto>.Failure("Payment batch not found.", 404)
            : BillingResult<PaymentBatchDto>.Success(dto);
    }

    private async Task<PaymentBatchDto?> BuildPaymentBatchDtoAsync(
        Guid hospitalId, BillingPaymentBatch batch, CancellationToken ct)
    {
        var rows = await db.BillingPayments.AsNoTracking()
            .Where(p => p.HospitalId == hospitalId && p.PaymentBatchId == batch.Id)
            .Join(db.BillingInvoices.AsNoTracking(),
                p => p.InvoiceId,
                i => i.Id,
                (p, i) => new { Payment = p, Invoice = i })
            .OrderBy(x => x.Invoice.InvoiceNumber)
            .ToListAsync(ct);

        if (rows.Count == 0 ||
            rows.Any(r => !roleAssignmentContext.CanAccessDepartment(BillingPermissions.InvoiceRead, hospitalId, r.Invoice.DepartmentId)))
            return null;

        var invoiceIds = rows.Select(r => r.Invoice.Id).Distinct().ToArray();
        var summaries = await BuildInvoiceSummariesAsync(hospitalId, rows.Select(r => r.Invoice).DistinctBy(i => i.Id).ToArray(), ct);
        var byInvoice = summaries.ToDictionary(s => s.Id);

        var allocations = rows.Select(r =>
        {
            var summary = byInvoice[r.Invoice.Id];
            return new PaymentBatchAllocationDto(
                r.Payment.Id, r.Invoice.Id, r.Invoice.InvoiceNumber, r.Payment.ReceiptNumber,
                r.Payment.Amount, summary.Status, summary.BalanceDue);
        }).ToArray();

        return new PaymentBatchDto(
            batch.Id, batch.HospitalId, batch.PatientId, batch.MasterReceiptNumber,
            batch.TotalAmount, batch.Method, batch.Reference, batch.PaidAtUtc, allocations);
    }

    public async Task<BillingResult<IReadOnlyList<PaymentDto>>> ListPaymentsAsync(
        Guid hospitalId, Guid invoiceId, CancellationToken ct)
    {
        var invoice = await db.BillingInvoices.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == invoiceId && x.HospitalId == hospitalId, ct);
        if (invoice is null || !roleAssignmentContext.CanAccessDepartment(BillingPermissions.InvoiceRead, hospitalId, invoice.DepartmentId))
            return BillingResult<IReadOnlyList<PaymentDto>>.Failure("Invoice not found.", 404);

        var payments = await db.BillingPayments.AsNoTracking()
            .Where(x => x.InvoiceId == invoice.Id && x.HospitalId == hospitalId)
            .OrderBy(x => x.PaidAtUtc)
            .ThenBy(x => x.Id)
            .Select(x => new PaymentDto(
                x.Id, x.InvoiceId, x.ReceiptNumber, x.Amount, x.Method, x.Reference, x.PaidAtUtc))
            .ToListAsync(ct);

        return BillingResult<IReadOnlyList<PaymentDto>>.Success(payments);
    }

    public async Task<BillingResult<ReceiptDto>> GetReceiptAsync(
        Guid hospitalId, Guid paymentId, CancellationToken ct)
    {
        var payment = await db.BillingPayments.AsNoTracking()
            .Join(db.BillingInvoices.AsNoTracking(), p => p.InvoiceId, i => i.Id, (p, i) => new { Payment = p, Invoice = i })
            .FirstOrDefaultAsync(x => x.Payment.Id == paymentId && x.Payment.HospitalId == hospitalId, ct);
        if (payment is null || !roleAssignmentContext.CanAccessDepartment(BillingPermissions.InvoiceRead, hospitalId, payment.Invoice.DepartmentId))
            return BillingResult<ReceiptDto>.Failure("Receipt not found.", 404);
        return BillingResult<ReceiptDto>.Success(new(
            payment.Payment.ReceiptNumber, payment.Invoice.InvoiceNumber, hospitalId,
            payment.Invoice.PatientId, payment.Payment.Amount, payment.Payment.Method,
            payment.Payment.Reference, payment.Payment.PaidAtUtc));
    }

    private async Task<(decimal GrossPaid, decimal Refunded, decimal Credited)> LoadInvoiceFinancialTotalsAsync(
        Guid invoiceId, CancellationToken ct)
    {
        var grossPaid = await db.BillingPayments
            .Where(x => x.InvoiceId == invoiceId)
            .SumAsync(x => (decimal?)x.Amount, ct) ?? 0m;
        var refunded = await db.BillingRefundRequests
            .Where(x => x.InvoiceId == invoiceId && x.DocumentType == RefundDocumentTypes.Refund && x.Status == RefundRequestStatuses.Settled)
            .SumAsync(x => (decimal?)x.Amount, ct) ?? 0m;
        var credited = await db.BillingRefundRequests
            .Where(x => x.InvoiceId == invoiceId && x.DocumentType == RefundDocumentTypes.CreditNote && x.Status == RefundRequestStatuses.Settled)
            .SumAsync(x => (decimal?)x.Amount, ct) ?? 0m;
        return (grossPaid, refunded, credited);
    }
}
