using HeapCare.Api.Middleware;
using HeapCare.Api.Security;
using HeapCare.Application.Billing;

namespace HeapCare.Api;

public static class BillingEndpoints
{
    public static IEndpointRouteBuilder MapBillingEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/hospitals/{hospitalId:guid}/billing")
            .WithTags("Billing")
            .WithMetadata(TenantScopedEndpointMetadata.Instance)
            .RequireAuthorization();

        group.MapPost("/service-items", async (Guid hospitalId, BillingServiceItemInput request, IBillingService service, HttpContext httpContext, CancellationToken ct) =>
        {
            var result = await service.CreateServiceItemAsync(hospitalId, request, ct);
            if (result.IsSuccess)
            {
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = result.Value!.Id;
                return Results.Created($"/api/v1/hospitals/{hospitalId:D}/billing/service-items/{result.Value.Id:D}", result.Value);
            }
            return Results.Problem(title: "Billing service creation failed", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("CreateBillingServiceItem").RequireAuthorization(AuthorizationPolicies.BillingCatalogueManage);

        group.MapPut("/service-items/{serviceItemId:guid}", async (Guid hospitalId, Guid serviceItemId, BillingServiceItemInput request, IBillingService service, CancellationToken ct) =>
        {
            var result = await service.UpdateServiceItemAsync(hospitalId, serviceItemId, request, ct);
            return result.IsSuccess ? Results.Ok(result.Value) :
                Results.Problem(title: "Billing service update failed", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("UpdateBillingServiceItem").RequireAuthorization(AuthorizationPolicies.BillingCatalogueManage);

        group.MapGet("/service-items", async (Guid hospitalId, IBillingService service, CancellationToken ct, bool includeInactive = false) =>
        {
            var result = await service.ListServiceItemsAsync(hospitalId, includeInactive, ct);
            return result.IsSuccess ? Results.Ok(result.Value) :
                Results.Problem(title: "Billing service catalogue unavailable", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("ListBillingServiceItems").RequireAuthorization(AuthorizationPolicies.BillingChargeRead);

        group.MapPost("/invoices", async (Guid hospitalId, InvoiceCreateInput request, IBillingService service, CancellationToken ct) =>
        {
            var result = await service.CreateInvoiceAsync(hospitalId, request, ct);
            return result.IsSuccess
                ? Results.Created($"/api/v1/hospitals/{hospitalId:D}/billing/invoices/{result.Value!.Id:D}", result.Value)
                : Results.Problem(title: "Invoice creation failed", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("CreateBillingInvoice").RequireAuthorization(AuthorizationPolicies.BillingInvoiceManage);

        group.MapPost("/ipd-invoices", async (Guid hospitalId, IpdInvoiceCreateInput request, IBillingService service, HttpContext httpContext, CancellationToken ct) =>
        {
            var result = await service.CreateIpdInvoiceAsync(hospitalId, request, ct);
            if (result.IsSuccess)
            {
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = result.Value!.Id;
                return Results.Created($"/api/v1/hospitals/{hospitalId:D}/billing/invoices/{result.Value.Id:D}", result.Value);
            }
            return Results.Problem(title: "IPD invoice creation failed", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("CreateBillingIpdInvoice").RequireAuthorization(AuthorizationPolicies.BillingInvoiceManage);

        group.MapGet("/invoices", async (
            Guid hospitalId, IBillingService service, CancellationToken ct,
            Guid? departmentId = null, string? billingChannel = null, string? status = null,
            DateOnly? fromDate = null, DateOnly? toDate = null, string? timeZoneId = null,
            int page = 1, int pageSize = 25) =>
        {
            var result = await service.ListInvoicesAsync(
                hospitalId, departmentId, billingChannel, status, fromDate, toDate, timeZoneId, page, pageSize, ct);
            return result.IsSuccess ? Results.Ok(result.Value) :
                Results.Problem(title: "Invoices unavailable", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("ListBillingInvoices").RequireAuthorization(AuthorizationPolicies.BillingInvoiceRead);

        group.MapGet("/admissions/{admissionId:guid}/invoices", async (Guid hospitalId, Guid admissionId, IBillingService service, CancellationToken ct) =>
        {
            var result = await service.ListAdmissionInvoicesAsync(hospitalId, admissionId, ct);
            return result.IsSuccess ? Results.Ok(result.Value) :
                Results.Problem(title: "Admission invoices unavailable", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("ListBillingAdmissionInvoices").RequireAuthorization(AuthorizationPolicies.BillingInvoiceRead);

        group.MapPut("/invoices/{invoiceId:guid}/tpa-handoff", async (
            Guid hospitalId, Guid invoiceId, InvoiceTpaHandoffUpdateInput request, IBillingService service, HttpContext httpContext, CancellationToken ct) =>
        {
            var result = await service.UpdateInvoiceTpaHandoffAsync(hospitalId, invoiceId, request, ct);
            if (result.IsSuccess)
            {
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = invoiceId;
                return Results.Ok(result.Value);
            }
            return Results.Problem(title: "TPA handoff update failed", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("UpdateBillingInvoiceTpaHandoff").RequireAuthorization(AuthorizationPolicies.BillingInvoiceManage);

        group.MapGet("/reports/tpa-handoff-summary", async (
            Guid hospitalId, IBillingService service, CancellationToken ct,
            Guid? departmentId = null, string? tpaStatus = null, int page = 1, int pageSize = 25) =>
        {
            var result = await service.ListTpaHandoffSummaryAsync(hospitalId, departmentId, tpaStatus, page, pageSize, ct);
            return result.IsSuccess ? Results.Ok(result.Value) :
                Results.Problem(title: "TPA handoff summary unavailable", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("GetBillingTpaHandoffSummary").RequireAuthorization(AuthorizationPolicies.BillingReconciliationRead);

        group.MapGet("/visits/pending-invoice", async (
            Guid hospitalId, Guid departmentId, DateOnly businessDate, IBillingService service,
            CancellationToken ct, int page = 1, int pageSize = 25) =>
        {
            var result = await service.ListPendingInvoiceVisitsAsync(
                hospitalId, departmentId, businessDate, page, pageSize, ct);
            return result.IsSuccess ? Results.Ok(result.Value) :
                Results.Problem(title: "Pending billing visits unavailable", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("ListPendingBillingVisits").RequireAuthorization(AuthorizationPolicies.BillingInvoiceManage);

        group.MapGet("/visits/{queueEntryId:guid}/invoice", async (Guid hospitalId, Guid queueEntryId, IBillingService service, CancellationToken ct) =>
        {
            var result = await service.GetInvoiceForVisitAsync(hospitalId, queueEntryId, ct);
            return result.IsSuccess ? Results.Ok(result.Value) :
                Results.Problem(title: "Visit invoice not found", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("GetBillingInvoiceForVisit").RequireAuthorization(AuthorizationPolicies.BillingInvoiceRead);

        group.MapGet("/invoices/{invoiceId:guid}", async (Guid hospitalId, Guid invoiceId, IBillingService service, CancellationToken ct) =>
        {
            var result = await service.GetInvoiceAsync(hospitalId, invoiceId, ct);
            return result.IsSuccess ? Results.Ok(result.Value) :
                Results.Problem(title: "Invoice not found", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("GetBillingInvoice").RequireAuthorization(AuthorizationPolicies.BillingInvoiceRead);

        group.MapGet("/invoices/{invoiceId:guid}/patient-identity", async (
            Guid hospitalId, Guid invoiceId, IBillingService service, CancellationToken ct) =>
        {
            var result = await service.GetInvoicePatientIdentityAsync(hospitalId, invoiceId, ct);
            return result.IsSuccess ? Results.Ok(result.Value) :
                Results.Problem(title: "Invoice patient identity not found", detail: result.Error, statusCode: result.StatusCode);
        })
        .WithName("GetBillingInvoicePatientIdentity")
        .RequireAuthorization(AuthorizationPolicies.BillingInvoiceRead)
        .RequireAuthorization(AuthorizationPolicies.BillingPatientIdentityRead);

        group.MapGet("/patients/{patientId:guid}/identity", async (
            Guid hospitalId, Guid patientId, IBillingService service, CancellationToken ct) =>
        {
            var result = await service.GetPatientBillingIdentityAsync(hospitalId, patientId, ct);
            return result.IsSuccess ? Results.Ok(result.Value) :
                Results.Problem(title: "Patient billing identity not found", detail: result.Error, statusCode: result.StatusCode);
        })
        .WithName("GetBillingPatientIdentity")
        .RequireAuthorization(AuthorizationPolicies.BillingInvoiceRead)
        .RequireAuthorization(AuthorizationPolicies.BillingPatientIdentityRead);

        group.MapPost("/patient-ledger/search", async (
            Guid hospitalId, BillingPatientLedgerSearchInput request, IBillingService service, CancellationToken ct) =>
        {
            var result = await service.SearchPatientLedgerAsync(hospitalId, request, ct);
            return result.IsSuccess ? Results.Ok(result.Value) :
                Results.Problem(title: "Patient billing ledger unavailable", detail: result.Error, statusCode: result.StatusCode);
        })
        .WithName("SearchBillingPatientLedger")
        .RequireAuthorization(AuthorizationPolicies.BillingInvoiceRead)
        .RequireAuthorization(AuthorizationPolicies.BillingPatientIdentityRead);

        // OPD & IPD Charge Capture
        group.MapPost("/charges", async (
            Guid hospitalId, PatientBillingChargeCreateInput request, IBillingService service, HttpContext httpContext, CancellationToken ct) =>
        {
            var result = await service.CaptureChargeAsync(hospitalId, request, ct);
            if (result.IsSuccess)
            {
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = result.Value!.Id;
                return Results.Created($"/api/v1/hospitals/{hospitalId:D}/billing/charges/{result.Value.Id:D}", result.Value);
            }
            return Results.Problem(title: "Charge capture failed", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("CaptureBillingCharge").RequireAuthorization(AuthorizationPolicies.BillingChargeManage);

        group.MapGet("/charges", async (
            Guid hospitalId, IBillingService service, CancellationToken ct,
            Guid? departmentId = null, Guid? patientId = null, string? encounterType = null,
            Guid? queueEntryId = null, Guid? admissionId = null, string? status = null,
            int page = 1, int pageSize = 25) =>
        {
            var result = await service.ListChargesAsync(
                hospitalId, departmentId, patientId, encounterType, queueEntryId, admissionId, status, page, pageSize, ct);
            return result.IsSuccess ? Results.Ok(result.Value) :
                Results.Problem(title: "Billing charges unavailable", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("ListBillingCharges").RequireAuthorization(AuthorizationPolicies.BillingChargeRead);

        group.MapPost("/charges/{chargeId:guid}/void", async (
            Guid hospitalId, Guid chargeId, PatientBillingChargeVoidInput request, IBillingService service, HttpContext httpContext, CancellationToken ct) =>
        {
            var result = await service.VoidChargeAsync(hospitalId, chargeId, request, ct);
            if (result.IsSuccess)
            {
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = chargeId;
                return Results.Ok(result.Value);
            }
            return Results.Problem(title: "Charge void failed", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("VoidBillingCharge").RequireAuthorization(AuthorizationPolicies.BillingChargeManage);

        group.MapPost("/charges/post-to-invoice", async (
            Guid hospitalId, PostChargesToInvoiceInput request, IBillingService service, HttpContext httpContext, CancellationToken ct) =>
        {
            var result = await service.PostChargesToInvoiceAsync(hospitalId, request, ct);
            if (result.IsSuccess)
            {
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = result.Value!.Id;
                return Results.Created($"/api/v1/hospitals/{hospitalId:D}/billing/invoices/{result.Value.Id:D}", result.Value);
            }
            return Results.Problem(title: "Charge posting failed", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("PostBillingChargesToInvoice").RequireAuthorization(AuthorizationPolicies.BillingChargeManage);

        // Patient Advance Deposits
        group.MapGet("/patients/{patientId:guid}/deposit", async (
            Guid hospitalId, Guid patientId, IBillingService service, CancellationToken ct) =>
        {
            var result = await service.GetPatientDepositAsync(hospitalId, patientId, ct);
            return result.IsSuccess ? Results.Ok(result.Value) :
                Results.Problem(title: "Patient deposit unavailable", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("GetPatientBillingDeposit").RequireAuthorization(AuthorizationPolicies.BillingDepositRead);

        group.MapPost("/patients/{patientId:guid}/deposit/collect", async (
            Guid hospitalId, Guid patientId, DepositCollectInput request, IBillingService service, HttpContext httpContext, CancellationToken ct) =>
        {
            var result = await service.CollectPatientDepositAsync(hospitalId, patientId, request, ct);
            if (result.IsSuccess)
            {
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = result.Value!.Id;
                return Results.Created($"/api/v1/hospitals/{hospitalId:D}/billing/patients/{patientId:D}/deposit", result.Value);
            }
            return Results.Problem(title: "Deposit collection failed", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("CollectPatientBillingDeposit").RequireAuthorization(AuthorizationPolicies.BillingDepositManage);

        group.MapPost("/patients/{patientId:guid}/deposit/allocate", async (
            Guid hospitalId, Guid patientId, DepositAllocateInput request, IBillingService service, HttpContext httpContext, CancellationToken ct) =>
        {
            var result = await service.AllocatePatientDepositToInvoiceAsync(hospitalId, patientId, request, ct);
            if (result.IsSuccess)
            {
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = result.Value!.Id;
                return Results.Created($"/api/v1/hospitals/{hospitalId:D}/billing/patients/{patientId:D}/deposit", result.Value);
            }
            return Results.Problem(title: "Deposit allocation failed", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("AllocatePatientBillingDeposit").RequireAuthorization(AuthorizationPolicies.BillingDepositManage);

        group.MapPost("/patients/{patientId:guid}/deposit/refund", async (
            Guid hospitalId, Guid patientId, DepositRefundInput request, IBillingService service, HttpContext httpContext, CancellationToken ct) =>
        {
            var result = await service.RefundPatientDepositAsync(hospitalId, patientId, request, ct);
            if (result.IsSuccess)
            {
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = result.Value!.Id;
                return Results.Created($"/api/v1/hospitals/{hospitalId:D}/billing/patients/{patientId:D}/deposit", result.Value);
            }
            return Results.Problem(title: "Deposit refund failed", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("RefundPatientBillingDeposit").RequireAuthorization(AuthorizationPolicies.BillingDepositManage);

        // Payments & Multi-Invoice Allocation
        group.MapGet("/invoices/{invoiceId:guid}/payments", async (
            Guid hospitalId, Guid invoiceId, IBillingService service, CancellationToken ct) =>
        {
            var result = await service.ListPaymentsAsync(hospitalId, invoiceId, ct);
            return result.IsSuccess ? Results.Ok(result.Value) :
                Results.Problem(title: "Invoice payment history not found", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("ListBillingInvoicePayments").RequireAuthorization(AuthorizationPolicies.BillingInvoiceRead);

        group.MapPost("/invoices/{invoiceId:guid}/payments", async (Guid hospitalId, Guid invoiceId, PaymentCreateInput request, IBillingService service, CancellationToken ct) =>
        {
            var result = await service.RecordPaymentAsync(hospitalId, invoiceId, request, ct);
            return result.IsSuccess
                ? Results.Created($"/api/v1/hospitals/{hospitalId:D}/billing/payments/{result.Value!.Id:D}/receipt", result.Value)
                : Results.Problem(title: "Payment recording failed", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("RecordBillingPayment").RequireAuthorization(AuthorizationPolicies.BillingPaymentManage);

        group.MapPost("/payments/allocate", async (
            Guid hospitalId, MultiInvoicePaymentCreateInput request, IBillingService service, HttpContext httpContext, CancellationToken ct) =>
        {
            var result = await service.RecordMultiInvoicePaymentAsync(hospitalId, request, ct);
            if (result.IsSuccess)
            {
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = result.Value!.BatchId;
                return Results.Created($"/api/v1/hospitals/{hospitalId:D}/billing/payment-batches/{result.Value.BatchId:D}", result.Value);
            }
            return Results.Problem(title: "Multi-invoice payment allocation failed", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("RecordBillingMultiInvoicePayment").RequireAuthorization(AuthorizationPolicies.BillingPaymentManage);

        group.MapGet("/payment-batches/{batchId:guid}", async (
            Guid hospitalId, Guid batchId, IBillingService service, CancellationToken ct) =>
        {
            var result = await service.GetPaymentBatchAsync(hospitalId, batchId, ct);
            return result.IsSuccess ? Results.Ok(result.Value) :
                Results.Problem(title: "Payment batch not found", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("GetBillingPaymentBatch").RequireAuthorization(AuthorizationPolicies.BillingInvoiceRead);

        group.MapGet("/payments/{paymentId:guid}/receipt", async (Guid hospitalId, Guid paymentId, IBillingService service, CancellationToken ct) =>
        {
            var result = await service.GetReceiptAsync(hospitalId, paymentId, ct);
            return result.IsSuccess ? Results.Ok(result.Value) :
                Results.Problem(title: "Receipt not found", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("GetBillingReceipt").RequireAuthorization(AuthorizationPolicies.BillingInvoiceRead);

        // Refunds & Credit Notes (Maker-Checker)
        group.MapPost("/invoices/{invoiceId:guid}/refund-requests", async (
            Guid hospitalId, Guid invoiceId, RefundRequestCreateInput request, IBillingService service, HttpContext httpContext, CancellationToken ct) =>
        {
            var result = await service.RequestRefundOrCreditNoteAsync(hospitalId, invoiceId, request, ct);
            if (result.IsSuccess)
            {
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = result.Value!.Id;
                return Results.Created($"/api/v1/hospitals/{hospitalId:D}/billing/refund-requests/{result.Value.Id:D}", result.Value);
            }
            return Results.Problem(title: "Refund request failed", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("RequestBillingRefund").RequireAuthorization(AuthorizationPolicies.BillingRefundRequest);

        group.MapGet("/refund-requests", async (
            Guid hospitalId, IBillingService service, CancellationToken ct,
            Guid? departmentId = null, Guid? invoiceId = null, string? status = null, string? documentType = null,
            int page = 1, int pageSize = 25) =>
        {
            var result = await service.ListRefundRequestsAsync(
                hospitalId, departmentId, invoiceId, status, documentType, page, pageSize, ct);
            return result.IsSuccess ? Results.Ok(result.Value) :
                Results.Problem(title: "Refund requests unavailable", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("ListBillingRefundRequests").RequireAuthorization(AuthorizationPolicies.BillingRefundRead);

        group.MapPost("/refund-requests/{requestId:guid}/review", async (
            Guid hospitalId, Guid requestId, RefundRequestReviewInput request, IBillingService service, HttpContext httpContext, CancellationToken ct) =>
        {
            var result = await service.ReviewRefundRequestAsync(hospitalId, requestId, request, ct);
            if (result.IsSuccess)
            {
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = requestId;
                return Results.Ok(result.Value);
            }
            return Results.Problem(title: "Refund review failed", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("ReviewBillingRefundRequest").RequireAuthorization(AuthorizationPolicies.BillingRefundApprove);

        group.MapPost("/refund-requests/{requestId:guid}/settle", async (
            Guid hospitalId, Guid requestId, RefundRequestSettleInput request, IBillingService service, HttpContext httpContext, CancellationToken ct) =>
        {
            var result = await service.SettleRefundRequestAsync(hospitalId, requestId, request, ct);
            if (result.IsSuccess)
            {
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = requestId;
                return Results.Ok(result.Value);
            }
            return Results.Problem(title: "Refund settlement failed", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("SettleBillingRefundRequest").RequireAuthorization(AuthorizationPolicies.BillingRefundApprove);

        // Shift Reconciliation & Reports
        group.MapPost("/reconciliations", async (
            Guid hospitalId, ReconciliationBatchOpenInput request, IBillingService service, HttpContext httpContext, CancellationToken ct) =>
        {
            var result = await service.OpenReconciliationBatchAsync(hospitalId, request, ct);
            if (result.IsSuccess)
            {
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = result.Value!.Id;
                return Results.Created($"/api/v1/hospitals/{hospitalId:D}/billing/reconciliations/{result.Value.Id:D}", result.Value);
            }
            return Results.Problem(title: "Reconciliation batch creation failed", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("OpenBillingReconciliationBatch").RequireAuthorization(AuthorizationPolicies.BillingReconciliationManage);

        group.MapGet("/reconciliations", async (
            Guid hospitalId, IBillingService service, CancellationToken ct,
            DateOnly? businessDate = null, string? status = null, int page = 1, int pageSize = 25) =>
        {
            var result = await service.ListReconciliationBatchesAsync(hospitalId, businessDate, status, page, pageSize, ct);
            return result.IsSuccess ? Results.Ok(result.Value) :
                Results.Problem(title: "Reconciliation batches unavailable", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("ListBillingReconciliationBatches").RequireAuthorization(AuthorizationPolicies.BillingReconciliationRead);

        group.MapGet("/reconciliations/{batchId:guid}", async (
            Guid hospitalId, Guid batchId, IBillingService service, CancellationToken ct) =>
        {
            var result = await service.GetReconciliationBatchAsync(hospitalId, batchId, ct);
            return result.IsSuccess ? Results.Ok(result.Value) :
                Results.Problem(title: "Reconciliation batch not found", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("GetBillingReconciliationBatch").RequireAuthorization(AuthorizationPolicies.BillingReconciliationRead);

        group.MapPost("/reconciliations/{batchId:guid}/submit", async (
            Guid hospitalId, Guid batchId, ReconciliationBatchSubmitInput request, IBillingService service, HttpContext httpContext, CancellationToken ct) =>
        {
            var result = await service.SubmitReconciliationBatchAsync(hospitalId, batchId, request, ct);
            if (result.IsSuccess)
            {
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = batchId;
                return Results.Ok(result.Value);
            }
            return Results.Problem(title: "Reconciliation submission failed", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("SubmitBillingReconciliationBatch").RequireAuthorization(AuthorizationPolicies.BillingReconciliationManage);

        group.MapPost("/reconciliations/{batchId:guid}/review", async (
            Guid hospitalId, Guid batchId, ReconciliationBatchReviewInput request, IBillingService service, HttpContext httpContext, CancellationToken ct) =>
        {
            var result = await service.ReviewReconciliationBatchAsync(hospitalId, batchId, request, ct);
            if (result.IsSuccess)
            {
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = batchId;
                return Results.Ok(result.Value);
            }
            return Results.Problem(title: "Reconciliation review failed", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("ReviewBillingReconciliationBatch").RequireAuthorization(AuthorizationPolicies.BillingReconciliationManage);

        group.MapGet("/reports/daily-collection", async (Guid hospitalId, DateOnly businessDate, string timeZoneId, IBillingService service, CancellationToken ct) =>
        {
            var result = await service.GetDailyCollectionAsync(hospitalId, businessDate, timeZoneId, ct);
            return result.IsSuccess ? Results.Ok(result.Value) :
                Results.Problem(title: "Daily collection report unavailable", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("GetDailyBillingCollection").RequireAuthorization(AuthorizationPolicies.BillingReportRead);

        group.MapGet("/reports/department-summary", async (
            Guid hospitalId, DateOnly fromDate, DateOnly toDate, string timeZoneId, IBillingService service, CancellationToken ct) =>
        {
            var result = await service.GetDepartmentRevenueSummaryAsync(hospitalId, fromDate, toDate, timeZoneId, ct);
            return result.IsSuccess ? Results.Ok(result.Value) :
                Results.Problem(title: "Department revenue summary unavailable", detail: result.Error, statusCode: result.StatusCode);
        }).WithName("GetBillingDepartmentRevenueSummary").RequireAuthorization(AuthorizationPolicies.BillingReconciliationRead);

        return endpoints;
    }
}
