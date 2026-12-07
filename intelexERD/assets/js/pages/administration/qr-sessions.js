import {apiSession,apiQrSessions} from '../../api/client.js';
import {mountAttendanceQr} from '../../components/attendance-qr.js';
import {confirmDialog} from '../../components/dialog.js';
import {mountSystemSettings} from './system-settings/system-settings.js';
import {e} from '../../utils.js';

export function qrSessionTabs(session=apiSession()){
 const canView=code=>session?.permissions?.some(p=>p.platform==='WEB'&&p.code===code&&p.canView==='Y');
 return {...(canView('WEB_QR_SESSIONS')?{qr:'QR chấm công'}:{}),...(canView('WEB_SYSTEM_SETTINGS')?{attendance:'Chấm công'}:{})};
}
export function qrSessionRows(items,now=Date.now()){
 const time=value=>{const text=String(value||''),date=new Date(/(?:Z|[+-]\d{2}:?\d{2})$/i.test(text)?text:text+'Z');return Number.isNaN(date.getTime())?'—':new Intl.DateTimeFormat('vi-VN',{timeZone:'Asia/Ho_Chi_Minh',dateStyle:'short',timeStyle:'short'}).format(date);};
 return items.map(item=>{const expiry=String(item.expiresAtUtc||''),expired=item.status==='ACTIVE'&&Date.parse(/(?:Z|[+-]\d{2}:?\d{2})$/i.test(expiry)?expiry:expiry+'Z')<=now;return `<tr><td>#${e(item.id)}</td><td>${e(item.locationCode)}</td><td>${e(time(item.validFromUtc))}</td><td>${e(time(item.expiresAtUtc))}</td><td><span class="badge ${item.status==='ACTIVE'&&!expired?'active':''}">${expired?'Hết hạn':item.status==='ACTIVE'?'Đang hiệu lực':e(item.status)}</span></td></tr>`;}).join('');
}
export function mountQrSessions(root,filters={}){
 if(!root)return ()=>{};const tabs=qrSessionTabs();if(!Object.keys(tabs).length){root.innerHTML='<p>Bạn chưa có quyền xem QR chấm công hoặc cấu hình chấm công.</p>';return ()=>{};}
 let disposed=false,tab=filters.tab||new URLSearchParams(globalThis.location?.hash?.split('?')[1]||'').get('tab'),dirty=false,saving=false,generation=0,stopQr=()=>{},controller=null;
 if(!tabs[tab])tab=Object.keys(tabs)[0];
 const active=()=>!disposed&&root.isConnected;
 async function show(key){
 if(!active()||saving||!tabs[key])return;
 if(dirty&&!await confirmDialog({title:'Bỏ thay đổi chưa lưu?',message:'Cấu hình chấm công chưa được lưu. Bạn muốn chuyển tab?',confirmLabel:'Chuyển tab'}))return;
 if(!active())return;stopQr();stopQr=()=>{};controller?.abort();const current=++generation;tab=key;dirty=false;
 root.innerHTML=`<div class="tabs" role="tablist" aria-label="QR chấm công">${Object.entries(tabs).map(([value,label])=>`<button type="button" role="tab" class="tab ${value===tab?'active':''}" aria-selected="${value===tab}" data-qr-admin-tab="${value}">${label}</button>`).join('')}</div><section data-qr-admin-panel role="tabpanel"></section>`;
 root.querySelectorAll('[data-qr-admin-tab]').forEach(button=>button.onclick=()=>{if(button.dataset.qrAdminTab!==tab)void show(button.dataset.qrAdminTab);});
 const panel=root.querySelector('[data-qr-admin-panel]');
 if(tab==='attendance'){await mountSystemSettings(panel,{tab:'attendance'},{embedded:true,onDirty:value=>{if(active()&&current===generation)dirty=value;},onSaving:value=>{if(active()&&current===generation){saving=value;root.querySelectorAll('[data-qr-admin-tab]').forEach(button=>button.disabled=value);}}});return;}
 panel.innerHTML='<div class="qr-session-layout"><section class="attendance-qr-card" data-qr-admin-display></section><section class="qr-session-history"><div class="qr-session-heading"><div><h2>Phiên QR điểm danh</h2><p class="muted">Thông tin các phiên đã tạo tại địa điểm làm việc.</p></div><button class="btn" type="button" data-qr-sessions-refresh>Tải lại</button></div><div data-qr-sessions-list></div><div data-qr-sessions-pages class="user-pagination"></div></section></div>';
 stopQr=mountAttendanceQr(panel.querySelector('[data-qr-admin-display]'));let page=1,listGeneration=0;
 async function loadList(){
 if(!active()||current!==generation)return;controller?.abort();controller=new AbortController();const revision=++listGeneration,list=panel.querySelector('[data-qr-sessions-list]'),pages=panel.querySelector('[data-qr-sessions-pages]');list.innerHTML='<p role="status">Đang tải phiên QR…</p>';pages.innerHTML='';
 try{const response=await apiQrSessions(page,controller.signal);if(!active()||current!==generation||revision!==listGeneration)return;if(response?.success!==true||!Array.isArray(response.data)||!Number.isSafeInteger(response.total)||response.total<0)throw Error('Danh sách phiên QR không hợp lệ.');
 list.innerHTML=response.data.length?`<div class="table-wrap"><table><thead><tr><th>Phiên</th><th>Địa điểm</th><th>Có hiệu lực từ</th><th>Hết hạn lúc</th><th>Trạng thái</th></tr></thead><tbody>${qrSessionRows(response.data)}</tbody></table></div>`:'<p class="muted">Chưa có phiên QR.</p>';
 pages.innerHTML=`<button type="button" class="btn" data-qr-prev ${page<=1?'disabled':''}>Trang trước</button><span>Trang ${page} · ${e(response.total)} phiên</span><button type="button" class="btn" data-qr-next ${page*20>=response.total?'disabled':''}>Trang sau</button>`;pages.querySelector('[data-qr-prev]').onclick=()=>{page--;void loadList();};pages.querySelector('[data-qr-next]').onclick=()=>{page++;void loadList();};
 }catch(err){if(active()&&current===generation&&revision===listGeneration&&err.name!=='AbortError'){list.innerHTML=`<p role="alert">${e(err.message)}</p><button type="button" class="btn">Thử lại</button>`;list.querySelector('button').onclick=loadList;}}
 }
 panel.querySelector('[data-qr-sessions-refresh]').onclick=()=>void loadList();void loadList();
 }
 void show(tab);return ()=>{disposed=true;++generation;stopQr();controller?.abort();};
}
