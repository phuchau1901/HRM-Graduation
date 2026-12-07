using System.Data;
using System.Globalization;
using System.Text.Json;
using HRM.API.Common;
using HRM.API.Modules.Authorization.Services;
using HRM.API.Data;
using HRM.API.Modules.Authorization.Entities;
using HRM.API.Modules.Employees.DTOs;
using HRM.API.Modules.Employees.Entities;
using HRM.API.Modules.Notifications.DTOs;
using HRM.API.Modules.Notifications.Services;
using HRM.API.Modules.Organization.Entities;
using HRM.API.Modules.System.Entities;
using Microsoft.EntityFrameworkCore;
namespace HRM.API.Modules.Employees.Services;

public sealed class EmployeeService(AppDbContext db, EmployeeDataScope scopes, NotificationService notifications, EmployeeCodeGenerator codes, IPermissionService permissions, TimeProvider clock, ContractNumberGenerator contractNumbers)
{
    private DateOnly Today => VietnamBusinessDate.Today(clock);
    private IQueryable<EmployeeDto> ProjectEmployees(IQueryable<Employee> employees) =>
        from employee in employees
        join department in db.Set<Department>().AsNoTracking() on employee.DepartmentId equals department.Id into departments
        from department in departments.DefaultIfEmpty()
        join team in db.Set<Team>().AsNoTracking()
            on new { Id = employee.TeamId, employee.DepartmentId } equals new { Id = (int?)team.Id, team.DepartmentId } into teams
        from team in teams.DefaultIfEmpty()
        join position in db.Set<Position>().AsNoTracking() on employee.PositionId equals (long?)position.ID into positions
        from position in positions.DefaultIfEmpty()
        select new EmployeeDto(employee.Id, employee.EmployeeCode, employee.FullName, employee.Email, employee.DateOfBirth,
            employee.PhoneNumber, employee.HireDate, employee.DepartmentId, employee.PositionId, employee.EmploymentStatus,
            DateTime.SpecifyKind(employee.CreatedAt, DateTimeKind.Utc), employee.TeamId,
            team == null ? null : team.TeamName, department == null ? null : department.DepartmentName,
            position == null ? null : position.Name,
            department != null && department.ManagerEmployeeId == employee.Id,
            team != null && team.LeadEmployeeId == employee.Id);

    // Used only after a write has already passed its own action/scope checks. No VIEW grant is required to return that write's result.
    private Task<EmployeeDto> WriteResultAsync(int id, CancellationToken ct) =>
        ProjectEmployees(db.Employees.AsNoTracking().Where(employee => employee.Id == id)).SingleAsync(ct);
    private static ContractDto Dto(Contract c) => new(c.ID, c.EmployeeID, c.ContractNo, c.ContractType, c.StartDate, c.EndDate, c.Status, c.AttachmentURL, c.Type.Name);
    private static IQueryable<ContractDto> ProjectContracts(IQueryable<Contract> contracts) => contracts
        .Select(c => new ContractDto(c.ID, c.EmployeeID, c.ContractNo, c.ContractType, c.StartDate, c.EndDate, c.Status, c.AttachmentURL, c.Type.Name));
    public Task<PageResult<EmployeeDto>> ListAsync(string userId, EmployeeQuery q, CancellationToken ct)
        => ListAsync(userId, q, false, ct);
    public Task<PageResult<EmployeeDto>> UnlinkedAsync(string userId, EmployeeQuery q, CancellationToken ct)
        => ListAsync(userId, q, true, ct);
    private async Task<PageResult<EmployeeDto>> ListAsync(string userId, EmployeeQuery q, bool unlinkedOnly, CancellationToken ct)
    {
        var access = await scopes.GetAsync(userId, "WEB_EMPLOYEES", "VIEW", ct);
        var query = access.Apply(db.Set<Employee>().AsNoTracking());
        if (unlinkedOnly) query = query.Where(employee => !db.Set<User>().Any(user => user.EmployeeId == employee.Id));
        if (q.DepartmentId.HasValue) query = query.Where(x => x.DepartmentId == q.DepartmentId);
        if (q.TeamId.HasValue) query = query.Where(x => x.TeamId == q.TeamId);
        if (q.EmploymentStatus is not null) query = query.Where(x => x.EmploymentStatus == q.EmploymentStatus);
        if (!string.IsNullOrWhiteSpace(q.Search)) query = query.Where(x => x.EmployeeCode.Contains(q.Search) || x.FullName.Contains(q.Search) || x.Email.Contains(q.Search));
        var total = await query.CountAsync(ct);
        var data = await ProjectEmployees(query.OrderBy(x => x.Id).Skip(Paging.Offset(q)).Take(q.PageSize)).ToListAsync(ct);
        return new(true, total, q.Page, q.PageSize, data);
    }
    private async Task<Employee> FindAsync(string actor, int id, bool write, CancellationToken ct, string screen = "WEB_EMPLOYEES", string action = "VIEW")
    {
        var access = await scopes.GetAsync(actor, screen, action, ct); if (write) access.DemandWrite();
        return await access.Apply(db.Set<Employee>()).Include(x => x.Team).SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw BusinessException.Missing();
    }
    public async Task<EmployeeDto> GetAsync(string actor, int id, CancellationToken ct)
    {
        var access = await scopes.GetAsync(actor, "WEB_EMPLOYEES", "VIEW", ct);
        return await ProjectEmployees(access.Apply(db.Employees.AsNoTracking()).Where(employee => employee.Id == id))
            .SingleOrDefaultAsync(ct) ?? throw BusinessException.Missing();
    }
    private async Task ValidateDepartmentAsync(int id, CancellationToken ct)
    {
        if (!await db.Set<Department>().AnyAsync(x => x.Id == id && x.IsActive, ct)) throw BusinessException.Invalid("An active department is required.");
    }
    private async Task ValidatePositionAsync(long? id, CancellationToken ct)
    {
        if (id.HasValue && !await db.Set<Position>().AnyAsync(x => x.ID == id && x.IsActive, ct))
            throw BusinessException.Invalid("An active position is required.");
    }
    private async Task<Team?> ValidateTeamAsync(int? id, int departmentId, CancellationToken ct)
    {
        if (!id.HasValue) return null;
        return await db.Set<Team>().Include(x => x.Department)
            .SingleOrDefaultAsync(x => x.Id == id && x.DepartmentId == departmentId && x.IsActive && x.Department.IsActive, ct)
            ?? throw BusinessException.Invalid("Team must be active and belong to the employee's active department.");
    }
    private void AuditTeam(string actor, Employee employee, int? oldTeamId, int oldDepartmentId, string trace)
    {
        if (oldTeamId == employee.TeamId) return;
        db.Add(new AuditLog
        {
            ActorUserID = actor, Action = "EMPLOYEE_TEAM_CHANGED", EntityType = "Employee",
            EntityID = employee.Id.ToString(CultureInfo.InvariantCulture), CreatedAt = DateTime.UtcNow,
            BeforeJSON = JsonSerializer.Serialize(new { teamId = oldTeamId, departmentId = oldDepartmentId }),
            AfterJSON = JsonSerializer.Serialize(new { teamId = employee.TeamId, departmentId = employee.DepartmentId, traceId = trace })
        });
    }
    private void ValidateProfile(EmployeeProfileRequest request, DateOnly hireDate)
    {
        if (request.DateOfBirth.HasValue && (request.DateOfBirth > Today || request.DateOfBirth > hireDate))
            throw BusinessException.Invalid("Date of birth must not be after hire date or today.");
    }
    private async Task CheckEmailAsync(string email, int? id, CancellationToken ct)
    {
        if (await db.Set<Employee>().AnyAsync(x => x.Email == email && x.Id != id, ct)) throw BusinessException.Conflict("Employee email already exists.");
    }
    public Task<EmployeeDto> CreateAsync(string actor, EmployeeCreateRequest request, string trace, CancellationToken ct)
        => CreationTransactionRetry.RunAsync(db, async () =>
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var result = await CreateInTransactionAsync(actor, request, trace, ct);
        await tx.CommitAsync(ct); return result;
    }, ct);
    internal async Task<EmployeeDto> CreateInTransactionAsync(string actor, EmployeeCreateRequest request, string trace, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("Employee creation requires a transaction.");
        var validation = new List<global::System.ComponentModel.DataAnnotations.ValidationResult>();
        if (!global::System.ComponentModel.DataAnnotations.Validator.TryValidateObject(request,
            new global::System.ComponentModel.DataAnnotations.ValidationContext(request), validation, true))
            throw BusinessException.Invalid("Invalid employee request.");
        var access = await scopes.GetAsync(actor, "WEB_EMPLOYEES", "NEW", ct); access.DemandDepartment(request.DepartmentId);
        await ValidateDepartmentAsync(request.DepartmentId, ct);
        await ValidatePositionAsync(request.PositionId, ct);
        var team = await ValidateTeamAsync(request.TeamId, request.DepartmentId, ct);
        if (request.HireDate == default) throw BusinessException.Invalid("HireDate is required.");
        ValidateProfile(request, request.HireDate);
        var email = request.Email.Trim();
        await CheckEmailAsync(email, null, ct);
        var entity = new Employee { FullName = request.FullName.Trim(), Email = email,
            DateOfBirth = request.DateOfBirth, PhoneNumber = request.PhoneNumber, HireDate = request.HireDate,
            DepartmentId = request.DepartmentId, TeamId = request.TeamId, Team = team, PositionId = request.PositionId, EmploymentStatus = request.EmploymentStatus, CreatedAt = DateTime.UtcNow };
        await codes.AddAsync(entity, ct);
        await UpdateLeadershipAsync(actor, entity, team, entity.TeamId, request, trace, ct);
        Audit(actor, entity.Id, "EMPLOYEE_CREATED", trace);
        await db.SaveChangesAsync(ct); return await WriteResultAsync(entity.Id, ct);
    }
    public async Task<EmployeeDto> UpdateAsync(string actor, int id, EmployeeProfileRequest request, string trace, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var entity = await FindAsync(actor, id, true, ct, action: "UPDATE"); ValidateProfile(request, entity.HireDate);
        var oldTeamId = entity.TeamId;
        var targetTeamId = request.TeamIdSpecified ? request.TeamId : entity.TeamId;
        var targetTeam = targetTeamId == entity.TeamId ? entity.Team : await ValidateTeamAsync(targetTeamId, entity.DepartmentId, ct);
        if (entity.PositionId != request.PositionId) await ValidatePositionAsync(request.PositionId, ct);
        await CheckEmailAsync(request.Email.Trim(), id, ct);
        var leadershipChanged = await UpdateLeadershipAsync(actor, entity, targetTeam, targetTeamId, request, trace, ct);
        if (!leadershipChanged && entity.FullName == request.FullName.Trim() && entity.Email == request.Email.Trim() &&
            entity.TeamId == targetTeamId && entity.PositionId == request.PositionId && entity.PhoneNumber == request.PhoneNumber && entity.DateOfBirth == request.DateOfBirth && entity.EmploymentStatus == request.EmploymentStatus)
        {
            var unchanged = await WriteResultAsync(entity.Id, ct);
            await tx.CommitAsync(ct); return unchanged;
        }
        entity.TeamId = targetTeamId; entity.Team = targetTeam;
        AuditTeam(actor, entity, oldTeamId, entity.DepartmentId, trace);
        entity.PositionId = request.PositionId;
        entity.FullName = request.FullName.Trim(); entity.Email = request.Email.Trim(); entity.PhoneNumber = request.PhoneNumber;
        entity.DateOfBirth = request.DateOfBirth; entity.EmploymentStatus = request.EmploymentStatus;
        Audit(actor, id, "EMPLOYEE_UPDATED", trace); await db.SaveChangesAsync(ct);
        await NotifyAsync(id, "Employee record updated", "Your employee record has been updated. Open the application for details.", trace, ct);
        var result = await WriteResultAsync(entity.Id, ct);
        await tx.CommitAsync(ct); return result;
    }
    private async Task<bool> UpdateLeadershipAsync(string actor, Employee employee, Team? targetTeam, int? targetTeamId,
        EmployeeProfileRequest request, string trace, CancellationToken ct)
    {
        var changed = false;
        if (request.IsDepartmentManager.HasValue)
        {
            var department = await db.Departments.SingleAsync(d => d.Id == employee.DepartmentId, ct);
            if (request.IsDepartmentManager.Value && department.ManagerEmployeeId != employee.Id)
            {
                await DemandLeadershipPermissionAsync(actor, "WEB_DEPARTMENTS", ct);
                if (!department.IsActive) throw BusinessException.Invalid("An active department is required.");
                if (department.ManagerEmployeeId.HasValue) throw BusinessException.Conflict("Department already has a manager; remove the current assignment first.");
                AuditLeadership(actor, "Department", department.Id, department.ManagerEmployeeId, employee.Id, trace);
                department.ManagerEmployeeId = employee.Id; changed = true;
            }
            else if (!request.IsDepartmentManager.Value && department.ManagerEmployeeId == employee.Id)
            {
                await DemandLeadershipPermissionAsync(actor, "WEB_DEPARTMENTS", ct);
                AuditLeadership(actor, "Department", department.Id, employee.Id, null, trace);
                department.ManagerEmployeeId = null; changed = true;
            }
        }
        var oldTeam = employee.Team;
        if (employee.TeamId != targetTeamId && oldTeam?.LeadEmployeeId == employee.Id && !request.IsTeamLead.HasValue)
            throw BusinessException.Conflict("Remove the team lead assignment before reassigning this employee.");
        if (request.IsTeamLead.HasValue)
        {
            if (request.IsTeamLead.Value && targetTeamId is null)
                throw BusinessException.Invalid("Assign the employee to a team before making them its lead.");
            var removeOld = oldTeam?.LeadEmployeeId == employee.Id && (!request.IsTeamLead.Value || employee.TeamId != targetTeamId);
            var assignNew = request.IsTeamLead.Value && targetTeam?.LeadEmployeeId != employee.Id;
            if (removeOld || assignNew) await DemandLeadershipPermissionAsync(actor, "WEB_TEAMS", ct);
            if (assignNew)
            {
                if (targetTeam is null || targetTeam.DepartmentId != employee.DepartmentId || !targetTeam.IsActive ||
                    !await db.Departments.AnyAsync(d => d.Id == employee.DepartmentId && d.IsActive, ct))
                    throw BusinessException.Invalid("Lead must belong to an active team in their active department.");
                if (targetTeam.LeadEmployeeId.HasValue) throw BusinessException.Conflict("Team already has a lead; remove the current assignment first.");
            }
            if (removeOld)
            {
                AuditLeadership(actor, "Team", oldTeam!.Id, employee.Id, null, trace);
                oldTeam.LeadEmployeeId = null; changed = true;
            }
            if (assignNew)
            {
                AuditLeadership(actor, "Team", targetTeam!.Id, null, employee.Id, trace);
                targetTeam.LeadEmployeeId = employee.Id; changed = true;
            }
        }
        return changed;
    }
    private async Task DemandLeadershipPermissionAsync(string actor, string screen, CancellationToken ct)
    {
        if (!await permissions.HasPermissionAsync(actor, screen, "UPDATE", ct)) throw BusinessException.Scope();
    }
    private void AuditLeadership(string actor, string type, int id, int? before, int? after, string trace) => db.Add(new AuditLog
    {
        ActorUserID = actor, Action = type == "Department" ? "DEPARTMENT_MANAGER_CHANGED" : "TEAM_LEAD_CHANGED",
        EntityType = type, EntityID = id.ToString(CultureInfo.InvariantCulture), CreatedAt = DateTime.UtcNow,
        BeforeJSON = JsonSerializer.Serialize(new { employeeId = before }),
        AfterJSON = JsonSerializer.Serialize(new { employeeId = after, traceId = trace })
    });
    public async Task DeactivateAsync(string actor, int id, string trace, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var entity = await FindAsync(actor, id, true, ct, action: "DELETE");
        if (entity.EmploymentStatus == "TERMINATED") throw BusinessException.Conflict("A terminated employee cannot be reactivated by deactivation.");
        if (entity.EmploymentStatus != "INACTIVE")
        {
            entity.EmploymentStatus = "INACTIVE"; Audit(actor, id, "EMPLOYEE_DEACTIVATED", trace); await db.SaveChangesAsync(ct);
            await NotifyAsync(id, "Employee record updated", "Your employee record has been updated. Open the application for details.", trace, ct);
        }
        await tx.CommitAsync(ct);
    }
    public async Task<EmployeeDto> TransferAsync(string actor, int id, DepartmentTransferRequest request, string trace, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var access = await scopes.GetAsync(actor, "WEB_EMPLOYEES", "UPDATE", ct); if (access.Scope != "ALL") throw BusinessException.Scope();
        var entity = await FindAsync(actor, id, true, ct, action: "UPDATE"); await ValidateDepartmentAsync(request.DepartmentId, ct);
        if (entity.DepartmentId == request.DepartmentId) throw BusinessException.Invalid("Employee already belongs to this department.");
        var last = await db.Set<EmployeeHistory>().Where(x => x.EmployeeID == id).OrderByDescending(x => x.EffectiveDate)
            .Select(x => (DateOnly?)x.EffectiveDate).FirstOrDefaultAsync(ct);
        if (request.EffectiveDate < entity.HireDate || request.EffectiveDate > Today || request.EffectiveDate == default || request.EffectiveDate < last)
            throw BusinessException.Invalid("EffectiveDate must be between hire date/latest history and today; future transfers require a separate scheduling workflow.");
        db.Add(new EmployeeHistory { EmployeeID = id, OldDepartmentID = entity.DepartmentId, NewDepartmentID = request.DepartmentId,
            EffectiveDate = request.EffectiveDate, Reason = request.Reason.Trim(), ChangedByUserID = actor });
        var oldTeamId = entity.TeamId; var oldDepartmentId = entity.DepartmentId;
        var targetTeam = await ValidateTeamAsync(request.TeamId, request.DepartmentId, ct);
        if (await db.Set<Department>().AnyAsync(x => x.ManagerEmployeeId == id, ct) || await db.Set<Team>().AnyAsync(x => x.LeadEmployeeId == id, ct))
            throw BusinessException.Conflict("Remove manager/lead assignments before transferring this employee.");
        entity.TeamId = request.TeamId; entity.Team = targetTeam;
        entity.DepartmentId = request.DepartmentId;
        AuditTeam(actor, entity, oldTeamId, oldDepartmentId, trace);
        Audit(actor, id, "EMPLOYEE_DEPARTMENT_CHANGED", trace);
        await db.SaveChangesAsync(ct);
        await NotifyAsync(id, "Employee record updated", "Your organization assignment has changed. Open the application for details.", trace, ct);
        var result = await WriteResultAsync(entity.Id, ct);
        await tx.CommitAsync(ct); return result;
    }
    public async Task<PageResult<EmployeeHistoryDto>> HistoryAsync(string actor, int id, PageQuery q, CancellationToken ct)
    {
        await FindAsync(actor, id, false, ct);
        var query = db.Set<EmployeeHistory>().AsNoTracking().Where(x => x.EmployeeID == id);
        return new(true, await query.CountAsync(ct), q.Page, q.PageSize, await query.OrderByDescending(x => x.EffectiveDate).ThenByDescending(x => x.ID)
            .Skip(Paging.Offset(q)).Take(q.PageSize).Select(x => new EmployeeHistoryDto(x.ID, x.EmployeeID, x.OldDepartmentID, x.NewDepartmentID,
                x.OldPositionID, x.NewPositionID, x.EffectiveDate, x.Reason, x.ChangedByUserID)).ToListAsync(ct));
    }
    public async Task<PageResult<ContractListItem>> ContractListAsync(string actor,ContractListQuery q,CancellationToken ct)
    {
        if(!await permissions.HasPermissionAsync(actor,"WEB_CONTRACTS","VIEW",ct))throw BusinessException.Scope();
        var access=await scopes.GetAsync(actor,"WEB_CONTRACTS","VIEW",ct);
        var people=access.Apply(db.Employees.AsNoTracking());
        if(q.EmployeeId.HasValue)people=people.Where(e=>e.Id==q.EmployeeId);
        if(q.DepartmentId.HasValue)people=people.Where(e=>e.DepartmentId==q.DepartmentId);
        var query=from c in db.Set<Contract>().AsNoTracking() join e in people on c.EmployeeID equals e.Id
                  select new{Contract=c,Employee=e};
        if(!string.IsNullOrWhiteSpace(q.Search))query=query.Where(x=>x.Contract.ContractNo.Contains(q.Search)||x.Employee.EmployeeCode.Contains(q.Search)||x.Employee.FullName.Contains(q.Search));
        if(!string.IsNullOrWhiteSpace(q.ContractType))query=query.Where(x=>x.Contract.ContractType==q.ContractType);
        if(q.Status!=null)query=query.Where(x=>x.Contract.Status==q.Status);
        var total=await query.CountAsync(ct);
        var data=await query.OrderByDescending(x=>x.Contract.ID).Skip(Paging.Offset(q)).Take(q.PageSize)
            .Select(x=>new ContractListItem(x.Contract.ID,x.Employee.Id,x.Employee.EmployeeCode,x.Employee.FullName,x.Employee.DepartmentId,x.Employee.Department.DepartmentName,
                x.Contract.ContractNo,x.Contract.ContractType,x.Contract.Type.Name,x.Contract.StartDate,x.Contract.EndDate,x.Contract.Status,x.Contract.AttachmentURL)).ToListAsync(ct);
        return new(true,total,q.Page,q.PageSize,data);
    }
    public async Task<PageResult<ContractDto>> ContractsAsync(string actor, int employeeId, PageQuery q, CancellationToken ct)
    {
        await FindAsync(actor, employeeId, false, ct, "WEB_CONTRACTS", "VIEW");
        var query = db.Set<Contract>().AsNoTracking().Where(x => x.EmployeeID == employeeId);
        if (!string.IsNullOrWhiteSpace(q.Search)) query = query.Where(x => x.ContractNo.Contains(q.Search));
        return new(true, await query.CountAsync(ct), q.Page, q.PageSize, await ProjectContracts(query.OrderByDescending(x => x.ID)
            .Skip(Paging.Offset(q)).Take(q.PageSize)).ToListAsync(ct));
    }
    public async Task<ContractDto> ContractAsync(string actor, int employeeId, long id, CancellationToken ct)
    {
        await FindAsync(actor, employeeId, false, ct, "WEB_CONTRACTS", "VIEW");
        return await ProjectContracts(db.Set<Contract>().AsNoTracking().Where(x => x.ID == id && x.EmployeeID == employeeId))
            .SingleOrDefaultAsync(ct) ?? throw BusinessException.Missing();
    }
    public Task<ContractDto> SaveContractAsync(string actor, int employeeId, long? id, ContractRequest request, string trace, CancellationToken ct) =>
        id.HasValue ? SaveContractTransactionAsync(actor, employeeId, id, request, trace, ct)
        : ContractCreationRetry.RunAsync(db, () => SaveContractTransactionAsync(actor, employeeId, null, request, trace, ct), ct);
    private async Task<ContractDto> SaveContractTransactionAsync(string actor, int employeeId, long? id, ContractRequest request, string trace, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var employee = await FindAsync(actor, employeeId, true, ct, "WEB_CONTRACTS", id.HasValue ? "UPDATE" : "NEW");
        if (request.StartDate == default || request.StartDate < employee.HireDate || request.EndDate < request.StartDate)
            throw BusinessException.Invalid("Contract dates are invalid or precede employee hire date.");
        if (request.Status == "ACTIVE" && (request.StartDate > Today || request.EndDate < Today))
            throw BusinessException.Invalid("An ACTIVE contract must include today.");
        if (request.Status is "EXPIRED" or "TERMINATED" && (!request.EndDate.HasValue || request.EndDate > Today))
            throw BusinessException.Invalid("A closed contract requires an EndDate no later than today.");
        if (request.AttachmentUrl is not null && (!Uri.TryCreate(request.AttachmentUrl, UriKind.Absolute, out var uri) || uri.Scheme != "https" || uri.UserInfo.Length > 0))
            throw BusinessException.Invalid("AttachmentUrl must be an absolute HTTPS URL without credentials.");
        var entity = id.HasValue ? await db.Set<Contract>().Include(x => x.Type).SingleOrDefaultAsync(x => x.ID == id && x.EmployeeID == employeeId, ct) ?? throw BusinessException.Missing() : new Contract { EmployeeID = employeeId };
        var number = entity.ContractNo;
        if (id.HasValue && request.ContractNo is not null && request.ContractNo != number)
            throw BusinessException.Invalid("ContractNo is generated by the server and cannot be changed.");
        var typeCode = request.ContractType.Trim();
        // An inactive type may remain on an existing contract, but cannot be selected anew.
        var type = await db.Set<ContractType>()
            .Where(t => t.Code == request.ContractType || t.Code == typeCode)
            .OrderBy(t => t.Code == request.ContractType ? 0 : 1).FirstOrDefaultAsync(ct)
            ?? throw BusinessException.Invalid("Contract type does not exist.");
        var retainingType = id.HasValue && entity.ContractType == type.Code;
        if (!type.IsActive && !retainingType) throw BusinessException.Invalid("An active contract type is required.");
        if (id.HasValue && entity.ContractNo == number && entity.ContractType == type.Code &&
            entity.StartDate == request.StartDate && entity.EndDate == request.EndDate && entity.Status == request.Status && entity.AttachmentURL == request.AttachmentUrl)
        {
            await tx.CommitAsync(ct); return Dto(entity);
        }
        if (id.HasValue && entity.Status is not ("DRAFT" or "ACTIVE")) throw BusinessException.Conflict("Closed contracts are immutable.");
        if (entity.Status == "ACTIVE" && request.Status is not ("ACTIVE" or "EXPIRED" or "TERMINATED")) throw BusinessException.Conflict("An ACTIVE contract cannot return to DRAFT or CANCELLED.");
        if (request.Status == "ACTIVE" && await db.Set<Contract>().AnyAsync(x => x.EmployeeID == employeeId && x.ID != id && x.Status == "ACTIVE" &&
                (!x.EndDate.HasValue || x.EndDate >= request.StartDate) && (!request.EndDate.HasValue || x.StartDate <= request.EndDate), ct))
            throw BusinessException.Conflict("ACTIVE contract dates overlap an existing ACTIVE contract.");
        if (!id.HasValue) number = await contractNumbers.NextAsync(type, ct);
        entity.ContractNo = number; entity.ContractType = type.Code; entity.Type = type; entity.StartDate = request.StartDate;
        entity.EndDate = request.EndDate; entity.Status = request.Status; entity.AttachmentURL = request.AttachmentUrl;
        if (!id.HasValue) db.Add(entity);
        await db.SaveChangesAsync(ct); Audit(actor, employeeId, id.HasValue ? "CONTRACT_UPDATED" : "CONTRACT_CREATED", trace, entity.ID);
        await db.SaveChangesAsync(ct);
        await NotifyAsync(employeeId, "Contract updated", "A contract record has been updated. Open the application for details.", trace, ct);
        await tx.CommitAsync(ct); return Dto(entity);
    }
    private void Audit(string actor, int id, string action, string trace, long? contractId = null) => db.Add(new AuditLog
    {
        ActorUserID = actor, Action = action, EntityType = contractId.HasValue ? "Contract" : "Employee",
        EntityID = (contractId ?? id).ToString(CultureInfo.InvariantCulture), CreatedAt = DateTime.UtcNow,
        AfterJSON = JsonSerializer.Serialize(new { employeeId = id, contractId, traceId = trace })
    });
    private async Task NotifyAsync(int id, string title, string content, string trace, CancellationToken ct)
    {
        var users = await db.Set<User>().AsNoTracking().Where(x => x.EmployeeId == id && x.Status == "ACTIVE").Select(x => x.UserId).ToArrayAsync(ct);
        if (users.Length == 0) return;
        await notifications.CreateInternalAsync(new CreateNotificationRequest { Title = title, Content = content,
            Targets = [new NotificationTargetRequest { Type = users.Length == 1 ? "USER" : "USERS", UserIds = users }],
            ReferenceType = "EMPLOYEE", ReferenceId = id.ToString(CultureInfo.InvariantCulture) }, "SYSTEM",
            "employee:" + id + ":" + Guid.NewGuid().ToString("N"), trace, ct);
    }
}
