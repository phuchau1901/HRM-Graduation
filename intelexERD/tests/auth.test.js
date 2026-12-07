import test from 'node:test';
import assert from 'node:assert/strict';
globalThis.localStorage={data:new Map(),getItem(k){return this.data.get(k)||null;},setItem(k,v){this.data.set(k,v);},removeItem(k){this.data.delete(k);}};
const api=await import('../assets/js/api/client.js');
const scope=await import('../assets/js/permissions.js');
const response={accessToken:'test-token',expiresAtUtc:'2099-01-01T00:00:00Z',user:{userId:'employee'},roles:[{code:'ADMIN'}],permissions:[{code:'WEB_EMPLOYEES',platform:'WEB',canView:'Y',canNew:'N'},{code:'WEB_USERS',platform:'WEB',canView:'N'}]};
test('login preserves response, sends credentials and uses Bearer for authenticated requests',async()=>{
 const calls=[];globalThis.fetch=async(url,options)=>{calls.push({url,options});return {ok:true,json:async()=>response};};
 assert.deepEqual(await api.login('employee','secret'),response);
 assert.deepEqual(JSON.parse(calls[0].options.body),{userId:'employee',password:'secret'});
 assert.equal(calls[0].options.headers.has('Authorization'),false);
 assert.deepEqual(JSON.parse(localStorage.getItem('intelex-erp-api-session:v1')),response);
 await api.me();assert.equal(calls[1].options.headers.get('Authorization'),'Bearer test-token');
 assert.equal(scope.routeAllowed({}, {role:'Dev'},'/hr/employees'),true);
 assert.equal(scope.routeAllowed({}, {role:'Admin'},'/admin/users'),false);
 assert.equal(scope.screenAllowed('/hr/employees','canNew'),false);
 assert.equal(scope.screenAllowed('/unknown'),false);
 assert.equal(scope.screenAllowed('/hr/employees/42'),true);
 globalThis.fetch=async()=>({ok:false,status:401,json:async()=>({message:'Phiên không hợp lệ'})});
 await assert.rejects(api.me(),/Phiên không hợp lệ/);assert.equal(api.apiSession(),null);
 assert.equal(localStorage.getItem('intelex-erp-api-session:v1'),null);
});
test('invalid login response never creates a session',async()=>{
 globalThis.fetch=async()=>({ok:true,json:async()=>({user:{}})});
 await assert.rejects(api.login('x','y'),/không hợp lệ/);assert.equal(api.apiSession(),null);
});

test('ADMIN without Team/Project VIEW cannot see groups or open any nested route, even with stale demo Admin identity',async()=>{
 const {mainNavigation}=await import('../assets/js/router.js');
 globalThis.fetch=async()=>({ok:true,json:async()=>({...response,permissions:[]})});await api.login('admin','fixture');
 for(const path of ['/team/overview','/team/members','/team/tasks','/team/attendance','/team/leave','/team/workload','/team/reports','/projects','/projects/tasks','/projects/milestones','/projects/members','/projects/workload','/projects/timeline','/projects/reports','/projects/prj-1','/team/unknown'])assert.equal(scope.routeAllowed({}, {role:'Admin'},path),false,path);
 assert.ok(!mainNavigation().some(group=>['Team Management','Project Management'].includes(group.name)));
 api.apiLogout();
});
test('live permissions replace cached login grants, honor VIEW and keep only assigned Team/Project tabs',async()=>{
 const {mainNavigation}=await import('../assets/js/router.js');const grants=[{platform:'WEB',code:'WEB_TEAM_MEMBERS',canView:'Y'},{platform:'WEB',code:'WEB_PROJECTS',canView:'N',canUpdate:'Y'}],calls=[];
 globalThis.fetch=async(url,options)=>{calls.push({url,options});return {ok:true,json:async()=>url.endsWith('/login')?{...response,permissions:[{platform:'WEB',code:'WEB_TEAM_OVERVIEW',canView:'Y'},{platform:'WEB',code:'WEB_PROJECTS',canView:'Y'}]}:grants};};
 await api.login('admin','fixture');assert.equal(scope.screenAllowed('/projects'),true);
 await api.refreshSessionPermissions();assert.equal(scope.screenAllowed('/projects'),false);assert.equal(scope.screenAllowed('/team/overview'),false);assert.equal(scope.screenAllowed('/team/members'),true);
 assert.deepEqual(mainNavigation().find(group=>group.name==='Team Management').children,[['Team Members','/team/members']]);assert.ok(!mainNavigation().some(group=>group.name==='Project Management'));
 assert.equal(calls.at(-1).options.cache,'no-store');assert.deepEqual(JSON.parse(localStorage.getItem('intelex-erp-api-session:v1')).permissions,grants);api.apiLogout();
});
test('failed or malformed live permission checks clear cached rights instead of falling back to ADMIN',async()=>{
 for(const result of ['offline','malformed']){
 globalThis.fetch=async()=>({ok:true,json:async()=>({...response,permissions:[{platform:'WEB',code:'WEB_PROJECTS',canView:'Y'}]})});await api.login('admin','fixture');
 globalThis.fetch=async()=>{if(result==='offline')throw Error('offline');return {ok:true,json:async()=>({permissions:[]})};};
 await assert.rejects(api.refreshSessionPermissions());assert.deepEqual(api.apiSession().permissions,[]);assert.equal(scope.routeAllowed({}, {role:'Admin'},'/projects'),false);
 }api.apiLogout();
});
test('late permission refresh from an old login cannot overwrite a newer account',async()=>{
 globalThis.fetch=async()=>({ok:true,json:async()=>response});await api.login('old','fixture');
 let resolve;globalThis.fetch=()=>new Promise(r=>{resolve=r;});const waiting=api.refreshSessionPermissions();
 const next={...response,accessToken:'different-token',user:{userId:'new'},permissions:[]};globalThis.fetch=async()=>({ok:true,json:async()=>next});await api.login('new','fixture');
 resolve({ok:true,json:async()=>[{platform:'WEB',code:'WEB_PROJECTS',canView:'Y'}]});await waiting;assert.equal(api.apiSession().user.userId,'new');assert.deepEqual(api.apiSession().permissions,[]);api.apiLogout();
});
