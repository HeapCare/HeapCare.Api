namespace HeapCare.Infrastructure.Persistence;

public sealed class ProcurementQuotation : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Hospital Hospital { get; set; } = null!;
    public Guid RequisitionId { get; set; }
    public ProcurementRequisition Requisition { get; set; } = null!;
    public Guid VendorId { get; set; }
    public HospitalVendor Vendor { get; set; } = null!;
    public string QuotationNumber { get; set; } = string.Empty;
    public string? VendorQuoteReference { get; set; }
    public DateOnly ValidUntilDate { get; set; }
    public int DeliveryLeadDays { get; set; }
    public string CurrencyCode { get; set; } = "INR";
    public decimal SubtotalAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public bool IsSelected { get; set; }
    public string? SelectionJustification { get; set; }
    public string? Notes { get; set; }
    public string RecordedByIssuer { get; set; } = string.Empty;
    public string RecordedBySubject { get; set; } = string.Empty;
    public string? SelectedByIssuer { get; set; }
    public string? SelectedBySubject { get; set; }
    public DateTimeOffset? SelectedAtUtc { get; set; }
    public ICollection<ProcurementQuotationLine> Lines { get; set; } = [];
}

public sealed class ProcurementQuotationLine : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid ProcurementQuotationId { get; set; }
    public ProcurementQuotation ProcurementQuotation { get; set; } = null!;
    public Guid? RequisitionLineId { get; set; }
    public string? ItemCode { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public string Unit { get; set; } = string.Empty;
    public decimal UnitRate { get; set; }
    public decimal TaxPercent { get; set; }
    public decimal LineSubtotal { get; set; }
    public decimal LineTaxAmount { get; set; }
    public decimal LineTotal { get; set; }
    public int SortOrder { get; set; }
}

public sealed class PurchaseOrder : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Hospital Hospital { get; set; } = null!;
    public string PurchaseOrderNumber { get; set; } = string.Empty;
    public Guid VendorId { get; set; }
    public HospitalVendor Vendor { get; set; } = null!;
    public Guid? RequisitionId { get; set; }
    public ProcurementRequisition? Requisition { get; set; }
    public Guid? QuotationId { get; set; }
    public ProcurementQuotation? Quotation { get; set; }
    public string Status { get; set; } = "Draft";
    public DateOnly? ExpectedDeliveryDate { get; set; }
    public string CurrencyCode { get; set; } = "INR";
    public decimal SubtotalAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public string? Notes { get; set; }
    public string CreatedByIssuer { get; set; } = string.Empty;
    public string CreatedBySubject { get; set; } = string.Empty;
    public string? SubmittedByIssuer { get; set; }
    public string? SubmittedBySubject { get; set; }
    public DateTimeOffset? SubmittedAtUtc { get; set; }
    public string? DecidedByIssuer { get; set; }
    public string? DecidedBySubject { get; set; }
    public DateTimeOffset? DecidedAtUtc { get; set; }
    public string? DecisionReason { get; set; }
    public string? CancelledByIssuer { get; set; }
    public string? CancelledBySubject { get; set; }
    public DateTimeOffset? CancelledAtUtc { get; set; }
    public string? CancelReason { get; set; }
    public ICollection<PurchaseOrderLine> Lines { get; set; } = [];
}

public sealed class PurchaseOrderLine : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid PurchaseOrderId { get; set; }
    public PurchaseOrder PurchaseOrder { get; set; } = null!;
    public string ItemCode { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;
    public decimal OrderedQuantity { get; set; }
    public decimal ReceivedQuantity { get; set; }
    public decimal AcceptedQuantity { get; set; }
    public decimal RejectedQuantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal TaxPercent { get; set; }
    public decimal LineSubtotal { get; set; }
    public decimal LineTaxAmount { get; set; }
    public decimal LineTotal { get; set; }
    public int SortOrder { get; set; }
}

public sealed class GoodsReceipt : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Hospital Hospital { get; set; } = null!;
    public string GrnNumber { get; set; } = string.Empty;
    public Guid PurchaseOrderId { get; set; }
    public PurchaseOrder PurchaseOrder { get; set; } = null!;
    public Guid VendorId { get; set; }
    public HospitalVendor Vendor { get; set; } = null!;
    public string TargetStoreCode { get; set; } = string.Empty;
    public Guid? TargetDepartmentId { get; set; }
    public string SupplierInvoiceOrChallanNumber { get; set; } = string.Empty;
    public string InspectionStatus { get; set; } = string.Empty;
    public string? InspectionNotes { get; set; }
    public string? IdempotencyKey { get; set; }
    public DateTimeOffset ReceivedAtUtc { get; set; }
    public string ReceivedByIssuer { get; set; } = string.Empty;
    public string ReceivedBySubject { get; set; } = string.Empty;
    public ICollection<GoodsReceiptLine> Lines { get; set; } = [];
}

public sealed class GoodsReceiptLine : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid GoodsReceiptId { get; set; }
    public GoodsReceipt GoodsReceipt { get; set; } = null!;
    public Guid PurchaseOrderLineId { get; set; }
    public PurchaseOrderLine PurchaseOrderLine { get; set; } = null!;
    public string ItemCode { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;
    public decimal UnitPrice { get; set; }
    public decimal ReceivedQuantity { get; set; }
    public decimal AcceptedQuantity { get; set; }
    public decimal RejectedQuantity { get; set; }
    public string? RejectionReason { get; set; }
    public string? BatchNumber { get; set; }
    public string? SerialNumber { get; set; }
    public DateOnly? ExpiryDate { get; set; }
    public int SortOrder { get; set; }
}

public sealed class InventoryStockLot : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Hospital Hospital { get; set; } = null!;
    public string LotFingerprint { get; set; } = string.Empty;
    public string StoreCode { get; set; } = string.Empty;
    public Guid? DepartmentId { get; set; }
    public string ItemCode { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;
    public string BatchNumber { get; set; } = string.Empty;
    public string SerialNumber { get; set; } = string.Empty;
    public DateOnly? ExpiryDate { get; set; }
    public decimal QuantityOnHand { get; set; }
    public decimal UnitCost { get; set; }
    public decimal TotalCost { get; set; }
}

public sealed class StoreStockMovement : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Hospital Hospital { get; set; } = null!;
    public Guid StockLotId { get; set; }
    public InventoryStockLot StockLot { get; set; } = null!;
    public string StoreCode { get; set; } = string.Empty;
    public Guid? DepartmentId { get; set; }
    public string ItemCode { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;
    public string BatchNumber { get; set; } = string.Empty;
    public string SerialNumber { get; set; } = string.Empty;
    public DateOnly? ExpiryDate { get; set; }
    public string MovementType { get; set; } = string.Empty;
    public decimal QuantityDelta { get; set; }
    public decimal BalanceAfter { get; set; }
    public decimal UnitCost { get; set; }
    public decimal TotalCostDelta { get; set; }
    public string? Reason { get; set; }
    public string ReferenceType { get; set; } = string.Empty;
    public Guid ReferenceId { get; set; }
    public Guid? VendorId { get; set; }
    public string? IdempotencyKey { get; set; }
    public DateTimeOffset OccurredAtUtc { get; set; }
    public string ActorIssuer { get; set; } = string.Empty;
    public string ActorSubject { get; set; } = string.Empty;
}

public sealed class ProcurementWorkflowAudit : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Hospital Hospital { get; set; } = null!;
    public string EntityType { get; set; } = string.Empty;
    public Guid EntityId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string? PreviousStatus { get; set; }
    public string NewStatus { get; set; } = string.Empty;
    public string? Notes { get; set; }
    public string ActorIssuer { get; set; } = string.Empty;
    public string ActorSubject { get; set; } = string.Empty;
    public DateTimeOffset OccurredAtUtc { get; set; }
}
