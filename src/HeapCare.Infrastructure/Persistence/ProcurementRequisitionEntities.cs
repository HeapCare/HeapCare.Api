namespace HeapCare.Infrastructure.Persistence;

public sealed class ProcurementRequisition : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Hospital Hospital { get; set; } = null!;
    public string RequisitionNumber { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Justification { get; set; }
    public string Status { get; set; } = "Draft";
    public string? CancelReason { get; set; }
    public ICollection<ProcurementRequisitionLine> Lines { get; set; } = [];
}

public sealed class ProcurementRequisitionLine : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid ProcurementRequisitionId { get; set; }
    public ProcurementRequisition ProcurementRequisition { get; set; } = null!;
    public string Description { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public string Unit { get; set; } = string.Empty;
    public int SortOrder { get; set; }
}
