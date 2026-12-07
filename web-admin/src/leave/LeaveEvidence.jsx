import React,{useEffect,useRef,useState} from 'react';
export function EvidenceInput({onFiles,disabled=false}) {
 return <label>Ảnh minh chứng (tùy chọn)<input aria-label="Ảnh minh chứng" type="file" name="files" multiple accept="image/png,image/jpeg,image/webp" disabled={disabled} onChange={e=>onFiles?.(Array.from(e.target.files||[]))}/><small>PNG, JPEG, WebP · tối đa 5 ảnh / 10 MB mỗi đơn, tối đa 5 MB/ảnh.</small></label>;
}
export function LeaveEvidence({api,leaveId,canUpload=false}) {
 const [items,setItems]=useState(null),[files,setFiles]=useState([]),[error,setError]=useState(''),[busy,setBusy]=useState(false),[revision,setRevision]=useState(0),[preview,setPreview]=useState(null);
 const input=useRef(null),url=useRef(null),generation=useRef(0);
 useEffect(()=>{
  const abort=new AbortController();setItems(null);setError('');setFiles([]);setPreview(null);setBusy(false);generation.current++;
  if(url.current){URL.revokeObjectURL(url.current);url.current=null;}
  api(`/leave-requests/${leaveId}/evidence`,{signal:abort.signal}).then(r=>{if(!abort.signal.aborted)setItems(r.data);}).catch(e=>{if(!abort.signal.aborted)setError(e.message);});
  return()=>{abort.abort();generation.current++;if(url.current){URL.revokeObjectURL(url.current);url.current=null;}};
 },[api,leaveId,revision]);
 async function open(item,download=false){const current=generation.current;setBusy(true);setError('');try{
  const blob=await api(`/leave-requests/${leaveId}/evidence/${item.id}/file`,{responseType:'blob'});
  if(current!==generation.current)return;
  const local=URL.createObjectURL(blob);
  if(download){const link=document.createElement('a');link.href=local;link.download=item.fileName;link.click();setTimeout(()=>URL.revokeObjectURL(local),1000);}
  else {if(url.current)URL.revokeObjectURL(url.current);url.current=local;setPreview({url:local,name:item.fileName});}
 }catch(e){if(current===generation.current)setError(e.message);}finally{if(current===generation.current)setBusy(false);}}
 async function upload(e){e.preventDefault();setError('');
  if(!files.length||files.length>5||files.some(f=>f.size>5*1024*1024)||files.reduce((sum,f)=>sum+f.size,0)>10*1024*1024){setError('Chọn 1–5 ảnh, tối đa 5 MB/ảnh và 10 MB mỗi đơn.');return;}
  const body=new FormData();files.forEach(f=>body.append('files',f));setBusy(true);const current=generation.current;
  try{await api(`/leave-requests/${leaveId}/evidence`,{method:'POST',body});if(current===generation.current){if(input.current)input.current.reset();setFiles([]);setRevision(v=>v+1);}}
  catch(e){if(current===generation.current)setError(e.message);}finally{if(current===generation.current)setBusy(false);}
 }
 return <section className="leave-evidence"><h3>Ảnh minh chứng</h3>{error&&<p role="alert" className="error">{error}</p>}{items===null&&!error?<p role="status">Đang tải minh chứng…</p>:items?.length?<ul>{items.map(item=><li key={item.id}><strong>{item.fileName}</strong><small> · {new Intl.DateTimeFormat('vi-VN',{dateStyle:'short',timeStyle:'short',timeZone:'Asia/Ho_Chi_Minh'}).format(new Date(item.uploadedAtUtc))} · {item.uploadedBy}{item.leaveStatusAtUpload==='APPROVED'?' · Bổ sung sau duyệt':''}</small><button type="button" className="subtle" disabled={busy} onClick={()=>open(item)}>Xem ảnh</button><button type="button" className="subtle" disabled={busy} onClick={()=>open(item,true)}>Tải xuống</button></li>)}</ul>:!error&&<p>Chưa có ảnh minh chứng.</p>}
 {preview&&<div><img src={preview.url} alt={preview.name} style={{maxWidth:'100%',maxHeight:500,objectFit:'contain'}}/><button type="button" className="subtle" onClick={()=>{setPreview(null);if(url.current){URL.revokeObjectURL(url.current);url.current=null;}}}>Đóng ảnh</button></div>}
 {canUpload&&<form ref={input} onSubmit={upload}><EvidenceInput onFiles={setFiles} disabled={busy}/><p>Bổ sung ảnh không thay đổi nội dung, trạng thái duyệt hoặc số dư phép. Ảnh đã gửi được giữ lại trong lịch sử.</p><button disabled={busy||!files.length}>Bổ sung minh chứng</button></form>}
 </section>;
}
