namespace HeapCare.Application.Procurement;

public static class ProcurementQuotationPermissions
{
    public const string Read = "procurement.quotation.read";
    public const string Manage = "procurement.quotation.manage";
}

public static class PurchaseOrderPermissions
{
    public const string Read = "procurement.purchase_order.read";
    public const string Manage = "procurement.purchase_order.manage";
    public const string Approve = "procurement.purchase_order.approve";
}

public static class GoodsReceiptPermissions
{
    public const string Read = "procurement.grn.read";
    public const string Manage = "procurement.grn.manage";
}

public static class InventoryPermissions
{
    public const string Read = "inventory.stock.read";
    public const string Manage = "inventory.stock.manage";
}

public static class PurchaseOrderStatuses
{
    public const string Draft = "Draft";
    public const string PendingApproval = "PendingApproval";
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";
    public const string PartiallyReceived = "PartiallyReceived";
    public const string Received = "Received";
    public const string Cancelled = "Cancelled";
}

public static class GoodsReceiptInspectionStatuses
{
    public const string Passed = "Passed";
    public const string PartialAccept = "PartialAccept";
    public const string Rejected = "Rejected";
}

public static class StoreStockMovementTypes
{
    public const string GrnReceipt = "GrnReceipt";
    public const string TransferOut = "TransferOut";
    public const string TransferIn = "TransferIn";
    public const string StockAdjustment = "StockAdjustment";
    public const string VendorReturn = "VendorReturn";
    public const string WastageWriteOff = "WastageWriteOff";
}

public static class InventoryWriteOffTypes
{
    public const string Expiry = "Expiry";
    public const string Wastage = "Wastage";
    public const string Damage = "Damage";
}

public static class ProcurementWorkflowEntityTypes
{
    public const string Requisition = "Requisition";
    public const string Quotation = "Quotation";
    public const string PurchaseOrder = "PurchaseOrder";
    public const string GoodsReceipt = "GoodsReceipt";
}

public sealed record ProcurementResult<T>(T? Value, string? Error, int StatusCode)
{
    public bool IsSuccess => Error is null;
    public static ProcurementResult<T> Success(T value) => new(value, null, 200);
    public static ProcurementResult<T> Created(T value) => new(value, null, 201);
    public static ProcurementResult<T> Failure(string error, int statusCode) => new(default, error, statusCode);
}

public sealed record ProcurementPage<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount)
{
    public int TotalPages => TotalCount == 0 ? 0 : (int)Math.Ceiling((double)TotalCount / PageSize);
}

// --- Vendor Quotations & Comparison ---

public sealed record ProcurementQuotationLineInput(
    Guid? RequisitionLineId,
    string? ItemCode,
    string? Description,
    decimal Quantity,
    string? Unit,
    decimal UnitRate,
    decimal TaxPercent);

public sealed record ProcurementQuotationCreateInput(
    Guid RequisitionId,
    Guid VendorId,
    string? VendorQuoteReference,
    DateOnly ValidUntilDate,
    int DeliveryLeadDays,
    string? Notes,
    IReadOnlyList<ProcurementQuotationLineInput> Lines);

public sealed record ProcurementQuotationSelectInput(string? Justification);

public sealed record ProcurementQuotationLineDto(
    Guid Id,
    Guid? RequisitionLineId,
    string? ItemCode,
    string Description,
    decimal Quantity,
    string Unit,
    decimal UnitRate,
    decimal TaxPercent,
    decimal LineSubtotal,
    decimal LineTaxAmount,
    decimal LineTotal,
    int SortOrder);

public sealed record ProcurementQuotationDto(
    Guid Id,
    Guid HospitalId,
    Guid RequisitionId,
    string RequisitionNumber,
    Guid VendorId,
    string VendorCode,
    string VendorName,
    string QuotationNumber,
    string? VendorQuoteReference,
    DateOnly ValidUntilDate,
    int DeliveryLeadDays,
    string CurrencyCode,
    decimal SubtotalAmount,
    decimal TaxAmount,
    decimal TotalAmount,
    bool IsSelected,
    string? SelectionJustification,
    string? Notes,
    string RecordedByIssuer,
    string RecordedBySubject,
    string? SelectedByIssuer,
    string? SelectedBySubject,
    DateTimeOffset? SelectedAtUtc,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    IReadOnlyList<ProcurementQuotationLineDto> Lines);

public sealed record ProcurementQuotationComparisonDto(
    Guid HospitalId,
    Guid RequisitionId,
    string RequisitionNumber,
    string RequisitionTitle,
    string RequisitionStatus,
    Guid? SelectedQuotationId,
    Guid? LowestTotalQuotationId,
    Guid? FastestDeliveryQuotationId,
    IReadOnlyList<ProcurementQuotationDto> Quotations);

public interface IProcurementQuotationService
{
    Task<ProcurementResult<ProcurementQuotationDto>> CreateAsync(
        Guid hospitalId, ProcurementQuotationCreateInput input, ProcurementActor actor, CancellationToken cancellationToken);
    Task<ProcurementResult<ProcurementPage<ProcurementQuotationDto>>> ListAsync(
        Guid hospitalId, Guid? requisitionId, Guid? vendorId, int page, int pageSize, CancellationToken cancellationToken);
    Task<ProcurementResult<ProcurementQuotationDto>> GetAsync(
        Guid hospitalId, Guid quotationId, CancellationToken cancellationToken);
    Task<ProcurementResult<ProcurementQuotationComparisonDto>> CompareForRequisitionAsync(
        Guid hospitalId, Guid requisitionId, CancellationToken cancellationToken);
    Task<ProcurementResult<ProcurementQuotationDto>> SelectWinnerAsync(
        Guid hospitalId, Guid quotationId, ProcurementQuotationSelectInput input, ProcurementActor actor, CancellationToken cancellationToken);
}

// --- Purchase Orders & Maker-Checker ---

public sealed record PurchaseOrderLineInput(
    string? ItemCode,
    string? Description,
    string? Unit,
    decimal OrderedQuantity,
    decimal UnitPrice,
    decimal TaxPercent);

public sealed record PurchaseOrderCreateInput(
    Guid VendorId,
    Guid? RequisitionId,
    Guid? QuotationId,
    DateOnly? ExpectedDeliveryDate,
    string? Notes,
    IReadOnlyList<PurchaseOrderLineInput>? Lines);

public sealed record PurchaseOrderDecisionInput(string? Reason = null, string? Notes = null);
public sealed record PurchaseOrderCancelInput(string? Reason);

public sealed record PurchaseOrderLineDto(
    Guid Id,
    string ItemCode,
    string Description,
    string Unit,
    decimal OrderedQuantity,
    decimal ReceivedQuantity,
    decimal AcceptedQuantity,
    decimal RejectedQuantity,
    decimal RemainingQuantity,
    decimal UnitPrice,
    decimal TaxPercent,
    decimal LineSubtotal,
    decimal LineTaxAmount,
    decimal LineTotal,
    int SortOrder);

public sealed record PurchaseOrderDto(
    Guid Id,
    Guid HospitalId,
    string PurchaseOrderNumber,
    Guid VendorId,
    string VendorCode,
    string VendorName,
    Guid? RequisitionId,
    Guid? QuotationId,
    string Status,
    DateOnly? ExpectedDeliveryDate,
    string CurrencyCode,
    decimal SubtotalAmount,
    decimal TaxAmount,
    decimal TotalAmount,
    string? Notes,
    string CreatedByIssuer,
    string CreatedBySubject,
    string? SubmittedByIssuer,
    string? SubmittedBySubject,
    DateTimeOffset? SubmittedAtUtc,
    string? DecidedByIssuer,
    string? DecidedBySubject,
    DateTimeOffset? DecidedAtUtc,
    string? DecisionReason,
    string? CancelReason,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    IReadOnlyList<PurchaseOrderLineDto> Lines);

public interface IPurchaseOrderService
{
    Task<ProcurementResult<PurchaseOrderDto>> CreateAsync(
        Guid hospitalId, PurchaseOrderCreateInput input, ProcurementActor actor, CancellationToken cancellationToken);
    Task<ProcurementResult<ProcurementPage<PurchaseOrderDto>>> ListAsync(
        Guid hospitalId, string? status, Guid? vendorId, int page, int pageSize, CancellationToken cancellationToken);
    Task<ProcurementResult<PurchaseOrderDto>> GetAsync(
        Guid hospitalId, Guid purchaseOrderId, CancellationToken cancellationToken);
    Task<ProcurementResult<PurchaseOrderDto>> SubmitAsync(
        Guid hospitalId, Guid purchaseOrderId, ProcurementActor actor, CancellationToken cancellationToken);
    Task<ProcurementResult<PurchaseOrderDto>> ApproveAsync(
        Guid hospitalId, Guid purchaseOrderId, PurchaseOrderDecisionInput? input, ProcurementActor actor, CancellationToken cancellationToken);
    Task<ProcurementResult<PurchaseOrderDto>> RejectAsync(
        Guid hospitalId, Guid purchaseOrderId, PurchaseOrderDecisionInput? input, ProcurementActor actor, CancellationToken cancellationToken);
    Task<ProcurementResult<PurchaseOrderDto>> CancelAsync(
        Guid hospitalId, Guid purchaseOrderId, PurchaseOrderCancelInput input, ProcurementActor actor, CancellationToken cancellationToken);
}

// --- Goods Receipt Note (GRN), Inspection & Batch/Serial/Expiry ---

public sealed record GoodsReceiptLineInput(
    Guid PurchaseOrderLineId,
    decimal ReceivedQuantity,
    decimal AcceptedQuantity,
    decimal RejectedQuantity,
    string? RejectionReason,
    string? BatchNumber,
    string? SerialNumber,
    DateOnly? ExpiryDate);

public sealed record GoodsReceiptCreateInput(
    Guid PurchaseOrderId,
    string? TargetStoreCode,
    Guid? TargetDepartmentId,
    string? SupplierInvoiceOrChallanNumber,
    string? InspectionStatus,
    string? InspectionNotes,
    string? IdempotencyKey,
    IReadOnlyList<GoodsReceiptLineInput> Lines);

public sealed record GoodsReceiptLineDto(
    Guid Id,
    Guid PurchaseOrderLineId,
    string ItemCode,
    string Description,
    string Unit,
    decimal UnitPrice,
    decimal ReceivedQuantity,
    decimal AcceptedQuantity,
    decimal RejectedQuantity,
    string? RejectionReason,
    string? BatchNumber,
    string? SerialNumber,
    DateOnly? ExpiryDate,
    int SortOrder);

public sealed record GoodsReceiptDto(
    Guid Id,
    Guid HospitalId,
    string GrnNumber,
    Guid PurchaseOrderId,
    string PurchaseOrderNumber,
    Guid VendorId,
    string VendorCode,
    string VendorName,
    string TargetStoreCode,
    Guid? TargetDepartmentId,
    string SupplierInvoiceOrChallanNumber,
    string InspectionStatus,
    string? InspectionNotes,
    string? IdempotencyKey,
    DateTimeOffset ReceivedAtUtc,
    string ReceivedByIssuer,
    string ReceivedBySubject,
    DateTimeOffset CreatedAtUtc,
    IReadOnlyList<GoodsReceiptLineDto> Lines);

public interface IGoodsReceiptService
{
    Task<ProcurementResult<GoodsReceiptDto>> CreateAsync(
        Guid hospitalId, GoodsReceiptCreateInput input, string? headerIdempotencyKey, ProcurementActor actor, CancellationToken cancellationToken);
    Task<ProcurementResult<ProcurementPage<GoodsReceiptDto>>> ListAsync(
        Guid hospitalId, Guid? purchaseOrderId, int page, int pageSize, CancellationToken cancellationToken);
    Task<ProcurementResult<GoodsReceiptDto>> GetAsync(
        Guid hospitalId, Guid goodsReceiptId, CancellationToken cancellationToken);
}

// --- Store Inventory Lots, Transfers, Adjustments, Return/Wastage, Ledger & Valuation ---

public sealed record InventoryStockLotDto(
    Guid Id,
    Guid HospitalId,
    string StoreCode,
    Guid? DepartmentId,
    string ItemCode,
    string Description,
    string Unit,
    string? BatchNumber,
    string? SerialNumber,
    DateOnly? ExpiryDate,
    decimal QuantityOnHand,
    decimal UnitCost,
    decimal TotalCost,
    DateTimeOffset UpdatedAtUtc);

public sealed record StoreStockMovementDto(
    Guid Id,
    Guid HospitalId,
    Guid StockLotId,
    string StoreCode,
    Guid? DepartmentId,
    string ItemCode,
    string Description,
    string Unit,
    string? BatchNumber,
    string? SerialNumber,
    DateOnly? ExpiryDate,
    string MovementType,
    decimal QuantityDelta,
    decimal BalanceAfter,
    decimal UnitCost,
    decimal TotalCostDelta,
    string? Reason,
    string ReferenceType,
    Guid ReferenceId,
    Guid? VendorId,
    string? IdempotencyKey,
    DateTimeOffset OccurredAtUtc,
    string ActorIssuer,
    string ActorSubject);

public sealed record InventoryTransferInput(
    Guid SourceLotId,
    string? TargetStoreCode,
    Guid? TargetDepartmentId,
    decimal Quantity,
    string? Reason,
    string? IdempotencyKey = null);

public sealed record InventoryTransferResultDto(
    Guid TransferReferenceId,
    InventoryStockLotDto SourceLot,
    InventoryStockLotDto TargetLot,
    StoreStockMovementDto TransferOutMovement,
    StoreStockMovementDto TransferInMovement);

public sealed record InventoryAdjustmentInput(
    Guid? StockLotId,
    string? StoreCode,
    Guid? DepartmentId,
    string? ItemCode,
    string? Description,
    string? Unit,
    string? BatchNumber,
    string? SerialNumber,
    DateOnly? ExpiryDate,
    decimal? UnitCost,
    decimal QuantityDelta,
    string? Reason,
    string? IdempotencyKey = null);

public sealed record InventoryVendorReturnInput(
    Guid StockLotId,
    Guid VendorId,
    decimal Quantity,
    string? Reason,
    string? IdempotencyKey = null);

public sealed record InventoryWriteOffInput(
    Guid StockLotId,
    decimal Quantity,
    string? WriteOffType,
    string? Reason,
    string? IdempotencyKey = null);

public sealed record InventoryItemValuationDto(
    string ItemCode,
    string Description,
    string Unit,
    decimal QuantityOnHand,
    decimal WeightedAverageUnitCost,
    decimal TotalValue,
    int LotCount,
    int ExpiringOrExpiredLotCount);

public sealed record InventoryStoreValuationDto(
    string StoreCode,
    Guid? DepartmentId,
    decimal QuantityOnHand,
    decimal TotalValue,
    int LotCount);

public sealed record InventoryMovementTypeSummaryDto(
    string MovementType,
    decimal TotalQuantityDelta,
    decimal TotalCostDelta,
    int MovementCount);

public sealed record InventoryValuationSummaryDto(
    Guid HospitalId,
    DateOnly AsOfDate,
    decimal TotalQuantityOnHand,
    decimal TotalValuationAmount,
    decimal LedgerQuantitySum,
    decimal LedgerValuationSum,
    decimal QuantityVariance,
    decimal ValuationVariance,
    bool IsReconciled,
    IReadOnlyList<InventoryItemValuationDto> ByItem,
    IReadOnlyList<InventoryStoreValuationDto> ByStore,
    IReadOnlyList<InventoryMovementTypeSummaryDto> MovementSummary);

public interface IStoreInventoryService
{
    Task<ProcurementResult<ProcurementPage<InventoryStockLotDto>>> ListLotsAsync(
        Guid hospitalId, string? storeCode, Guid? departmentId, string? itemCode, bool includeZero, DateOnly? expiringBefore,
        int page, int pageSize, CancellationToken cancellationToken);
    Task<ProcurementResult<ProcurementPage<StoreStockMovementDto>>> ListMovementsAsync(
        Guid hospitalId, string? storeCode, Guid? departmentId, string? itemCode, string? movementType, Guid? stockLotId,
        int page, int pageSize, CancellationToken cancellationToken);
    Task<ProcurementResult<InventoryTransferResultDto>> TransferAsync(
        Guid hospitalId, InventoryTransferInput input, string? headerIdempotencyKey, ProcurementActor actor, CancellationToken cancellationToken);
    Task<ProcurementResult<StoreStockMovementDto>> AdjustAsync(
        Guid hospitalId, InventoryAdjustmentInput input, string? headerIdempotencyKey, ProcurementActor actor, CancellationToken cancellationToken);
    Task<ProcurementResult<StoreStockMovementDto>> ReturnToVendorAsync(
        Guid hospitalId, InventoryVendorReturnInput input, string? headerIdempotencyKey, ProcurementActor actor, CancellationToken cancellationToken);
    Task<ProcurementResult<StoreStockMovementDto>> WriteOffAsync(
        Guid hospitalId, InventoryWriteOffInput input, string? headerIdempotencyKey, ProcurementActor actor, CancellationToken cancellationToken);
    Task<ProcurementResult<InventoryValuationSummaryDto>> GetValuationSummaryAsync(
        Guid hospitalId, string? storeCode, Guid? departmentId, string? itemCode, CancellationToken cancellationToken);
}

// --- Workflow Audit Trail ---

public sealed record ProcurementWorkflowAuditDto(
    Guid Id,
    Guid HospitalId,
    string EntityType,
    Guid EntityId,
    string Action,
    string? PreviousStatus,
    string NewStatus,
    string? Notes,
    string ActorIssuer,
    string ActorSubject,
    DateTimeOffset OccurredAtUtc);

public interface IProcurementAuditService
{
    Task<ProcurementResult<ProcurementPage<ProcurementWorkflowAuditDto>>> ListAsync(
        Guid hospitalId, string? entityType, Guid? entityId, int page, int pageSize, CancellationToken cancellationToken);
}
