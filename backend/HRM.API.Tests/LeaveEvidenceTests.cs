using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HRM.API.Data;
using HRM.API.Modules.Leave.Entities;
using HRM.API.Modules.Leave.DTOs;
using HRM.API.Modules.Authorization.Entities;
using HRM.API.Modules.System.Entities;
using HRM.API.Modules.Approvals.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Fixture=HRM.API.Tests.LeaveWorkflowTests.Fixture;
namespace HRM.API.Tests;
public sealed class LeaveEvidenceTests {
 private static byte[] Png()=>Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+a8hoAAAAASUVORK5CYII=");
 private static MultipartFormDataContent Form(byte[]? bytes=null,string name="receipt.png",bool create=false) {
  var form=new MultipartFormDataContent();var file=new ByteArrayContent(bytes??Png());file.Headers.ContentType=new("image/png");form.Add(file,"files",name);
  if(create){form.Add(new StringContent("1"),"leaveTypeId");form.Add(new StringContent("2026-11-23"),"fromDate");form.Add(new StringContent("2026-11-23"),"toDate");form.Add(new StringContent("Medical evidence"),"reason");}return form;
 }
 private static async Task<WorkflowReceipt> Create(Fixture f) {
  var r=await f.H.Client.PostAsJsonAsync("/api/leave-requests",f.LeaveBody("2026-11-23","2026-11-23"));r.EnsureSuccessStatusCode();return (await r.Content.ReadFromJsonAsync<WorkflowReceipt>())!;
 }
 private static async Task<LeaveEvidenceView[]> List(Fixture f,long id) {
  var response=await f.H.Client.GetAsync($"/api/leave-requests/{id}/evidence");Assert.True(response.IsSuccessStatusCode,f.H.App.LastException?.ToString()??await response.Content.ReadAsStringAsync());
  var body=await response.Content.ReadFromJsonAsync<JsonElement>();return body.GetProperty("data").Deserialize<LeaveEvidenceView[]>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
 }
 [Fact] public async Task MultipartCreateStoresEvidenceWithLeaveAndMetadataOnlyAudit() {
  await using var f=await Fixture.Create();using var form=Form(create:true);
  var response=await f.H.Client.PostAsync("/api/leave-requests/with-evidence",form);Assert.Equal(HttpStatusCode.Created,response.StatusCode);
  var receipt=(await response.Content.ReadFromJsonAsync<WorkflowReceipt>())!;var image=Assert.Single(await List(f,receipt.Id));
  Assert.Equal("PENDING",image.LeaveStatusAtUpload);Assert.Equal("api-user",image.UploadedBy);Assert.Equal(DateTimeKind.Utc,image.UploadedAtUtc.Kind);
  var download=await f.H.Client.GetAsync($"/api/leave-requests/{receipt.Id}/evidence/{image.Id}/file");Assert.Equal(Png(),await download.Content.ReadAsByteArrayAsync());Assert.Equal("nosniff",download.Headers.GetValues("X-Content-Type-Options").Single());Assert.Contains("attachment",download.Content.Headers.ContentDisposition!.ToString());
  using var scope=f.H.App.Services.CreateScope();var db=scope.ServiceProvider.GetRequiredService<AppDbContext>();
  var audit=await db.Set<AuditLog>().SingleAsync(x=>x.Action=="LEAVE_EVIDENCE_ADDED");Assert.DoesNotContain("receipt.png",audit.AfterJSON);Assert.DoesNotContain(Convert.ToBase64String(Png()),audit.AfterJSON);
 }
 [Fact] public async Task OwnerCanSupplementApprovedLeaveWithoutScopeOrChangingBalanceAndDuplicateRetryIsIdempotent() {
  await using var f=await Fixture.Create();var receipt=await Create(f);await f.ApproveAll(receipt.ApprovalId);
  long version;decimal used;
  using(var scope=f.H.App.Services.CreateScope()) {
   var db=scope.ServiceProvider.GetRequiredService<AppDbContext>();version=(await db.Set<LeaveRequest>().SingleAsync(x=>x.ID==receipt.Id)).Version;used=(await db.Set<LeaveBalance>().SingleAsync(x=>x.EmployeeID==f.H.Self)).UsedDays;
   await db.Set<RoleScreenAction>().Where(x=>db.Screens.Any(s=>s.ID==x.ScreenID&&s.Code=="WEB_LEAVE_REQUESTS")&&x.ActionCode=="UPDATE").ExecuteDeleteAsync();
  }
  for(var i=0;i<2;i++){using var form=Form();var response=await f.H.Client.PostAsync($"/api/leave-requests/{receipt.Id}/evidence",form);Assert.Equal(HttpStatusCode.OK,response.StatusCode);}
  Assert.Equal("APPROVED",Assert.Single(await List(f,receipt.Id)).LeaveStatusAtUpload);
  using var check=f.H.App.Services.CreateScope();var context=check.ServiceProvider.GetRequiredService<AppDbContext>();var leave=await context.Set<LeaveRequest>().SingleAsync(x=>x.ID==receipt.Id);
  Assert.Equal("APPROVED",leave.Status);Assert.Equal(version,leave.Version);Assert.Equal(used,(await context.Set<LeaveBalance>().SingleAsync(x=>x.EmployeeID==f.H.Self)).UsedDays);
  Assert.Equal(1,await context.Set<AuditLog>().CountAsync(x=>x.Action=="LEAVE_EVIDENCE_ADDED"));
 }
 [Fact] public async Task ApproverCanReadWithoutLeaveViewButCannotUploadForSenderAndCrossRequestIdIsRejected() {
  await using var f=await Fixture.Create();var receipt=await Create(f);using(var form=Form())(await f.H.Client.PostAsync($"/api/leave-requests/{receipt.Id}/evidence",form)).EnsureSuccessStatusCode();
  var image=Assert.Single(await List(f,receipt.Id));using var lead=await f.As("lead");
  Assert.Equal(HttpStatusCode.OK,(await lead.GetAsync($"/api/leave-requests/{receipt.Id}/evidence")).StatusCode);
  Assert.Equal(HttpStatusCode.OK,(await lead.GetAsync($"/api/leave-requests/{receipt.Id}/evidence/{image.Id}/file")).StatusCode);
  using(var form=Form())Assert.Equal(HttpStatusCode.Forbidden,(await lead.PostAsync($"/api/leave-requests/{receipt.Id}/evidence",form)).StatusCode);
  Assert.Equal(HttpStatusCode.NotFound,(await lead.GetAsync($"/api/leave-requests/{receipt.Id+999}/evidence/{image.Id}/file")).StatusCode);
  using(var scope=f.H.App.Services.CreateScope()) {
   var db=scope.ServiceProvider.GetRequiredService<AppDbContext>();await db.Employees.Where(e=>e.Id==f.H.Peer).ExecuteUpdateAsync(s=>s.SetProperty(e=>e.DepartmentId,f.H.OtherDepartment).SetProperty(e=>e.TeamId,(int?)null));
  }
  Assert.Equal(HttpStatusCode.NotFound,(await lead.GetAsync($"/api/leave-requests/{receipt.Id}/evidence/{image.Id}/file")).StatusCode);
 }
 [Fact] public async Task FakeImagesOversizeAndNonOwnerUploadsDoNotWriteFiles() {
  await using var f=await Fixture.Create();var receipt=await Create(f);
  foreach(var bytes in new[]{"<svg onload='alert(1)'/>"u8.ToArray(),new byte[5*1024*1024+1]}) {
   using var form=Form(bytes);Assert.Equal(HttpStatusCode.BadRequest,(await f.H.Client.PostAsync($"/api/leave-requests/{receipt.Id}/evidence",form)).StatusCode);
  }
  using(var form=Form(name:"wrong.jpg"))Assert.Equal(HttpStatusCode.BadRequest,(await f.H.Client.PostAsync($"/api/leave-requests/{receipt.Id}/evidence",form)).StatusCode);
  using(var scope=f.H.App.Services.CreateScope()) {
   var db=scope.ServiceProvider.GetRequiredService<AppDbContext>();await db.Set<User>().Where(u=>u.UserId=="api-user").ExecuteUpdateAsync(s=>s.SetProperty(u=>u.EmployeeId,(int?)f.H.Other));
  }
  using(var form=Form())Assert.Equal(HttpStatusCode.NotFound,(await f.H.Client.PostAsync($"/api/leave-requests/{receipt.Id}/evidence",form)).StatusCode);
  using var check=f.H.App.Services.CreateScope();Assert.Empty(await check.ServiceProvider.GetRequiredService<AppDbContext>().Set<LeaveEvidence>().ToListAsync());
 }
 [Theory]
 [InlineData("REJECTED")]
 [InlineData("CANCELLED")]
 [InlineData("CANCELLATION_PENDING")]
 public async Task ClosedOrCancellingLeaveCannotReceiveNewEvidence(string status) {
  await using var f=await Fixture.Create();var receipt=await Create(f);
  using(var scope=f.H.App.Services.CreateScope()){var db=scope.ServiceProvider.GetRequiredService<AppDbContext>();await db.Set<LeaveRequest>().Where(x=>x.ID==receipt.Id).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,status));}
  using var form=Form();Assert.Equal(HttpStatusCode.Conflict,(await f.H.Client.PostAsync($"/api/leave-requests/{receipt.Id}/evidence",form)).StatusCode);
  Assert.Empty(await List(f,receipt.Id));
 }
 [Fact] public async Task TooManyImagesAreRejectedBeforeAnyWrites() {
  await using var f=await Fixture.Create();var receipt=await Create(f);using var form=new MultipartFormDataContent();
  for(var i=0;i<6;i++)form.Add(new ByteArrayContent(Png()),"files",$"receipt-{i}.png");
  Assert.Equal(HttpStatusCode.BadRequest,(await f.H.Client.PostAsync($"/api/leave-requests/{receipt.Id}/evidence",form)).StatusCode);Assert.Empty(await List(f,receipt.Id));
 }
 [Fact] public async Task FailedWorkflowRollsBackLeaveBalanceAndEvidenceTogether() {
  await using var f=await Fixture.Create();
  using(var scope=f.H.App.Services.CreateScope()) {var db=scope.ServiceProvider.GetRequiredService<AppDbContext>();await db.Set<SystemSetting>().Where(x=>x.Key==ApprovalWorkflowService.SettingsKey).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.JsonValue,"[]"));}
  using var form=Form(create:true);Assert.Equal(HttpStatusCode.Conflict,(await f.H.Client.PostAsync("/api/leave-requests/with-evidence",form)).StatusCode);
  using var check=f.H.App.Services.CreateScope();var context=check.ServiceProvider.GetRequiredService<AppDbContext>();Assert.Empty(await context.Set<LeaveEvidence>().ToListAsync());Assert.Empty(await context.Set<LeaveRequest>().ToListAsync());Assert.Equal(0,(await context.Set<LeaveBalance>().SingleAsync(x=>x.EmployeeID==f.H.Self)).ReservedDays);
 }
}
