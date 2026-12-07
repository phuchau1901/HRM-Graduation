import test from 'node:test';
import assert from 'node:assert/strict';
import {apiAttendanceQrDisplay,apiSession,login,apiLogout} from '../assets/js/api/client.js';
import {attendanceQrData,attendanceQrRemaining} from '../assets/js/components/attendance-qr.js';
const qr={session:{id:7,locationCode:'HQ',status:'ACTIVE',validFromUtc:'2026-12-07T02:00:00Z',expiresAtUtc:'2026-12-07T02:01:00Z'},token:'qr-token-fixture'};
test('QR payload contains exactly the API session and token; metadata dates and active state are validated',()=>{
 assert.deepEqual(attendanceQrData(qr).payload,{qrSessionId:7,qrToken:'qr-token-fixture'});
 assert.equal(attendanceQrRemaining(attendanceQrData(qr).expiresAt,Date.parse('2026-12-07T02:00:30Z')),30);
 assert.equal(attendanceQrRemaining(attendanceQrData(qr).expiresAt,Date.parse('2026-12-07T02:02:00Z')),0);
 for(const value of [{...qr,token:''},{...qr,session:{...qr.session,id:0}},{...qr,session:{...qr.session,status:'EXPIRED'}},{...qr,session:{...qr.session,expiresAtUtc:'invalid'}},{...qr,session:{...qr.session,expiresAtUtc:qr.session.validFromUtc}}])assert.throws(()=>attendanceQrData(value));
});
test('display QR is anonymous even for logged-in users, uses GET/no-store, and never requires QR admin grants',async()=>{
 const previous=globalThis.fetch,calls=[],signal=new AbortController().signal;
 try{globalThis.fetch=async(url,options)=>{calls.push({url:new URL(url,'http://local'),options});return {ok:true,json:async()=>url.endsWith('/login')?{accessToken:'jwt-fixture',user:{userId:'viewer'},permissions:[]}:qr};};
 await apiAttendanceQrDisplay();assert.equal(calls.at(-1).options.headers.has('Authorization'),false);
 await login('viewer','fixture');await apiAttendanceQrDisplay({locationCode:' HQ & BRANCH ',lifetimeSeconds:60,employeeId:99},signal);
 const {url,options}=calls.at(-1);assert.equal(url.pathname,'/api/qr-sessions/display');assert.equal(url.searchParams.get('locationCode'),'HQ & BRANCH');assert.equal(url.searchParams.get('lifetimeSeconds'),'60');assert.equal(url.searchParams.has('employeeId'),false);assert.equal(options.headers.has('Authorization'),false);assert.equal(options.cache,'no-store');assert.equal(options.signal,signal);assert.equal(options.anonymous,undefined);assert.equal(options.body,undefined);assert.equal(options.method||'GET','GET');
 globalThis.fetch=async()=>({ok:false,status:401,json:async()=>({message:'public display unavailable'})});await assert.rejects(apiAttendanceQrDisplay(),/public display unavailable/);assert.equal(apiSession().user.userId,'viewer');
 globalThis.fetch=async()=>({ok:false,status:409,json:async()=>({message:'Choose a location'})});await assert.rejects(apiAttendanceQrDisplay(),/Choose a location/);
 assert.throws(()=>apiAttendanceQrDisplay({lifetimeSeconds:5}));assert.throws(()=>apiAttendanceQrDisplay({lifetimeSeconds:301}));
 }finally{apiLogout();globalThis.fetch=previous;}
});

test('locations loads the public code/name catalog without an Authorization header',async()=>{
 const {apiAttendanceQrLocations}=await import('../assets/js/api/client.js');
 const {attendanceQrLocationsData}=await import('../assets/js/components/attendance-qr.js');
 const previous=globalThis.fetch,calls=[],data=[{code:'HQ',name:'Văn phòng'},{code:'BRANCH',name:'Chi nhánh'}];
 try{globalThis.fetch=async(url,options)=>{calls.push({url,options});return {ok:true,json:async()=>url.endsWith('/login')?{accessToken:'jwt-fixture',user:{userId:'viewer'},permissions:[]}:{success:true,data}};};
 await login('viewer','fixture');assert.deepEqual(attendanceQrLocationsData(await apiAttendanceQrLocations()),data);
 assert.ok(calls.at(-1).url.endsWith('/api/qr-sessions/locations'));assert.equal(calls.at(-1).options.headers.has('Authorization'),false);assert.equal(calls.at(-1).options.cache,'no-store');
 assert.deepEqual(attendanceQrLocationsData({success:true,data:[]}),[]);
 for(const value of [{success:false,data},{success:true,data:[{code:'HQ'}]},{success:true,data:[data[0],data[0]]}])assert.throws(()=>attendanceQrLocationsData(value));
 }finally{apiLogout();globalThis.fetch=previous;}
});
test('time bar decreases across the full API session and turns urgent only for the final five seconds',async()=>{
 const {attendanceQrTimeState}=await import('../assets/js/components/attendance-qr.js');
 assert.deepEqual(attendanceQrTimeState(0,60000,0),{remaining:60,percent:100,urgent:false});
 assert.deepEqual(attendanceQrTimeState(0,60000,30000),{remaining:30,percent:50,urgent:false});
 assert.equal(attendanceQrTimeState(0,60000,54999).urgent,false);
 assert.equal(attendanceQrTimeState(0,60000,55000).urgent,true);
 assert.deepEqual(attendanceQrTimeState(0,60000,70000),{remaining:0,percent:0,urgent:false});
 assert.equal(attendanceQrTimeState(10000,60000,0).percent,100);
});
