using HeapCare.Application.Staff;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace HeapCare.Infrastructure.Staff;

public sealed class StaffManagementService(
    HeapCareDbContext db,
    ITenantRoleAssignmentContext roleAssignmentContext) : IStaffManagementService
{
    public async Task<StaffResult<StaffProfileDto>> CreateAsync(
        StaffProfileCreateInput input, CancellationToken cancellationToken)
    {
        var staffCode = NormalizeCode(input.StaffCode);
        var givenName = Normalize(input.GivenName);
        var middleName = Normalize(input.MiddleName);
        var familyName = Normalize(input.FamilyName);
        var designation = Normalize(input.ProviderDesignation);

        if (staffCode is null || staffCode.Length > 40 || givenName is null || givenName.Length > 100)
            return StaffResult<StaffProfileDto>.Failure("Staff code and given name are required and must be within their length limits.", 400);
        if (middleName?.Length > 100 || familyName?.Length > 100 || designation?.Length > 100)
            return StaffResult<StaffProfileDto>.Failure("Name and provider designation fields must be at most 100 characters.", 400);
        if (!await CanManageAssignmentAsync(input.HospitalId, input.DepartmentId, cancellationToken))
            return StaffResult<StaffProfileDto>.Failure("Hospital or department not found.", 404);

        if (await db.StaffProfiles.AnyAsync(x => x.StaffCode == staffCode, cancellationToken))
            return StaffResult<StaffProfileDto>.Failure("A staff profile with this staff code already exists in the tenant.", 409);

        var effectiveFrom = input.EffectiveFrom ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var profile = new StaffProfile
        {
            StaffCode = staffCode,
            GivenName = givenName,
            MiddleName = middleName,
            FamilyName = familyName,
            ProviderDesignation = designation
        };
        var assignment = new StaffAssignment
        {
            StaffProfileId = profile.Id,
            HospitalId = input.HospitalId,
            DepartmentId = input.DepartmentId,
            EffectiveFrom = effectiveFrom
        };
        db.StaffProfiles.Add(profile);
        db.StaffAssignments.Add(assignment);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is PostgresException { SqlState: "23505" })
        {
            return StaffResult<StaffProfileDto>.Failure("A staff profile with this staff code already exists in the tenant.", 409);
        }
        return StaffResult<StaffProfileDto>.Success(ToDto(profile, [assignment]));
    }

    public async Task<StaffResult<StaffProfileDto>> GetAsync(Guid staffId, CancellationToken cancellationToken)
    {
        var profile = await ReadableProfiles()
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == staffId, cancellationToken);
        if (profile is null)
            return StaffResult<StaffProfileDto>.Failure("Staff profile not found.", 404);
        var assignments = await ReadableAssignments()
            .Where(x => x.StaffProfileId == staffId)
            .OrderBy(x => x.EffectiveFrom)
            .ToListAsync(cancellationToken);
        return StaffResult<StaffProfileDto>.Success(ToDto(profile, assignments));
    }

    public async Task<StaffResult<StaffPage>> ListAsync(StaffSearchRequest request, CancellationToken cancellationToken)
    {
        var query = ReadableProfiles().AsNoTracking();
        var term = Normalize(request.Query);
        if (term is not null)
        {
            var pattern = $"%{EscapeLike(term)}%";
            query = query.Where(x =>
                EF.Functions.ILike(x.StaffCode, pattern) ||
                EF.Functions.ILike(x.GivenName, pattern) ||
                (x.MiddleName != null && EF.Functions.ILike(x.MiddleName, pattern)) ||
                (x.FamilyName != null && EF.Functions.ILike(x.FamilyName, pattern)));
        }

        var total = await query.CountAsync(cancellationToken);
        var page = request.SafePage;
        var pageSize = request.SafePageSize;
        var profiles = await query.OrderBy(x => x.StaffCode).ThenBy(x => x.Id)
            .Skip(request.Skip).Take(pageSize).ToListAsync(cancellationToken);
        var ids = profiles.Select(x => x.Id).ToArray();
        var assignments = await ReadableAssignments()
            .Where(x => ids.Contains(x.StaffProfileId))
            .OrderBy(x => x.EffectiveFrom)
            .ToListAsync(cancellationToken);
        var assignmentMap = assignments.GroupBy(x => x.StaffProfileId)
            .ToDictionary(x => x.Key, x => (IReadOnlyList<StaffAssignment>)x.ToArray());
        var items = profiles.Select(x => ToDto(x, assignmentMap.GetValueOrDefault(x.Id, Array.Empty<StaffAssignment>()))).ToArray();
        return StaffResult<StaffPage>.Success(new(items, page, pageSize, total));
    }

    public async Task<StaffResult<StaffProfileDto>> UpdateAsync(
        Guid staffId, StaffProfileUpdateInput input, CancellationToken cancellationToken)
    {
        var profile = await ManageableProfiles().FirstOrDefaultAsync(x => x.Id == staffId, cancellationToken);
        if (profile is null) return StaffResult<StaffProfileDto>.Failure("Staff profile not found.", 404);

        var givenName = Normalize(input.GivenName);
        var middleName = Normalize(input.MiddleName);
        var familyName = Normalize(input.FamilyName);
        var designation = Normalize(input.ProviderDesignation);
        if (givenName is null || givenName.Length > 100 ||
            middleName?.Length > 100 || familyName?.Length > 100 || designation?.Length > 100)
            return StaffResult<StaffProfileDto>.Failure("Given name is required; name and designation fields must be at most 100 characters.", 400);

        profile.GivenName = givenName;
        profile.MiddleName = middleName;
        profile.FamilyName = familyName;
        profile.ProviderDesignation = designation;
        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(staffId, cancellationToken);
    }

    public async Task<StaffResult<StaffProfileDto>> SetActiveAsync(
        Guid staffId, bool isActive, CancellationToken cancellationToken)
    {
        var profile = await ManageableProfiles().FirstOrDefaultAsync(x => x.Id == staffId, cancellationToken);
        if (profile is null) return StaffResult<StaffProfileDto>.Failure("Staff profile not found.", 404);
        profile.IsActive = isActive;
        if (!isActive)
        {
            var activeAssignments = await db.StaffAssignments
                .Where(x => x.StaffProfileId == staffId && x.IsActive && x.EffectiveTo == null)
                .ToListAsync(cancellationToken);
            foreach (var assignment in activeAssignments)
            {
                assignment.IsActive = false;
                var today = DateOnly.FromDateTime(DateTime.UtcNow);
                assignment.EffectiveTo = today < assignment.EffectiveFrom ? assignment.EffectiveFrom : today;
            }
        }
        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(staffId, cancellationToken);
    }

    public async Task<StaffResult<StaffAssignmentDto>> AddAssignmentAsync(
        Guid staffId, StaffAssignmentInput input, CancellationToken cancellationToken)
    {
        var profile = await ManageableProfiles().FirstOrDefaultAsync(x => x.Id == staffId, cancellationToken);
        if (profile is null) return StaffResult<StaffAssignmentDto>.Failure("Staff profile not found.", 404);
        if (input.EffectiveFrom == default)
            return StaffResult<StaffAssignmentDto>.Failure("Assignment effective start date is required.", 400);
        if (!profile.IsActive)
            return StaffResult<StaffAssignmentDto>.Failure("An inactive staff profile cannot receive a new assignment.", 409);
        if (!await CanManageAssignmentAsync(input.HospitalId, input.DepartmentId, cancellationToken))
            return StaffResult<StaffAssignmentDto>.Failure("Hospital or department not found.", 404);

        var duplicate = await db.StaffAssignments.AnyAsync(x =>
            x.StaffProfileId == staffId && x.HospitalId == input.HospitalId &&
            x.DepartmentId == input.DepartmentId && x.IsActive && x.EffectiveTo == null,
            cancellationToken);
        if (duplicate) return StaffResult<StaffAssignmentDto>.Failure("An active assignment already exists for this location.", 409);

        var assignment = new StaffAssignment
        {
            StaffProfileId = staffId,
            HospitalId = input.HospitalId,
            DepartmentId = input.DepartmentId,
            EffectiveFrom = input.EffectiveFrom
        };
        db.StaffAssignments.Add(assignment);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is PostgresException { SqlState: "23505" })
        {
            return StaffResult<StaffAssignmentDto>.Failure("An active assignment already exists for this location.", 409);
        }
        return StaffResult<StaffAssignmentDto>.Success(ToDto(assignment));
    }

    public async Task<StaffResult<StaffAssignmentDto>> EndAssignmentAsync(
        Guid staffId, Guid assignmentId, StaffAssignmentEndInput input, CancellationToken cancellationToken)
    {
        var profile = await ManageableProfiles().FirstOrDefaultAsync(x => x.Id == staffId, cancellationToken);
        if (profile is null) return StaffResult<StaffAssignmentDto>.Failure("Staff profile not found.", 404);
        var assignment = await db.StaffAssignments.FirstOrDefaultAsync(
            x => x.Id == assignmentId && x.StaffProfileId == staffId, cancellationToken);
        if (assignment is null ||
            !await CanManageAssignmentAsync(assignment.HospitalId, assignment.DepartmentId, cancellationToken))
            return StaffResult<StaffAssignmentDto>.Failure("Assignment not found.", 404);
        if (input.EffectiveTo < assignment.EffectiveFrom)
            return StaffResult<StaffAssignmentDto>.Failure("Assignment end date cannot precede its start date.", 400);
        if (assignment.EffectiveTo.HasValue)
            return StaffResult<StaffAssignmentDto>.Failure("Assignment has already ended.", 409);

        assignment.EffectiveTo = input.EffectiveTo;
        assignment.IsActive = false;
        await db.SaveChangesAsync(cancellationToken);
        return StaffResult<StaffAssignmentDto>.Success(ToDto(assignment));
    }

    private IQueryable<StaffProfile> ReadableProfiles()
    {
        var readableAssignments = AssignmentsInAuthorizedScopes(StaffPermissions.Read);
        return db.StaffProfiles.Where(profile =>
            readableAssignments.Any(assignment => assignment.StaffProfileId == profile.Id));
    }

    private IQueryable<StaffAssignment> ReadableAssignments() =>
        AssignmentsInAuthorizedScopes(StaffPermissions.Read);

    private IQueryable<StaffProfile> ManageableProfiles()
    {
        var manageableAssignments = AssignmentsInAuthorizedScopes(StaffPermissions.Manage);
        return db.StaffProfiles.Where(profile =>
            manageableAssignments.Any(assignment => assignment.StaffProfileId == profile.Id) &&
            !db.StaffAssignments.Any(assignment =>
                assignment.StaffProfileId == profile.Id &&
                !manageableAssignments.Any(allowed => allowed.Id == assignment.Id)));
    }

    private IQueryable<StaffAssignment> AssignmentsInAuthorizedScopes(string permissionCode)
    {
        var scopes = roleAssignmentContext.GetAuthorizedScopes(permissionCode);
        if (scopes.Any(scope => scope.ScopeType == OrganizationScopeTypes.Tenant))
            return db.StaffAssignments;

        // Build one query branch per exact Hospital or Department scope. This
        // keeps Department (HospitalId, DepartmentId) pairs intact and avoids
        // cross-pair matching when a user has assignments in multiple Hospitals.
        var query = db.StaffAssignments.Where(_ => false);
        foreach (var scope in scopes)
        {
            if (scope.ScopeType == OrganizationScopeTypes.Hospital && scope.HospitalId is Guid hospitalId)
            {
                query = query.Union(db.StaffAssignments.Where(assignment =>
                    assignment.HospitalId == hospitalId));
            }
            else if (scope.ScopeType == OrganizationScopeTypes.Department &&
                     scope.HospitalId is Guid departmentHospitalId &&
                     scope.DepartmentId is Guid departmentId)
            {
                query = query.Union(db.StaffAssignments.Where(assignment =>
                    assignment.HospitalId == departmentHospitalId &&
                    assignment.DepartmentId == departmentId));
            }
        }

        return query;
    }

    private async Task<bool> CanManageAssignmentAsync(
        Guid hospitalId,
        Guid? departmentId,
        CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty) return false;
        if (!await db.Hospitals.AnyAsync(x => x.Id == hospitalId, cancellationToken))
            return false;

        if (departmentId is null)
            return roleAssignmentContext.CanManageHospital(StaffPermissions.Manage, hospitalId);

        return await db.Departments.AnyAsync(
                   x => x.Id == departmentId && x.HospitalId == hospitalId,
                   cancellationToken) &&
               roleAssignmentContext.CanManageDepartment(
                   StaffPermissions.Manage,
                   hospitalId,
                   departmentId.Value);
    }

    private static StaffProfileDto ToDto(StaffProfile profile, IReadOnlyList<StaffAssignment>? profileAssignments)
    {
        var assignments = profileAssignments?.Select(ToDto).ToArray() ?? [];
        return new StaffProfileDto(profile.Id, profile.StaffCode, profile.GivenName, profile.MiddleName,
            profile.FamilyName, profile.ProviderDesignation, profile.IsActive,
            profile.CreatedAtUtc, profile.UpdatedAtUtc, assignments);
    }

    private static StaffAssignmentDto ToDto(StaffAssignment assignment) =>
        new(assignment.Id, assignment.HospitalId, assignment.DepartmentId,
            assignment.EffectiveFrom, assignment.EffectiveTo, assignment.IsActive);

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? NormalizeCode(string? value)
    {
        var normalized = Normalize(value)?.ToUpperInvariant();
        return string.IsNullOrWhiteSpace(normalized) ? null : normalized;
    }

    private static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}
