import test from 'node:test';
import assert from 'node:assert/strict';
import {qrSessionTabs,qrSessionRows,mountQrSessions} from '../assets/js/pages/administration/qr-sessions.js';
import {systemSettingTabs} from '../assets/js/pages/administration/system-settings/system-settings.js';
import {roleMenuGroups} from '../assets/js/pages/administration/roles.js';
import {screenRoutes,screenAllowed} from '../assets/js/permissions.js';
import {getPath,nav} from '../assets/js/router.js';
import {apiQrSessions,login,apiLogout} from '../assets/js/api/client.js';
const account=codes=>({permissions:codes.map(code=>({platform:'WEB',code,canView:'Y'}))});
test('attendance settings move under QR sessions without granting system configuration from QR VIEW',()=>{
 assert.equal(systemSettingTabs.attendance,undefined);
 assert.deepEqual(qrSessionTabs(account(['WEB_QR_SESSIONS'])),{qr:'QR chấm công'});
 assert.deepEqual(qrSessionTabs(account(['WEB_SYSTEM_SETTINGS'])),{attendance:'Chấm công'});
 assert.deepEqual(Object.keys(qrSessionTabs(account(['WEB_QR_SESSIONS','WEB_SYSTEM_SETTINGS']))),['qr','attendance']);
 assert.deepEqual(screenRoutes['/admin/qr-sessions'],['WEB_QR_SESSIONS','WEB_SYSTEM_SETTINGS']);
 const admin=roleMenuGroups([{id:1,code:'WEB_SYSTEM_SETTINGS',platform:'WEB'},{id:2,code:'WEB_QR_SESSIONS',platform:'WEB'}]).find(group=>group.name==='Administration');
 assert.ok(!admin.subgroups.find(group=>group.name==='System Settings').entries.some(item=>item.menuKey==='system/attendance'));
 const entries=admin.subgroups.find(group=>group.name==='QR chấm công').entries;
 assert.ok(entries.some(item=>item.code==='WEB_SYSTEM_SETTINGS'&&item.menuKey==='system/attendance'));assert.ok(entries.some(item=>item.code==='WEB_QR_SESSIONS'));
});
test('QR session screen uses a readable route and redirects old screen-code and settings links',()=>{
 assert.ok(nav.find(group=>group.name==='Administration').children.some(([,route])=>route==='/admin/qr-sessions'));
 const previous=globalThis.location,calls=[];try{
 globalThis.location={hash:'#/screens/WEB_QR_SESSIONS',replace:value=>calls.push(value)};assert.equal(getPath(),'/admin/qr-sessions');assert.equal(calls.at(-1),'#/admin/qr-sessions');
 globalThis.location.hash='#/admin/settings?tab=attendance';assert.equal(getPath(),'/admin/qr-sessions');assert.equal(calls.at(-1),'#/admin/qr-sessions?tab=attendance');
 }finally{if(previous===undefined)delete globalThis.location;else globalThis.location=previous;}
});
test('QR session history uses authenticated metadata pagination and labels expired ACTIVE sessions as expired',async()=>{
 const previous=globalThis.fetch,calls=[];
 try{globalThis.fetch=async(url,options)=>{calls.push({url:new URL(url,'http://local'),options});return {ok:true,json:async()=>url.endsWith('/login')?{accessToken:'qr-admin',user:{userId:'viewer'},...account(['WEB_QR_SESSIONS'])}:{success:true,total:0,data:[]}};};
 await login('viewer','fixture');assert.equal(screenAllowed('/admin/qr-sessions'),true);await apiQrSessions(2);assert.equal(calls.at(-1).url.pathname,'/api/qr-sessions');assert.equal(calls.at(-1).url.searchParams.get('page'),'2');assert.equal(calls.at(-1).options.headers.get('Authorization'),'Bearer qr-admin');assert.equal(calls.at(-1).options.cache,'no-store');
 const html=qrSessionRows([{id:7,locationCode:'<img>',status:'ACTIVE',validFromUtc:'2026-12-07T02:00:00Z',expiresAtUtc:'2026-12-07T02:01:00Z'}],Date.parse('2026-12-07T03:00:00Z'));assert.match(html,/Hết hạn/);assert.match(html,/&lt;img&gt;/);assert.ok(!html.includes('token'));
 }finally{apiLogout();globalThis.fetch=previous;}
});
test('QR admin without either view permission never loads metadata or settings',()=>{
 const root={innerHTML:''},previous=globalThis.fetch;let calls=0;try{globalThis.fetch=()=>{calls++;};mountQrSessions(root);assert.equal(calls,0);assert.match(root.innerHTML,/chưa có quyền/);}finally{globalThis.fetch=previous;}
});
