using HeapCare.Application.Procurement;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HeapCare.Infrastructure.Procurement;

public sealed class StoreInventoryService(
    HeapCareDbContext db,
    ITenantRoleAssignmentContext roleAssignments)
    : IStoreInventoryService, IProcurementAuditService
{
    public async Task<ProcurementResult<ProcurementPage<InventoryStockLotDto>>> ListLotsAsync(
        Guid hospitalId, string? storeCode, Guid? departmentId, string? itemCode,
        bool includeZero, DateOnly? expiringBefore, int page, int pageSize, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || !roleAssignments.CanAccessHospital(InventoryPermissions.Read, hospitalId))
            return ProcurementResult<ProcurementPage<InventoryStockLotDto>>.Failure("Inventory stock lots not found.", 404);

        var safeSize = pageSize < 1 ? 25 : Math.Min(pageSize, 100);
        var safePage = page < 1 ? 1 : Math.Min(page, int.MaxValue / safeSize);

        var query = db.InventoryStockLots.AsNoTracking()
            .Where(x => x.HospitalId == hospitalId);

        if (!includeZero)
            query = query.Where(x => x.QuantityOnHand > 0m);
        if (!string.IsNullOrWhiteSpace(storeCode))
        {
            var code = storeCode.Trim().ToUpperInvariant();
            query = query.Where(x => x.StoreCode == code);
        }
        if (departmentId is Guid deptId && deptId != Guid.Empty)
            query = query.Where(x => x.DepartmentId == deptId);
        if (!string.IsNullOrWhiteSpace(itemCode))
        {
            var item = itemCode.Trim().ToUpperInvariant();
            query = query.Where(x => x.ItemCode == item);
        }
        if (expiringBefore is DateOnly exp)
            query = query.Where(x => x.ExpiryDate != null && x.ExpiryDate <= exp);

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(x => x.StoreCode)
            .ThenBy(x => x.ItemCode)
            .ThenBy(x => x.ExpiryDate)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .Select(x => MapLot(x))
            .ToListAsync(cancellationToken);

        return ProcurementResult<ProcurementPage<InventoryStockLotDto>>.Success(
            new ProcurementPage<InventoryStockLotDto>(items, safePage, safeSize, total));
    }

    public async Task<ProcurementResult<ProcurementPage<StoreStockMovementDto>>> ListMovementsAsync(
        Guid hospitalId, string? storeCode, Guid? departmentId, string? itemCode,
        string? movementType, Guid? stockLotId, int page, int pageSize, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || !roleAssignments.CanAccessHospital(InventoryPermissions.Read, hospitalId))
            return ProcurementResult<ProcurementPage<StoreStockMovementDto>>.Failure("Inventory movements not found.", 404);

        var safeSize = pageSize < 1 ? 25 : Math.Min(pageSize, 100);
        var safePage = page < 1 ? 1 : Math.Min(page, int.MaxValue / safeSize);

        var query = db.StoreStockMovements.AsNoTracking()
            .Where(x => x.HospitalId == hospitalId);

        if (!string.IsNullOrWhiteSpace(storeCode))
            query = query.Where(x => x.StoreCode == storeCode.Trim().ToUpperInvariant());
        if (departmentId is Guid deptId && deptId != Guid.Empty)
            query = query.Where(x => x.DepartmentId == deptId);
        if (!string.IsNullOrWhiteSpace(itemCode))
            query = query.Where(x => x.ItemCode == itemCode.Trim().ToUpperInvariant());
        if (!string.IsNullOrWhiteSpace(movementType))
            query = query.Where(x => x.MovementType == movementType.Trim());
        if (stockLotId is Guid lotId && lotId != Guid.Empty)
            query = query.Where(x => x.StockLotId == lotId);

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(x => x.OccurredAtUtc)
            .ThenByDescending(x => x.Id)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .Select(x => MapMovement(x))
            .ToListAsync(cancellationToken);

        return ProcurementResult<ProcurementPage<StoreStockMovementDto>>.Success(
            new ProcurementPage<StoreStockMovementDto>(items, safePage, safeSize, total));
    }

    public async Task<ProcurementResult<InventoryTransferResultDto>> TransferAsync(
        Guid hospitalId, InventoryTransferInput input, string? headerIdempotencyKey,
        ProcurementActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || !roleAssignments.CanManageHospital(InventoryPermissions.Manage, hospitalId))
            return ProcurementResult<InventoryTransferResultDto>.Failure("Stock lot not found.", 404);

        if (input is null || !ProcurementDomainSupport.IsValidActor(actor) || input.SourceLotId == Guid.Empty || input.Quantity <= 0m)
            return ProcurementResult<InventoryTransferResultDto>.Failure("Source lot, positive quantity and valid actor are required.", 400);

        var targetStore = ProcurementDomainSupport.NormalizeUpperCode(input.TargetStoreCode, 64);
        if (targetStore is null)
            return ProcurementResult<InventoryTransferResultDto>.Failure("Target store code is required.", 400);

        var idemKey = ProcurementDomainSupport.NormalizeOptional(headerIdempotencyKey ?? input.IdempotencyKey, 128);
        if (db.CurrentTenantId is not Guid tenantId || tenantId == Guid.Empty)
            return ProcurementResult<InventoryTransferResultDto>.Failure("A validated tenant context is required.", 403);

        return await ExecuteInTxAsync(async () =>
        {
            await ProcurementDomainSupport.AcquireAdvisoryLockAsync(db, $"inv:{tenantId:N}:{hospitalId:N}", cancellationToken);

            if (idemKey is not null)
            {
                var existingOut = await db.StoreStockMovements.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.HospitalId == hospitalId && x.IdempotencyKey == idemKey && x.MovementType == StoreStockMovementTypes.TransferOut, cancellationToken);
                if (existingOut is not null)
                {
                    var existingIn = await db.StoreStockMovements.AsNoTracking()
                        .FirstAsync(x => x.HospitalId == hospitalId && x.ReferenceId == existingOut.ReferenceId && x.MovementType == StoreStockMovementTypes.TransferIn, cancellationToken);
                    var existingSource = await db.InventoryStockLots.AsNoTracking().FirstAsync(x => x.Id == existingOut.StockLotId, cancellationToken);
                    var existingTarget = await db.InventoryStockLots.AsNoTracking().FirstAsync(x => x.Id == existingIn.StockLotId, cancellationToken);
                    return ProcurementResult<InventoryTransferResultDto>.Success(new InventoryTransferResultDto(
                        existingOut.ReferenceId, MapLot(existingSource), MapLot(existingTarget), MapMovement(existingOut), MapMovement(existingIn)));
                }
            }

            var source = await db.InventoryStockLots.FirstOrDefaultAsync(
                x => x.Id == input.SourceLotId && x.HospitalId == hospitalId, cancellationToken);
            if (source is null)
                return ProcurementResult<InventoryTransferResultDto>.Failure("Source stock lot not found.", 404);

            if (source.StoreCode == targetStore && source.DepartmentId == input.TargetDepartmentId)
                return ProcurementResult<InventoryTransferResultDto>.Failure("Target store and department must differ from the source lot.", 400);

            if (input.Quantity > source.QuantityOnHand)
                return ProcurementResult<InventoryTransferResultDto>.Failure("Insufficient stock on hand for transfer; negative stock is prevented.", 409);

            var now = DateTimeOffset.UtcNow;
            var transferRefId = Guid.NewGuid();
            var costDelta = ProcurementDomainSupport.ComputeStockDeductionCost(source.QuantityOnHand, source.TotalCost, input.Quantity);
            source.QuantityOnHand -= input.Quantity;
            source.TotalCost -= costDelta;
            source.UnitCost = source.QuantityOnHand > 0m
                ? decimal.Round(source.TotalCost / source.QuantityOnHand, 4, MidpointRounding.AwayFromZero)
                : source.UnitCost;
            source.UpdatedAtUtc = now;

            var targetFingerprint = ProcurementDomainSupport.BuildLotFingerprint(
                targetStore, input.TargetDepartmentId, source.ItemCode, source.BatchNumber, source.SerialNumber, source.ExpiryDate);
            var target = await db.InventoryStockLots.FirstOrDefaultAsync(
                x => x.HospitalId == hospitalId && x.LotFingerprint == targetFingerprint, cancellationToken);
            if (target is null)
            {
                target = new InventoryStockLot
                {
                    TenantId = tenantId,
                    HospitalId = hospitalId,
                    LotFingerprint = targetFingerprint,
                    StoreCode = targetStore,
                    DepartmentId = input.TargetDepartmentId,
                    ItemCode = source.ItemCode,
                    Description = source.Description,
                    Unit = source.Unit,
                    BatchNumber = source.BatchNumber,
                    SerialNumber = source.SerialNumber,
                    ExpiryDate = source.ExpiryDate,
                    QuantityOnHand = 0m,
                    UnitCost = source.UnitCost,
                    TotalCost = 0m
                };
                db.InventoryStockLots.Add(target);
            }

            target.QuantityOnHand += input.Quantity;
            target.TotalCost += costDelta;
            target.UnitCost = target.QuantityOnHand > 0m
                ? decimal.Round(target.TotalCost / target.QuantityOnHand, 4, MidpointRounding.AwayFromZero)
                : target.UnitCost;
            target.UpdatedAtUtc = now;

            var reason = ProcurementDomainSupport.NormalizeOptional(input.Reason, 500) ?? $"Transferred from {source.StoreCode} to {targetStore}";
            var outMove = new StoreStockMovement
            {
                TenantId = tenantId,
                HospitalId = hospitalId,
                StockLot = source,
                StoreCode = source.StoreCode,
                DepartmentId = source.DepartmentId,
                ItemCode = source.ItemCode,
                Description = source.Description,
                Unit = source.Unit,
                BatchNumber = source.BatchNumber,
                SerialNumber = source.SerialNumber,
                ExpiryDate = source.ExpiryDate,
                MovementType = StoreStockMovementTypes.TransferOut,
                QuantityDelta = -input.Quantity,
                BalanceAfter = source.QuantityOnHand,
                UnitCost = source.UnitCost,
                TotalCostDelta = -costDelta,
                Reason = reason,
                ReferenceType = "StockTransfer",
                ReferenceId = transferRefId,
                IdempotencyKey = idemKey,
                OccurredAtUtc = now,
                ActorIssuer = actor.Issuer.Trim(),
                ActorSubject = actor.Subject.Trim()
            };
            var inMove = new StoreStockMovement
            {
                TenantId = tenantId,
                HospitalId = hospitalId,
                StockLot = target,
                StoreCode = target.StoreCode,
                DepartmentId = target.DepartmentId,
                ItemCode = target.ItemCode,
                Description = target.Description,
                Unit = target.Unit,
                BatchNumber = target.BatchNumber,
                SerialNumber = target.SerialNumber,
                ExpiryDate = target.ExpiryDate,
                MovementType = StoreStockMovementTypes.TransferIn,
                QuantityDelta = input.Quantity,
                BalanceAfter = target.QuantityOnHand,
                UnitCost = target.UnitCost,
                TotalCostDelta = costDelta,
                Reason = reason,
                ReferenceType = "StockTransfer",
                ReferenceId = transferRefId,
                OccurredAtUtc = now,
                ActorIssuer = actor.Issuer.Trim(),
                ActorSubject = actor.Subject.Trim()
            };
            db.StoreStockMovements.AddRange(outMove, inMove);
            await db.SaveChangesAsync(cancellationToken);

            return ProcurementResult<InventoryTransferResultDto>.Created(
                new InventoryTransferResultDto(transferRefId, MapLot(source), MapLot(target), MapMovement(outMove), MapMovement(inMove)));
        }, cancellationToken);
    }

    public async Task<ProcurementResult<StoreStockMovementDto>> AdjustAsync(
        Guid hospitalId, InventoryAdjustmentInput input, string? headerIdempotencyKey,
        ProcurementActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || !roleAssignments.CanManageHospital(InventoryPermissions.Manage, hospitalId))
            return ProcurementResult<StoreStockMovementDto>.Failure("Inventory lot not found.", 404);

        if (input is null || !ProcurementDomainSupport.IsValidActor(actor) || input.QuantityDelta == 0m)
            return ProcurementResult<StoreStockMovementDto>.Failure("Non-zero QuantityDelta and valid actor are required.", 400);

        var reason = ProcurementDomainSupport.Normalize(input.Reason, 500);
        if (reason is null)
            return ProcurementResult<StoreStockMovementDto>.Failure("Adjustment reason is required.", 400);

        var idemKey = ProcurementDomainSupport.NormalizeOptional(headerIdempotencyKey ?? input.IdempotencyKey, 128);
        if (db.CurrentTenantId is not Guid tenantId || tenantId == Guid.Empty)
            return ProcurementResult<StoreStockMovementDto>.Failure("A validated tenant context is required.", 403);

        return await ExecuteInTxAsync(async () =>
        {
            await ProcurementDomainSupport.AcquireAdvisoryLockAsync(db, $"inv:{tenantId:N}:{hospitalId:N}", cancellationToken);

            if (idemKey is not null)
            {
                var existing = await db.StoreStockMovements.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.HospitalId == hospitalId && x.IdempotencyKey == idemKey && x.MovementType == StoreStockMovementTypes.StockAdjustment, cancellationToken);
                if (existing is not null)
                    return ProcurementResult<StoreStockMovementDto>.Success(MapMovement(existing));
            }

            InventoryStockLot? lot;
            if (input.StockLotId is Guid lotId && lotId != Guid.Empty)
            {
                lot = await db.InventoryStockLots.FirstOrDefaultAsync(x => x.Id == lotId && x.HospitalId == hospitalId, cancellationToken);
                if (lot is null)
                    return ProcurementResult<StoreStockMovementDto>.Failure("Stock lot not found.", 404);
            }
            else
            {
                var storeCode = ProcurementDomainSupport.NormalizeUpperCode(input.StoreCode, 64) ?? "CENTRAL";
                var itemCode = ProcurementDomainSupport.NormalizeUpperCode(input.ItemCode, 64);
                var desc = ProcurementDomainSupport.Normalize(input.Description, 200);
                var unit = ProcurementDomainSupport.Normalize(input.Unit, 32) ?? "Unit";
                if (itemCode is null || desc is null)
                    return ProcurementResult<StoreStockMovementDto>.Failure("ItemCode and Description are required when StockLotId is omitted.", 400);
                var batch = ProcurementDomainSupport.NormalizeOptional(input.BatchNumber, 64) ?? "OPENING";
                var serial = ProcurementDomainSupport.NormalizeOptional(input.SerialNumber, 64) ?? string.Empty;
                var fp = ProcurementDomainSupport.BuildLotFingerprint(storeCode, input.DepartmentId, itemCode, batch, serial, input.ExpiryDate);
                lot = await db.InventoryStockLots.FirstOrDefaultAsync(x => x.HospitalId == hospitalId && x.LotFingerprint == fp, cancellationToken);
                if (lot is null)
                {
                    if (input.QuantityDelta < 0m)
                        return ProcurementResult<StoreStockMovementDto>.Failure("Cannot create negative stock from an adjustment.", 409);
                    var unitCost = Math.Max(0m, input.UnitCost ?? 0m);
                    lot = new InventoryStockLot
                    {
                        TenantId = tenantId,
                        HospitalId = hospitalId,
                        LotFingerprint = fp,
                        StoreCode = storeCode,
                        DepartmentId = input.DepartmentId,
                        ItemCode = itemCode,
                        Description = desc,
                        Unit = unit,
                        BatchNumber = batch,
                        SerialNumber = serial,
                        ExpiryDate = input.ExpiryDate,
                        QuantityOnHand = 0m,
                        UnitCost = unitCost,
                        TotalCost = 0m
                    };
                    db.InventoryStockLots.Add(lot);
                }
            }

            if (lot.QuantityOnHand + input.QuantityDelta < 0m)
                return ProcurementResult<StoreStockMovementDto>.Failure("Adjustment would result in negative stock on hand.", 409);

            var now = DateTimeOffset.UtcNow;
            decimal costDelta;
            if (input.QuantityDelta > 0m)
            {
                var effectiveUnitCost = input.UnitCost is >= 0m ? input.UnitCost.Value : lot.UnitCost;
                costDelta = decimal.Round(input.QuantityDelta * effectiveUnitCost, 2, MidpointRounding.AwayFromZero);
                lot.QuantityOnHand += input.QuantityDelta;
                lot.TotalCost += costDelta;
                lot.UnitCost = lot.QuantityOnHand > 0m
                    ? decimal.Round(lot.TotalCost / lot.QuantityOnHand, 4, MidpointRounding.AwayFromZero)
                    : effectiveUnitCost;
            }
            else
            {
                var absQty = Math.Abs(input.QuantityDelta);
                costDelta = -ProcurementDomainSupport.ComputeStockDeductionCost(lot.QuantityOnHand, lot.TotalCost, absQty);
                lot.QuantityOnHand -= absQty;
                lot.TotalCost += costDelta;
                if (lot.QuantityOnHand > 0m)
                    lot.UnitCost = decimal.Round(lot.TotalCost / lot.QuantityOnHand, 4, MidpointRounding.AwayFromZero);
            }
            lot.UpdatedAtUtc = now;

            var move = new StoreStockMovement
            {
                TenantId = tenantId,
                HospitalId = hospitalId,
                StockLot = lot,
                StoreCode = lot.StoreCode,
                DepartmentId = lot.DepartmentId,
                ItemCode = lot.ItemCode,
                Description = lot.Description,
                Unit = lot.Unit,
                BatchNumber = lot.BatchNumber,
                SerialNumber = lot.SerialNumber,
                ExpiryDate = lot.ExpiryDate,
                MovementType = StoreStockMovementTypes.StockAdjustment,
                QuantityDelta = input.QuantityDelta,
                BalanceAfter = lot.QuantityOnHand,
                UnitCost = lot.UnitCost,
                TotalCostDelta = costDelta,
                Reason = reason,
                ReferenceType = "StockAdjustment",
                ReferenceId = Guid.NewGuid(),
                IdempotencyKey = idemKey,
                OccurredAtUtc = now,
                ActorIssuer = actor.Issuer.Trim(),
                ActorSubject = actor.Subject.Trim()
            };
            db.StoreStockMovements.Add(move);
            await db.SaveChangesAsync(cancellationToken);

            return ProcurementResult<StoreStockMovementDto>.Created(MapMovement(move));
        }, cancellationToken);
    }

    public Task<ProcurementResult<StoreStockMovementDto>> ReturnToVendorAsync(
        Guid hospitalId, InventoryVendorReturnInput input, string? headerIdempotencyKey,
        ProcurementActor actor, CancellationToken cancellationToken) =>
        DeductLotAsync(
            hospitalId,
            input?.StockLotId ?? Guid.Empty,
            input?.Quantity ?? 0m,
            StoreStockMovementTypes.VendorReturn,
            "VendorReturn",
            input?.Reason,
            input?.VendorId,
            headerIdempotencyKey ?? input?.IdempotencyKey,
            actor,
            cancellationToken);

    public Task<ProcurementResult<StoreStockMovementDto>> WriteOffAsync(
        Guid hospitalId, InventoryWriteOffInput input, string? headerIdempotencyKey,
        ProcurementActor actor, CancellationToken cancellationToken)
    {
        var typeLabel = ProcurementDomainSupport.NormalizeOptional(input?.WriteOffType, 32) ?? InventoryWriteOffTypes.Wastage;
        var reason = ProcurementDomainSupport.NormalizeOptional(input?.Reason, 450);
        return DeductLotAsync(
            hospitalId,
            input?.StockLotId ?? Guid.Empty,
            input?.Quantity ?? 0m,
            StoreStockMovementTypes.WastageWriteOff,
            typeLabel,
            reason is null ? null : $"[{typeLabel}] {reason}",
            null,
            headerIdempotencyKey ?? input?.IdempotencyKey,
            actor,
            cancellationToken);
    }

    public async Task<ProcurementResult<InventoryValuationSummaryDto>> GetValuationSummaryAsync(
        Guid hospitalId, string? storeCode, Guid? departmentId, string? itemCode, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || !roleAssignments.CanAccessHospital(InventoryPermissions.Read, hospitalId))
            return ProcurementResult<InventoryValuationSummaryDto>.Failure("Inventory valuation not found.", 404);

        var lotsQuery = db.InventoryStockLots.AsNoTracking().Where(x => x.HospitalId == hospitalId);
        var movesQuery = db.StoreStockMovements.AsNoTracking().Where(x => x.HospitalId == hospitalId);

        if (!string.IsNullOrWhiteSpace(storeCode))
        {
            var sc = storeCode.Trim().ToUpperInvariant();
            lotsQuery = lotsQuery.Where(x => x.StoreCode == sc);
            movesQuery = movesQuery.Where(x => x.StoreCode == sc);
        }
        if (departmentId is Guid deptId && deptId != Guid.Empty)
        {
            lotsQuery = lotsQuery.Where(x => x.DepartmentId == deptId);
            movesQuery = movesQuery.Where(x => x.DepartmentId == deptId);
        }
        if (!string.IsNullOrWhiteSpace(itemCode))
        {
            var ic = itemCode.Trim().ToUpperInvariant();
            lotsQuery = lotsQuery.Where(x => x.ItemCode == ic);
            movesQuery = movesQuery.Where(x => x.ItemCode == ic);
        }

        var lots = await lotsQuery.ToListAsync(cancellationToken);
        var moves = await movesQuery.ToListAsync(cancellationToken);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var horizon = today.AddDays(30);

        var totalQty = lots.Sum(x => x.QuantityOnHand);
        var totalVal = lots.Sum(x => x.TotalCost);
        var ledgerQty = moves.Sum(x => x.QuantityDelta);
        var ledgerVal = moves.Sum(x => x.TotalCostDelta);

        var byItem = lots
            .GroupBy(x => x.ItemCode)
            .Select(g =>
            {
                var qty = g.Sum(x => x.QuantityOnHand);
                var val = g.Sum(x => x.TotalCost);
                var avg = qty > 0m ? decimal.Round(val / qty, 4, MidpointRounding.AwayFromZero) : 0m;
                return new InventoryItemValuationDto(
                    g.Key,
                    g.First().Description,
                    g.First().Unit,
                    qty,
                    avg,
                    val,
                    g.Count(x => x.QuantityOnHand > 0m),
                    g.Count(x => x.QuantityOnHand > 0m && x.ExpiryDate is not null && x.ExpiryDate <= horizon));
            })
            .OrderBy(x => x.ItemCode)
            .ToList();

        var byStore = lots
            .GroupBy(x => new { x.StoreCode, x.DepartmentId })
            .Select(g => new InventoryStoreValuationDto(
                g.Key.StoreCode, g.Key.DepartmentId, g.Sum(x => x.QuantityOnHand), g.Sum(x => x.TotalCost), g.Count(x => x.QuantityOnHand > 0m)))
            .OrderBy(x => x.StoreCode)
            .ToList();

        var moveSummary = moves
            .GroupBy(x => x.MovementType)
            .Select(g => new InventoryMovementTypeSummaryDto(
                g.Key, g.Sum(x => x.QuantityDelta), g.Sum(x => x.TotalCostDelta), g.Count()))
            .OrderBy(x => x.MovementType)
            .ToList();

        var qtyVar = totalQty - ledgerQty;
        var valVar = totalVal - ledgerVal;

        return ProcurementResult<InventoryValuationSummaryDto>.Success(new InventoryValuationSummaryDto(
            hospitalId,
            today,
            totalQty,
            totalVal,
            ledgerQty,
            ledgerVal,
            qtyVar,
            valVar,
            qtyVar == 0m && valVar == 0m,
            byItem,
            byStore,
            moveSummary));
    }

    public async Task<ProcurementResult<ProcurementPage<ProcurementWorkflowAuditDto>>> ListAsync(
        Guid hospitalId, string? entityType, Guid? entityId, int page, int pageSize, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty ||
            (!roleAssignments.CanAccessHospital(ProcurementRequisitionPermissions.Read, hospitalId) &&
             !roleAssignments.CanAccessHospital(ProcurementQuotationPermissions.Read, hospitalId) &&
             !roleAssignments.CanAccessHospital(PurchaseOrderPermissions.Read, hospitalId) &&
             !roleAssignments.CanAccessHospital(GoodsReceiptPermissions.Read, hospitalId)))
            return ProcurementResult<ProcurementPage<ProcurementWorkflowAuditDto>>.Failure("Procurement audit trail not found.", 404);

        var safeSize = pageSize < 1 ? 25 : Math.Min(pageSize, 100);
        var safePage = page < 1 ? 1 : Math.Min(page, int.MaxValue / safeSize);

        var query = db.ProcurementWorkflowAudits.AsNoTracking().Where(x => x.HospitalId == hospitalId);
        if (!string.IsNullOrWhiteSpace(entityType))
            query = query.Where(x => x.EntityType == entityType.Trim());
        if (entityId is Guid eid && eid != Guid.Empty)
            query = query.Where(x => x.EntityId == eid);

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(x => x.OccurredAtUtc)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .Select(x => new ProcurementWorkflowAuditDto(
                x.Id, x.HospitalId, x.EntityType, x.EntityId, x.Action, x.PreviousStatus,
                x.NewStatus, x.Notes, x.ActorIssuer, x.ActorSubject, x.OccurredAtUtc))
            .ToListAsync(cancellationToken);

        return ProcurementResult<ProcurementPage<ProcurementWorkflowAuditDto>>.Success(
            new ProcurementPage<ProcurementWorkflowAuditDto>(items, safePage, safeSize, total));
    }

    private async Task<ProcurementResult<StoreStockMovementDto>> DeductLotAsync(
        Guid hospitalId, Guid stockLotId, decimal quantity, string movementType, string referenceType,
        string? rawReason, Guid? vendorId, string? rawIdempotencyKey, ProcurementActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || !roleAssignments.CanManageHospital(InventoryPermissions.Manage, hospitalId))
            return ProcurementResult<StoreStockMovementDto>.Failure("Stock lot not found.", 404);

        if (!ProcurementDomainSupport.IsValidActor(actor) || stockLotId == Guid.Empty || quantity <= 0m)
            return ProcurementResult<StoreStockMovementDto>.Failure("StockLotId, positive quantity and valid actor are required.", 400);

        var reason = ProcurementDomainSupport.Normalize(rawReason, 500);
        if (reason is null)
            return ProcurementResult<StoreStockMovementDto>.Failure("Reason is required.", 400);

        var idemKey = ProcurementDomainSupport.NormalizeOptional(rawIdempotencyKey, 128);
        if (db.CurrentTenantId is not Guid tenantId || tenantId == Guid.Empty)
            return ProcurementResult<StoreStockMovementDto>.Failure("A validated tenant context is required.", 403);

        return await ExecuteInTxAsync(async () =>
        {
            await ProcurementDomainSupport.AcquireAdvisoryLockAsync(db, $"inv:{tenantId:N}:{hospitalId:N}", cancellationToken);

            if (idemKey is not null)
            {
                var existing = await db.StoreStockMovements.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.HospitalId == hospitalId && x.IdempotencyKey == idemKey && x.MovementType == movementType, cancellationToken);
                if (existing is not null)
                    return ProcurementResult<StoreStockMovementDto>.Success(MapMovement(existing));
            }

            var lot = await db.InventoryStockLots.FirstOrDefaultAsync(x => x.Id == stockLotId && x.HospitalId == hospitalId, cancellationToken);
            if (lot is null)
                return ProcurementResult<StoreStockMovementDto>.Failure("Stock lot not found.", 404);

            if (quantity > lot.QuantityOnHand)
                return ProcurementResult<StoreStockMovementDto>.Failure("Insufficient stock on hand; negative stock is prevented.", 409);

            var now = DateTimeOffset.UtcNow;
            var costDelta = -ProcurementDomainSupport.ComputeStockDeductionCost(lot.QuantityOnHand, lot.TotalCost, quantity);
            lot.QuantityOnHand -= quantity;
            lot.TotalCost += costDelta;
            if (lot.QuantityOnHand > 0m)
                lot.UnitCost = decimal.Round(lot.TotalCost / lot.QuantityOnHand, 4, MidpointRounding.AwayFromZero);
            lot.UpdatedAtUtc = now;

            var move = new StoreStockMovement
            {
                TenantId = tenantId,
                HospitalId = hospitalId,
                StockLot = lot,
                StoreCode = lot.StoreCode,
                DepartmentId = lot.DepartmentId,
                ItemCode = lot.ItemCode,
                Description = lot.Description,
                Unit = lot.Unit,
                BatchNumber = lot.BatchNumber,
                SerialNumber = lot.SerialNumber,
                ExpiryDate = lot.ExpiryDate,
                MovementType = movementType,
                QuantityDelta = -quantity,
                BalanceAfter = lot.QuantityOnHand,
                UnitCost = lot.UnitCost,
                TotalCostDelta = costDelta,
                Reason = reason,
                ReferenceType = referenceType,
                ReferenceId = Guid.NewGuid(),
                VendorId = vendorId,
                IdempotencyKey = idemKey,
                OccurredAtUtc = now,
                ActorIssuer = actor.Issuer.Trim(),
                ActorSubject = actor.Subject.Trim()
            };
            db.StoreStockMovements.Add(move);
            await db.SaveChangesAsync(cancellationToken);

            return ProcurementResult<StoreStockMovementDto>.Created(MapMovement(move));
        }, cancellationToken);
    }

    private async Task<ProcurementResult<T>> ExecuteInTxAsync<T>(
        Func<Task<ProcurementResult<T>>> action,
        CancellationToken cancellationToken)
    {
        if (!db.Database.IsRelational() || db.Database.CurrentTransaction is not null)
            return await action();

        return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
            var result = await action();
            if (result.IsSuccess)
                await tx.CommitAsync(cancellationToken);
            else
                await tx.RollbackAsync(cancellationToken);
            return result;
        });
    }

    private static InventoryStockLotDto MapLot(InventoryStockLot x) => new(
        x.Id, x.HospitalId, x.StoreCode, x.DepartmentId, x.ItemCode, x.Description, x.Unit,
        string.IsNullOrEmpty(x.BatchNumber) ? null : x.BatchNumber,
        string.IsNullOrEmpty(x.SerialNumber) ? null : x.SerialNumber,
        x.ExpiryDate, x.QuantityOnHand, x.UnitCost, x.TotalCost, x.UpdatedAtUtc);

    private static StoreStockMovementDto MapMovement(StoreStockMovement x) => new(
        x.Id, x.HospitalId, x.StockLotId, x.StoreCode, x.DepartmentId, x.ItemCode, x.Description, x.Unit,
        string.IsNullOrEmpty(x.BatchNumber) ? null : x.BatchNumber,
        string.IsNullOrEmpty(x.SerialNumber) ? null : x.SerialNumber,
        x.ExpiryDate, x.MovementType, x.QuantityDelta, x.BalanceAfter, x.UnitCost, x.TotalCostDelta,
        x.Reason, x.ReferenceType, x.ReferenceId, x.VendorId, x.IdempotencyKey, x.OccurredAtUtc,
        x.ActorIssuer, x.ActorSubject);
}
