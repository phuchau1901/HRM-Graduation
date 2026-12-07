namespace HRM.API.Modules.Leave.Entities;
public sealed class LeaveEvidence {
 public long ID {get;set;} public long LeaveRequestId {get;set;}
 public string FileName {get;set;}="";public string ContentType {get;set;}="";
 public int Length {get;set;} public byte[] Content {get;set;}=[];
 public string Sha256 {get;set;}="";public string UploadedBy {get;set;}="";
 public DateTime UploadedAtUtc {get;set;} public string LeaveStatusAtUpload {get;set;}="";
}
