using System.ComponentModel.DataAnnotations;
using HRM.API.Common;
namespace HRM.API.Modules.Employees.DTOs;
public sealed class ContractListQuery:PageQuery {
 [Range(1,int.MaxValue)] public int? EmployeeId {get;set;}
 [Range(1,int.MaxValue)] public int? DepartmentId {get;set;}
 [MaxLength(30)] public string? ContractType {get;set;}
 [RegularExpression("^(DRAFT|ACTIVE|EXPIRED|TERMINATED|CANCELLED)$")] public string? Status {get;set;}
}
public sealed record ContractListItem(long Id,int EmployeeId,string EmployeeCode,string EmployeeName,int DepartmentId,string DepartmentName,
 string ContractNo,string ContractType,string ContractTypeName,DateOnly StartDate,DateOnly? EndDate,string Status,string? AttachmentUrl);
