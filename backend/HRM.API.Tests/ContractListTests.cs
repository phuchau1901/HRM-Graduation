using System.Net;
using System.Net.Http.Json;
using HRM.API.Common;
using HRM.API.Data;
using HRM.API.Modules.Authorization.Entities;
using HRM.API.Modules.Employees.DTOs;
using HRM.API.Modules.Employees.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Harness=HRM.API.Tests.EmployeeApiTests.Harness;
namespace HRM.API.Tests;
public sealed class ContractListTests {
 private static async Task Seed(Harness h) {
  using var services=h.App.Services.CreateScope();var db=services.ServiceProvider.GetRequiredService<AppDbContext>();
  db.Add(new ContractType{Code="LIST",Name="Fixed term",Prefix="HD"});await db.SaveChangesAsync();
  foreach(var (employee,no,status) in new[]{(h.Self,"LIST-SELF-1","ACTIVE"),(h.Self,"LIST-SELF-2","EXPIRED"),(h.Peer,"LIST-PEER","DRAFT"),(h.Other,"LIST-OTHER","ACTIVE")})
   db.Add(new Contract{EmployeeID=employee,ContractNo=no,ContractType="LIST",StartDate=new(2026,1,1),Status=status});
  await db.SaveChangesAsync();
 }
 [Theory]
 [InlineData("ALL",4)]
 [InlineData("DEPARTMENT",3)]
 [InlineData("SELF",2)]
 public async Task ScopedContractListReturnsEmployeeMetadataWithoutEmployeeViewPermission(string scope,int expected) {
  await using var h=await Harness.Create(scope);await Seed(h);
  using(var services=h.App.Services.CreateScope()){var db=services.ServiceProvider.GetRequiredService<AppDbContext>();await db.RoleDetails.Where(x=>db.Screens.Any(s=>s.ID==x.ScreenID&&s.Code=="WEB_EMPLOYEES")).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.CanView,"N"));}
  var response=await h.Client.GetFromJsonAsync<PageResult<ContractListItem>>("/api/contracts?page=1&pageSize=30");
  Assert.True(response!.Success);Assert.Equal(expected,response.Total);Assert.Equal(expected,response.Data.Count);
  Assert.All(response.Data,c=>{Assert.NotEmpty(c.EmployeeCode);Assert.NotEmpty(c.EmployeeName);Assert.NotEmpty(c.DepartmentName);Assert.Equal("Fixed term",c.ContractTypeName);});
  if(scope!="ALL")Assert.DoesNotContain(response.Data,c=>c.EmployeeId==h.Other);
  if(scope=="SELF")Assert.All(response.Data,c=>Assert.Equal(h.Self,c.EmployeeId));
 }
 [Fact] public async Task PagingSearchAndFiltersAreAppliedBeforeCountAndOutsideScopeReturnsEmpty() {
  await using var h=await Harness.Create("DEPARTMENT");await Seed(h);
  var first=(await h.Client.GetFromJsonAsync<PageResult<ContractListItem>>("/api/contracts?page=1&pageSize=2"))!;
  var second=(await h.Client.GetFromJsonAsync<PageResult<ContractListItem>>("/api/contracts?page=2&pageSize=2"))!;
  Assert.Equal(3,first.Total);Assert.Equal(2,first.Data.Count);Assert.Single(second.Data);Assert.Empty(first.Data.Select(x=>x.Id).Intersect(second.Data.Select(x=>x.Id)));
  var filtered=(await h.Client.GetFromJsonAsync<PageResult<ContractListItem>>($"/api/contracts?employeeId={h.Self}&status=ACTIVE&contractType=LIST&search=LIST-SELF"))!;Assert.Equal(1,filtered.Total);
  var byCode=(await h.Client.GetFromJsonAsync<PageResult<ContractListItem>>("/api/contracts?search=E2"))!;Assert.Equal(h.Peer,Assert.Single(byCode.Data).EmployeeId);
  var outside=(await h.Client.GetFromJsonAsync<PageResult<ContractListItem>>($"/api/contracts?departmentId={h.OtherDepartment}"))!;Assert.Equal(0,outside.Total);Assert.Empty(outside.Data);
  Assert.Equal(HttpStatusCode.BadRequest,(await h.Client.GetAsync("/api/contracts?status=INVALID")).StatusCode);
 }
 [Fact] public async Task ContractViewIsRequiredAndExistingStatisticsAndEmployeeRoutesRemainAvailable() {
  await using var h=await Harness.Create("ALL");await Seed(h);
  Assert.Equal(HttpStatusCode.OK,(await h.Client.GetAsync("/api/contracts/statistics")).StatusCode);
  Assert.Equal(HttpStatusCode.OK,(await h.Client.GetAsync($"/api/employees/{h.Self}/contracts")).StatusCode);
  using(var services=h.App.Services.CreateScope()){var db=services.ServiceProvider.GetRequiredService<AppDbContext>();await db.RoleDetails.Where(x=>db.Screens.Any(s=>s.ID==x.ScreenID&&s.Code=="WEB_CONTRACTS")).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.CanView,"N"));}
  Assert.Equal(HttpStatusCode.Forbidden,(await h.Client.GetAsync("/api/contracts")).StatusCode);
  h.Client.DefaultRequestHeaders.Authorization=null;Assert.Equal(HttpStatusCode.Unauthorized,(await h.Client.GetAsync("/api/contracts")).StatusCode);
 }
}
