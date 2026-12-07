using System.Security.Cryptography;
using HRM.API.Common;
using HRM.API.Modules.Leave.DTOs;
using HRM.API.Modules.Leave.Entities;
using HRM.API.Modules.Authorization.Entities;
using HRM.API.Modules.Approvals.Entities;
using HRM.API.Modules.System.Entities;
using Microsoft.EntityFrameworkCore;
namespace HRM.API.Modules.Leave.Services;
public sealed partial class LeaveWorkflowService {
 public const int EvidenceMaxFile=5*1024*1024,EvidenceMaxTotal=10*1024*1024,EvidenceMaxCount=5;
 private sealed record EvidenceBytes(string Name,string Type,byte[] Bytes,string Hash);
 private static async Task<EvidenceBytes[]> ReadEvidence(List<IFormFile> files,bool required,CancellationToken ct) {
  if(files.Count>EvidenceMaxCount||(required&&files.Count==0)||files.Any(f=>f.Length<=0||f.Length>EvidenceMaxFile)||files.Sum(f=>f.Length)>EvidenceMaxTotal)
   throw BusinessException.Invalid("Evidence: up to 5 images, 5 MB per image, 10 MB total per leave request.");
  var result=new List<EvidenceBytes>();
  foreach(var file in files) {
   using var buffer=new MemoryStream();await using var stream=file.OpenReadStream();
   var block=new byte[64*1024];int read;
   while((read=await stream.ReadAsync(block,ct))>0){if(buffer.Length+read>EvidenceMaxFile)throw BusinessException.Invalid("Evidence exceeds 5 MB.");await buffer.WriteAsync(block.AsMemory(0,read),ct);}
   var bytes=buffer.ToArray();var type=ImageType(bytes);
   var name=Path.GetFileName(file.FileName.Replace('\\','/'));
   if(string.IsNullOrWhiteSpace(name)||name.Length>180||name.Any(char.IsControl))throw BusinessException.Invalid("Invalid evidence filename.");
   var ext=Path.GetExtension(name).ToLowerInvariant();
   if(!(type=="image/png"&&ext==".png"||type=="image/jpeg"&&(ext==".jpg"||ext==".jpeg")||type=="image/webp"&&ext==".webp"))throw BusinessException.Invalid("Only PNG, JPEG and WebP images with matching file signatures are accepted.");
   result.Add(new(name,type,bytes,Convert.ToHexString(SHA256.HashData(bytes))));
  }
  if(result.Sum(x=>x.Bytes.Length)>EvidenceMaxTotal)throw BusinessException.Invalid("Evidence exceeds 10 MB.");
  return result.DistinctBy(x=>x.Hash).ToArray();
 }
 private static string ImageType(byte[] bytes) {
  if(bytes.Length>=20&&bytes.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10})&&bytes.AsSpan(bytes.Length-8,4).SequenceEqual("IEND"u8))return "image/png";
  if(bytes.Length>=4&&bytes[0]==255&&bytes[1]==216&&bytes[^2]==255&&bytes[^1]==217)return "image/jpeg";
  if(bytes.Length>=16&&bytes.AsSpan(0,4).SequenceEqual("RIFF"u8)&&bytes.AsSpan(8,4).SequenceEqual("WEBP"u8))return "image/webp";
  throw BusinessException.Invalid("Evidence must be a PNG, JPEG or WebP image; SVG/HTML and other files are not supported.");
 }
 private async Task AddEvidence(string actor,LeaveRequest leave,EvidenceBytes[] files,CancellationToken ct) {
  var existing=await db.Set<LeaveEvidence>().Where(e=>e.LeaveRequestId==leave.ID).Select(e=>new{e.Sha256,e.Length}).ToListAsync(ct);
  var added=files.Where(f=>!existing.Any(e=>e.Sha256==f.Hash)).ToArray();
  if(existing.Count+added.Length>EvidenceMaxCount||existing.Sum(e=>(long)e.Length)+added.Sum(e=>(long)e.Bytes.Length)>EvidenceMaxTotal)throw BusinessException.Conflict("Leave evidence quota reached (5 images / 10 MB). Existing images are retained.");
  foreach(var file in added) {
   var row=new LeaveEvidence{LeaveRequestId=leave.ID,FileName=file.Name,ContentType=file.Type,Length=file.Bytes.Length,Content=file.Bytes,Sha256=file.Hash,UploadedBy=actor,UploadedAtUtc=Now,LeaveStatusAtUpload=leave.Status};
   db.Add(row);await db.SaveChangesAsync(ct);
   // Metadata only: medical filenames/content and credentials must never enter audit logs.
   db.Add(new AuditLog{ActorUserID=actor,EntityType="LeaveEvidence",EntityID=row.ID.ToString(),Action="LEAVE_EVIDENCE_ADDED",CreatedAt=Now,AfterJSON=Json(new{leaveRequestId=leave.ID,evidenceId=row.ID,length=row.Length,statusAtUpload=leave.Status})});
  }
 }
 public async Task<WorkflowReceipt> CreateLeaveWithEvidence(string actor,LeaveWithEvidenceRequest request,CancellationToken ct) {
  await Demand(actor,Leave,"NEW",ct);var files=await ReadEvidence(request.Files,false,ct);
  return await Transaction(async()=>{var receipt=await CreateLeaveCore(actor,request,ct);var leave=await db.Set<LeaveRequest>().SingleAsync(x=>x.ID==receipt.Id,ct);await AddEvidence(actor,leave,files,ct);return receipt;},ct);
 }
 public async Task<IReadOnlyList<LeaveEvidenceView>> UploadEvidence(string actor,long id,LeaveEvidenceUpload request,CancellationToken ct) {
  await Demand(actor,Leave,"UPDATE",ct);var files=await ReadEvidence(request.Files,true,ct);
  return await Transaction<IReadOnlyList<LeaveEvidenceView>>(async()=>{
   await Demand(actor,Leave,"UPDATE",ct);
   await db.Set<LeaveRequest>().Where(x=>x.ID==id).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Version,x=>x.Version),ct);
   var leave=await db.Set<LeaveRequest>().SingleOrDefaultAsync(x=>x.ID==id,ct)??throw BusinessException.Missing();
   if(!await db.Set<User>().AnyAsync(u=>u.UserId==actor&&u.Status=="ACTIVE"&&u.EmployeeId==leave.EmployeeID,ct))throw BusinessException.Missing();
   if(leave.Status is not ("PENDING" or "APPROVED"))throw BusinessException.Conflict("Evidence may only be added to PENDING or APPROVED leave requests.");
   await AddEvidence(actor,leave,files,ct);return await EvidenceMetadata(id,ct);
  },ct);
 }
 private async Task DemandEvidenceRead(string actor,long id,CancellationToken ct) {
  var employee=await db.Set<LeaveRequest>().Where(x=>x.ID==id).Select(x=>(int?)x.EmployeeID).SingleOrDefaultAsync(ct)??throw BusinessException.Missing();
  if(await permissions.HasPermissionAsync(actor,Leave,"VIEW",ct)) {
   if(await db.Set<User>().AnyAsync(u=>u.UserId==actor&&u.Status=="ACTIVE"&&u.EmployeeId==employee,ct))return;
   var access=await scopes.GetAsync(actor,Leave,"VIEW",ct,allowEmptyScope:true);
   if(await access.Apply(db.Employees).AnyAsync(e=>e.Id==employee,ct))return;
  }
  if(await permissions.HasPermissionAsync(actor,Approvals,"VIEW",ct)) {
   var approval=await db.Set<ApprovalRequest>().Where(a=>a.ReferenceID==id&&a.EmployeeId==employee&&(a.RequestType=="LEAVE"||a.RequestType=="LEAVE_CANCELLATION")).OrderByDescending(x=>x.ID).Select(x=>(long?)x.ID).FirstOrDefaultAsync(ct);
   if(approval.HasValue){await approvals.ApprovalGet(actor,approval.Value,ct);return;}
  }
  throw BusinessException.Missing();
 }
 private async Task<IReadOnlyList<LeaveEvidenceView>> EvidenceMetadata(long id,CancellationToken ct)=>await db.Set<LeaveEvidence>().AsNoTracking().Where(x=>x.LeaveRequestId==id).OrderBy(x=>x.ID).Select(x=>new LeaveEvidenceView(x.ID,x.FileName,x.ContentType,x.Length,x.UploadedBy,DateTime.SpecifyKind(x.UploadedAtUtc,DateTimeKind.Utc),x.LeaveStatusAtUpload)).ToListAsync(ct);
 public async Task<IReadOnlyList<LeaveEvidenceView>> EvidenceList(string actor,long id,CancellationToken ct){await DemandEvidenceRead(actor,id,ct);return await EvidenceMetadata(id,ct);}
 public async Task<LeaveEvidence> EvidenceFile(string actor,long id,long evidenceId,CancellationToken ct){await DemandEvidenceRead(actor,id,ct);return await db.Set<LeaveEvidence>().AsNoTracking().SingleOrDefaultAsync(x=>x.ID==evidenceId&&x.LeaveRequestId==id,ct)??throw BusinessException.Missing();}
}
