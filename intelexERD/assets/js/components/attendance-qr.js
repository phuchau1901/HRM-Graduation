import {apiAttendanceQrDisplay,apiAttendanceQrLocations} from '../api/client.js';
import {openDialog,onDialogDispose} from './dialog.js';
import {icon} from './ui.js';

export function attendanceQrData(value){
 const session=value?.session,token=value?.token;
 const parse=text=>typeof text==='string'?Date.parse(/(?:Z|[+-]\d{2}:?\d{2})$/i.test(text)?text:text+'Z'):NaN;
 const from=parse(session?.validFromUtc),expires=parse(session?.expiresAtUtc);
 if(!Number.isSafeInteger(session?.id)||session.id<1||session.status!=='ACTIVE'||typeof session.locationCode!=='string'||!session.locationCode||typeof token!=='string'||!token||token.length>512||!Number.isFinite(from)||!Number.isFinite(expires)||expires<=from)throw Error('Mã QR trả về không hợp lệ.');
 return {payload:{qrSessionId:session.id,qrToken:token},locationCode:session.locationCode,validFrom:from,expiresAt:expires};
}
export function attendanceQrRemaining(expiresAt,now=Date.now()){return Math.max(0,Math.ceil((expiresAt-now)/1000));}
export function attendanceQrLocationsData(value){
 if(value?.success!==true||!Array.isArray(value.data)||value.data.some(item=>!item||typeof item.code!=='string'||!item.code.trim()||typeof item.name!=='string'||!item.name.trim())||new Set(value.data.map(item=>item.code)).size!==value.data.length)throw Error('Danh sách địa điểm QR không hợp lệ.');
 return value.data;
}
export function attendanceQrTimeState(validFrom,expiresAt,now=Date.now()){
 const remaining=attendanceQrRemaining(expiresAt,now),duration=expiresAt-validFrom;
 return {remaining,percent:duration>0?Math.max(0,Math.min(100,(expiresAt-now)/duration*100)):0,urgent:remaining>0&&remaining<=5};
}
let attendanceQrEncoderPromise=null;
function loadAttendanceQrEncoder(){
 if(globalThis.IntelexAttendanceQrEncoder)return Promise.resolve(globalThis.IntelexAttendanceQrEncoder);
 if(attendanceQrEncoderPromise)return attendanceQrEncoderPromise;
 attendanceQrEncoderPromise=new Promise((resolve,reject)=>{const script=document.createElement('script');script.src='assets/js/dist/attendance-qr-encoder.js';script.async=true;const timeout=setTimeout(()=>{script.remove();reject(Error('Tải bộ tạo QR quá lâu. Vui lòng thử lại.'));},15000);script.onload=()=>{clearTimeout(timeout);if(globalThis.IntelexAttendanceQrEncoder)resolve(globalThis.IntelexAttendanceQrEncoder);else{script.remove();reject(Error('Không khởi tạo được mã QR.'));}};script.onerror=()=>{clearTimeout(timeout);script.remove();reject(Error('Không tải được bộ tạo QR. Vui lòng thử lại.'));};document.head.appendChild(script);}).catch(err=>{attendanceQrEncoderPromise=null;throw err;});return attendanceQrEncoderPromise;
}
export function mountAttendanceQr(root){
 if(!root)return ()=>{};let disposed=false,busy=false,generation=0,controller=null,timer=null,unlockTimer=null,expiresAt=0,validFrom=0,cooldownUntil=0,locations=[],locationsLoaded=false;
 root.innerHTML=`<div class="attendance-qr-heading"><span class="icon-tile blue">${icon('qr',21)}</span><div><h2>QR điểm danh</h2><p>Quét mã để chấm công tại địa điểm làm việc.</p></div></div><div class="attendance-qr-stage"><canvas data-qr-canvas hidden role="img" aria-label="Mã QR điểm danh hiện tại"></canvas><div data-qr-status role="status">Đang tải mã QR…</div></div><div class="attendance-qr-meta"><strong data-qr-location>Địa điểm làm việc</strong><span data-qr-expiry role="timer" aria-live="off"></span></div><div class="attendance-qr-countdown" data-qr-countdown hidden><progress data-qr-progress max="100" value="0" aria-label="Thời gian hiệu lực QR còn lại"></progress></div><div data-qr-error role="alert" class="form-error"></div><details class="attendance-qr-settings"><summary>Chọn địa điểm</summary><form data-qr-location-form><label>Địa điểm<select name="locationCode" required disabled><option value="">Đang tải địa điểm…</option></select></label><button class="btn small" type="submit">Áp dụng</button></form></details>`;
 const canvas=root.querySelector('[data-qr-canvas]'),status=root.querySelector('[data-qr-status]'),location=root.querySelector('[data-qr-location]'),expiry=root.querySelector('[data-qr-expiry]'),error=root.querySelector('[data-qr-error]'),form=root.querySelector('[data-qr-location-form]'),apply=form.querySelector('button'),select=form.elements.locationCode,countdown=root.querySelector('[data-qr-countdown]'),progress=root.querySelector('[data-qr-progress]');
 const active=()=>!disposed&&root.isConnected;
 const clear=()=>{canvas.getContext('2d')?.clearRect(0,0,canvas.width,canvas.height);canvas.hidden=true;countdown.hidden=true;};
 function schedule(delay,callback){clearTimeout(timer);if(active()&&!document.hidden)timer=setTimeout(callback,delay);}
 function tick(){if(!active())return;const state=attendanceQrTimeState(validFrom,expiresAt),remaining=state.remaining;progress.value=state.percent;progress.setAttribute('aria-valuetext',remaining+' giây còn lại');countdown.classList.toggle('qr-urgent',state.urgent);expiry.classList.toggle('qr-urgent',state.urgent);if(!remaining){clear();expiry.textContent='Đã hết hạn';status.hidden=false;status.textContent='Đang đổi mã QR…';schedule(150,()=>void load());return;}countdown.hidden=false;expiry.textContent='Còn '+remaining+' giây';if(Date.now()>=cooldownUntil){apply.disabled=false;select.disabled=!locations.length;}schedule(Math.min(1000,Math.max(1,expiresAt-Date.now())),tick);}
 async function load(){
 if(!active()||busy||document.hidden)return;busy=true;controller?.abort();controller=new AbortController();const current=++generation;clearTimeout(timer);clearTimeout(unlockTimer);clear();status.hidden=false;status.textContent='Đang tải mã QR…';error.textContent='';apply.disabled=true;select.disabled=true;expiry.textContent='';expiry.classList.remove('qr-urgent');
 const requestController=controller,timeout=setTimeout(()=>requestController.abort(),15000);
 try{
 if(!locationsLoaded){const result=await apiAttendanceQrLocations(controller.signal);if(!active()||current!==generation)return;locations=attendanceQrLocationsData(result);if(!locations.length)throw Error('Chưa có địa điểm điểm danh được cấu hình.');const selected=select.value;select.replaceChildren();for(const item of locations){const option=document.createElement('option');option.value=item.code;option.textContent=item.name;select.appendChild(option);}select.value=locations.some(item=>item.code===selected)?selected:locations[0].code;locationsLoaded=true;}
 const locationCode=select.value,value=await apiAttendanceQrDisplay({locationCode,lifetimeSeconds:60},controller.signal);if(!active()||current!==generation)return;
 const data=attendanceQrData(value);if(data.locationCode!==locationCode)throw Error('Mã QR không khớp địa điểm đã chọn.');if(attendanceQrRemaining(data.expiresAt)===0)throw Error('Mã QR đã hết hạn. Hệ thống sẽ thử lấy mã mới.');
 const encoder=await loadAttendanceQrEncoder();if(!active()||current!==generation)return;await encoder.draw(canvas,data.payload);if(!active()||current!==generation){clear();return;}
 validFrom=data.validFrom;expiresAt=data.expiresAt;location.textContent='Địa điểm: '+(locations.find(item=>item.code===data.locationCode)?.name||data.locationCode);status.hidden=true;canvas.hidden=false;cooldownUntil=Date.now()+2500;tick();
 }catch(err){if(!active()||current!==generation)return;clear();expiry.textContent='';status.hidden=false;status.textContent='Chưa có mã QR';error.textContent=err.message;const delay=err.status===429?60000:10000;cooldownUntil=Date.now()+2500;schedule(delay,()=>void load());}
 finally{clearTimeout(timeout);if(active()&&current===generation){busy=false;unlockTimer=setTimeout(()=>{if(active()&&!busy&&current===generation){apply.disabled=false;select.disabled=!locations.length;}},2500);}}
 }
 form.onsubmit=event=>{event.preventDefault();event.stopPropagation();if(Date.now()>=cooldownUntil)void load();};
 const visibility=()=>{if(document.hidden){clearTimeout(timer);clearTimeout(unlockTimer);controller?.abort();generation++;busy=false;clear();status.hidden=false;status.textContent='Mã sẽ được cập nhật khi mở lại trang.';}else void load();};document.addEventListener('visibilitychange',visibility);
 void load();return ()=>{disposed=true;generation++;controller?.abort();clearTimeout(timer);clearTimeout(unlockTimer);document.removeEventListener('visibilitychange',visibility);clear();root.replaceChildren();};
}
export function openAttendanceQrDialog(){openDialog('QR điểm danh','<section class="attendance-qr-card attendance-qr-dialog" id="attendance-qr-dialog"></section>');onDialogDispose(mountAttendanceQr(document.getElementById('attendance-qr-dialog')));}
