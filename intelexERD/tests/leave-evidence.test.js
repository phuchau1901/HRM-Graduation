import test from 'node:test';
import assert from 'node:assert/strict';
import {validateLeaveEvidenceFiles,canAddLeaveEvidence,leaveEvidenceMetadataMarkup} from '../assets/js/pages/my-workspace/leave-evidence.js';
import {apiCreateLeaveWithEvidence,apiAddLeaveEvidence,apiLeaveEvidence,apiLeaveEvidenceFile,apiCreateWorkflow,login,apiLogout} from '../assets/js/api/client.js';
const photo=(name='medical.png',size=4,type='image/png')=>new File([new Uint8Array(size)],name,{type});
const owner={user:{employeeId:32},permissions:[{platform:'WEB',code:'WEB_LEAVE_REQUESTS',canView:'Y',canUpdate:'Y'}]};

test('evidence accepts only image types within documented count and size quotas',()=>{
 assert.equal(validateLeaveEvidenceFiles([photo(),photo('photo.JPEG',5,'image/jpeg')]).length,2);
 assert.deepEqual(validateLeaveEvidenceFiles([]),[]);assert.throws(()=>validateLeaveEvidenceFiles([],{required:true}),/Chọn ít nhất/);
 for(const file of [photo('image.svg',2,'image/svg+xml'),photo('pdf.pdf',2,'application/pdf'),photo('image.png',2,'text/html'),photo('empty.png',0),photo('large.png',5*1024*1024+1)])assert.throws(()=>validateLeaveEvidenceFiles([file]));
 assert.throws(()=>validateLeaveEvidenceFiles(Array.from({length:6},()=>photo())),/5 ảnh/);
 assert.throws(()=>validateLeaveEvidenceFiles([photo('1.png',4*1024*1024),photo('2.png',4*1024*1024),photo('3.png',4*1024*1024)]),/10 MiB/);
});
test('only the owner with UPDATE can supplement pending or approved leave, without requiring UPDATE scope',()=>{
 for(const status of ['PENDING','APPROVED'])assert.equal(canAddLeaveEvidence({employeeId:32,status},owner),true);
 for(const status of ['REJECTED','CANCELLED','CANCELLATION_PENDING'])assert.equal(canAddLeaveEvidence({employeeId:32,status},owner),false);
 assert.equal(canAddLeaveEvidence({employeeId:33,status:'APPROVED'},owner),false);
 assert.equal(canAddLeaveEvidence({employeeId:32,status:'APPROVED'},{...owner,permissions:[{platform:'WEB',code:'WEB_APPROVALS',canView:'Y',canUpdate:'Y'}]}),false);
 assert.equal(canAddLeaveEvidence({employeeId:32,status:'APPROVED'},{...owner,permissions:owner.permissions.map(p=>({...p,canUpdate:'N'}))}),false);
});
test('metadata escapes sensitive filenames and shows supplement status without public file URLs',()=>{
 const html=leaveEvidenceMetadataMarkup([{id:1,fileName:'<img src=x>.png',length:1234,uploadedBy:'<script>',uploadedAtUtc:'2026-12-07T02:00:00Z',leaveStatusAtUpload:'APPROVED'}]);
 assert.match(html,/Bổ sung sau duyệt/);assert.match(html,/&lt;img/);assert.doesNotMatch(html,/<script>|<img|https?:|href=/);assert.match(html,/09:00/);
});
test('multipart create and supplement preserve boundary, repeat files, omit version and keep authenticated download',async()=>{
 const previous=globalThis.fetch,calls=[],files=[photo(),photo('other.webp',3,'image/webp')];
 try{
 globalThis.fetch=async(url,options)=>{calls.push({url,options});return {ok:true,status:200,json:async()=>url.endsWith('/auth/login')?{accessToken:'evidence-fixture',user:{userId:'self',employeeId:32},permissions:owner.permissions}:{success:true,data:[]},blob:async()=>new Blob(['image'],{type:'image/png'})};};await login('self','fixture');
 const payload={leaveTypeId:1,fromDate:'2026-12-07',toDate:'2026-12-08',reason:'Việc gia đình'};await apiCreateLeaveWithEvidence(payload,files);
 const create=calls.at(-1);assert.ok(create.url.endsWith('/api/leave-requests/with-evidence'));assert.equal(create.options.headers.has('Content-Type'),false);assert.equal(create.options.headers.get('Authorization'),'Bearer evidence-fixture');assert.equal(create.options.body.get('reason'),payload.reason);assert.equal(create.options.body.getAll('files').length,2);assert.equal(create.options.body.has('version'),false);
 await apiAddLeaveEvidence(7,files);const add=calls.at(-1);assert.ok(add.url.endsWith('/api/leave-requests/7/evidence'));assert.equal(add.options.method,'POST');assert.deepEqual([...add.options.body.keys()],['files','files']);assert.equal(add.options.headers.has('Content-Type'),false);
 await apiLeaveEvidence(7);assert.equal(calls.at(-1).options.cache,'no-store');
 const blob=await apiLeaveEvidenceFile(7,11);assert.equal(blob.type,'image/png');assert.ok(calls.at(-1).url.endsWith('/api/leave-requests/7/evidence/11/file'));assert.equal(calls.at(-1).options.headers.get('Authorization'),'Bearer evidence-fixture');
 await apiCreateWorkflow('leave',payload);assert.equal(calls.at(-1).options.headers.get('Content-Type'),'application/json');assert.equal(calls.at(-1).options.body,JSON.stringify(payload));
 assert.throws(()=>apiLeaveEvidenceFile(7,'bad'));assert.throws(()=>apiLeaveEvidence(0));
 globalThis.fetch=async()=>({ok:false,status:409,json:async()=>({message:'Evidence quota exceeded'})});await assert.rejects(apiAddLeaveEvidence(7,files),/Evidence quota exceeded/);
 }finally{apiLogout();globalThis.fetch=previous;}
});

test('owner can supplement from Approval Center using actual leave status; other employees remain read-only',async()=>{
 const {workflowLeaveEvidenceContext}=await import('../assets/js/pages/approval-center/approvals.js');
 for(const status of ['PENDING','APPROVED']){
 const data={request:{id:99,requestType:'LEAVE',referenceId:7,employeeId:32,status:'PENDING'},details:{id:7,employeeId:32,status}};
 const context=workflowLeaveEvidenceContext('all',data);assert.equal(context.leaveId,7);assert.equal(context.item.status,status);assert.equal(context.readOnly,undefined);assert.equal(canAddLeaveEvidence(context.item,owner),true);
 assert.equal(canAddLeaveEvidence(context.item,{...owner,user:{employeeId:99}}),false);
 assert.equal(canAddLeaveEvidence(context.item,{...owner,permissions:[{platform:'WEB',code:'WEB_APPROVALS',canView:'Y',canApprove:'Y'}]}),false);
 }
 const cancelled=workflowLeaveEvidenceContext('all',{request:{id:99,requestType:'LEAVE_CANCELLATION',referenceId:7,employeeId:32,status:'APPROVED'},details:{id:7,employeeId:32,status:'CANCELLED'}});
 assert.equal(canAddLeaveEvidence(cancelled.item,owner),false);
 assert.equal(workflowLeaveEvidenceContext('all',{request:{requestType:'OVERTIME',referenceId:7}}),null);
 const updateOnly={...owner,permissions:[{platform:'WEB',code:'WEB_LEAVE_REQUESTS',canUpdate:'Y',canView:'N'}]};assert.equal(canAddLeaveEvidence({employeeId:32,status:'APPROVED'},updateOnly),true);
});
