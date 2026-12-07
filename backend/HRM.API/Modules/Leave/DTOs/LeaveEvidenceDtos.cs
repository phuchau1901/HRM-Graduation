using System.ComponentModel.DataAnnotations;
namespace HRM.API.Modules.Leave.DTOs;
public sealed class LeaveWithEvidenceRequest:LeaveCreateRequest {
 [MaxLength(5)] public List<IFormFile> Files {get;set;}=[];
}
public sealed class LeaveEvidenceUpload {
 [Required,MinLength(1),MaxLength(5)] public List<IFormFile> Files {get;set;}=[];
}
public sealed record LeaveEvidenceView(long Id,string FileName,string ContentType,int Length,string UploadedBy,DateTime UploadedAtUtc,string LeaveStatusAtUpload);
