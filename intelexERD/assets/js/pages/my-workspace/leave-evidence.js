import {apiSession,apiLeaveEvidence,apiAddLeaveEvidence,apiLeaveEvidenceFile} from '../../api/client.js';
import {onDialogDispose,toast} from '../../components/dialog.js';
import {e} from '../../utils.js';
import {icon} from '../../components/ui.js';

export const leaveEvidenceLimits={count:5,fileBytes:5*1024*1024,totalBytes:10*1024*1024};
export function validateLeaveEvidenceFiles(value,{required=false}={}){
 const files=Array.from(value||[]);if(required&&!files.length)throw Error('Chọn ít nhất một ảnh minh chứng.');
 if(files.length>leaveEvidenceLimits.count)throw Error('Mỗi đơn tối đa 5 ảnh minh chứng.');
 let total=0;for(const file of files){if(!/\.(png|jpe?g|webp)$/i.test(file.name)||file.type&&!['image/png','image/jpeg','image/webp'].includes(file.type))throw Error('Chỉ nhận ảnh PNG, JPG, JPEG hoặc WebP.');if(file.size<=0||file.size>leaveEvidenceLimits.fileBytes)throw Error('Mỗi ảnh phải có dung lượng lớn hơn 0 và không quá 5 MiB.');total+=file.size;}
 if(total>leaveEvidenceLimits.totalBytes)throw Error('Tổng ảnh của mỗi đơn không được quá 10 MiB.');return files;
}
export function canAddLeaveEvidence(item,session=apiSession()){
 return !!session?.user?.employeeId&&String(item?.employeeId)===String(session.user.employeeId)&&['PENDING','APPROVED'].includes(item?.status)&&!!session.permissions?.some(p=>p.platform==='WEB'&&p.code==='WEB_LEAVE_REQUESTS'&&p.canUpdate==='Y');
}
const evidenceSize=bytes=>Number(bytes)<1024?Number(bytes)+' B':Number(bytes)<1024*1024?(Number(bytes)/1024).toLocaleString('vi-VN',{maximumFractionDigits:1})+' KiB':(Number(bytes)/1024/1024).toLocaleString('vi-VN',{maximumFractionDigits:2})+' MiB';
const evidenceTime=value=>{const text=String(value||'');const date=new Date(/(?:Z|[+-]\d{2}:?\d{2})$/i.test(text)?text:text+'Z');return Number.isNaN(date.getTime())?'—':new Intl.DateTimeFormat('vi-VN',{timeZone:'Asia/Ho_Chi_Minh',dateStyle:'short',timeStyle:'short'}).format(date);};
export function leaveEvidencePickerMarkup(){return `<label class="leave-evidence-picker">Ảnh minh chứng <span class="muted">(tùy chọn)</span><input type="file" name="files" accept=".png,.jpg,.jpeg,.webp,image/png,image/jpeg,image/webp" multiple><small>PNG, JPG, WebP · Tối đa 5 ảnh/đơn, 5 MiB/ảnh, tổng 10 MiB.</small></label><div data-evidence-selected class="leave-evidence-selected" aria-live="polite"></div><button type="button" class="btn small" data-evidence-clear>Bỏ ảnh đã chọn</button>`;}
export function bindLeaveEvidencePicker(host){
 const input=host.querySelector('input[type=file]'),preview=host.querySelector('[data-evidence-selected]');let urls=[],disposed=false;
 const clear=()=>{for(const url of urls)URL.revokeObjectURL(url);urls=[];};onDialogDispose(()=>{disposed=true;clear();});
 input.onchange=()=>{clear();input.setCustomValidity('');preview.replaceChildren();try{for(const file of validateLeaveEvidenceFiles(input.files)){
 const url=URL.createObjectURL(file);urls.push(url);const row=document.createElement('div'),img=document.createElement('img'),text=document.createElement('span');row.className='leave-evidence-selection';img.src=url;img.alt='Ảnh đã chọn';text.textContent=file.name+' · '+evidenceSize(file.size);row.append(img,text);preview.appendChild(row);
 }}catch(err){input.setCustomValidity(err.message);preview.textContent=err.message;}};
 const reset=()=>{input.value='';input.setCustomValidity('');clear();preview.replaceChildren();};host.querySelector('[data-evidence-clear]').onclick=reset;
 return {files:()=>{if(disposed)throw Error('Biểu mẫu đã đóng. Vui lòng mở lại trước khi gửi.');return validateLeaveEvidenceFiles(input.files);},clear:reset};
}
export function leaveEvidenceMetadataMarkup(items){return items.map((item,index)=>`<article class="leave-evidence-item"><span class="leave-evidence-icon">${icon('file',19)}</span><div><strong>${e(item.fileName)}</strong><small>${e(evidenceSize(item.length))} · ${e(evidenceTime(item.uploadedAtUtc))}</small><small>Người tải: ${e(item.uploadedBy||'—')}</small>${item.leaveStatusAtUpload==='APPROVED'?'<span class="tag">Bổ sung sau duyệt</span>':''}</div><div class="leave-evidence-actions"><button class="btn small" type="button" data-evidence-preview="${index}">Xem ảnh</button><button class="btn small" type="button" data-evidence-download="${index}">Tải xuống</button></div></article>`).join('');}
export function mountLeaveEvidence(host,{leaveId,item,readOnly=false}){
 if(!host)return;let disposed=false,generation=0,items=[],busy=false;const urls=new Set(),alive=()=>!disposed&&host.isConnected&&document.getElementById('modal')?.open;
 const revoke=()=>{for(const url of urls)URL.revokeObjectURL(url);urls.clear();};onDialogDispose(()=>{disposed=true;generation++;revoke();});
 host.innerHTML=`<div class="leave-evidence-heading"><h3>Ảnh minh chứng</h3><button class="btn small" type="button" data-evidence-refresh>Làm mới</button></div><div data-evidence-list></div><div data-evidence-viewer hidden></div>${!readOnly&&canAddLeaveEvidence(item)?`<form data-evidence-upload class="leave-evidence-upload"><h4>Bổ sung minh chứng</h4>${leaveEvidencePickerMarkup()}<div class="form-actions"><button class="btn primary" type="submit">Tải ảnh lên</button></div><p role="alert" data-evidence-upload-error></p></form>`:''}`;
 const list=host.querySelector('[data-evidence-list]'),viewer=host.querySelector('[data-evidence-viewer]'),form=host.querySelector('[data-evidence-upload]'),picker=form?bindLeaveEvidencePicker(form):null;
 async function showFile(metadata,button,download=false){if(busy||!alive())return;busy=true;button.disabled=true;try{
 const blob=await apiLeaveEvidenceFile(leaveId,metadata.id);if(!alive())return;if(!['image/png','image/jpeg','image/webp'].includes(blob.type.split(';')[0].toLowerCase()))throw Error('Tệp minh chứng trả về không phải ảnh được hỗ trợ.');
 const url=URL.createObjectURL(blob);urls.add(url);if(download){const link=document.createElement('a');link.href=url;link.download=metadata.fileName;document.body.appendChild(link);link.click();link.remove();setTimeout(()=>{URL.revokeObjectURL(url);urls.delete(url);},1000);}else{
 viewer.replaceChildren();urls.delete(url);revoke();urls.add(url);const heading=document.createElement('div'),title=document.createElement('strong'),close=document.createElement('button'),img=document.createElement('img');title.textContent=metadata.fileName;close.type='button';close.className='btn small';close.textContent='Đóng ảnh';img.alt=metadata.fileName;img.src=url;heading.append(title,close);viewer.append(heading,img);viewer.hidden=false;close.onclick=()=>{viewer.hidden=true;viewer.replaceChildren();revoke();};
 }
 }catch(err){if(alive())toast(err.message,{type:'error'});}finally{busy=false;if(button.isConnected)button.disabled=false;}}
 async function load(){if(!alive())return;const current=++generation;list.innerHTML='<p role="status">Đang tải minh chứng…</p>';try{const result=await apiLeaveEvidence(leaveId);if(!alive()||current!==generation)return;if(result?.success!==true||!Array.isArray(result.data))throw Error('Danh sách minh chứng không hợp lệ.');items=result.data;list.innerHTML=items.length?leaveEvidenceMetadataMarkup(items):'<p class="muted">Chưa có ảnh minh chứng.</p>';list.querySelectorAll('[data-evidence-preview]').forEach(button=>button.onclick=()=>void showFile(items[Number(button.dataset.evidencePreview)],button));list.querySelectorAll('[data-evidence-download]').forEach(button=>button.onclick=()=>void showFile(items[Number(button.dataset.evidenceDownload)],button,true));}catch(err){if(alive()&&current===generation){list.innerHTML=`<p role="alert">${e(err.message)}</p><button class="btn small" type="button">Thử lại</button>`;list.querySelector('button').onclick=load;}}}
 host.querySelector('[data-evidence-refresh]').onclick=load;
 if(form){const feedback=form.querySelector('[data-evidence-upload-error]');form.onsubmit=async event=>{event.preventDefault();event.stopPropagation();if(busy)return;try{if(!canAddLeaveEvidence(item))throw Error('Bạn không có quyền bổ sung minh chứng cho đơn này.');const files=validateLeaveEvidenceFiles(picker.files(),{required:true});busy=true;form.querySelectorAll('button,input').forEach(control=>control.disabled=true);feedback.textContent='Đang tải ảnh lên…';const result=await apiAddLeaveEvidence(leaveId,files);if(result?.success!==true||!Array.isArray(result.data))throw Error('Chưa xác nhận được kết quả tải ảnh. Vui lòng tải lại minh chứng để kiểm tra.');if(!alive())return;picker.clear();feedback.textContent='Đã bổ sung minh chứng.';toast('Đã bổ sung ảnh minh chứng.');await load();}catch(err){if(alive())feedback.textContent=err.message;}finally{busy=false;if(alive())form.querySelectorAll('button,input').forEach(control=>control.disabled=false);}};}
 void load();
}
