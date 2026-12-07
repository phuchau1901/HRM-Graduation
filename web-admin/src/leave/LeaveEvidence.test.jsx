import React from 'react';
import {afterEach,it,expect,vi} from 'vitest';
import {render,screen,fireEvent,waitFor,cleanup} from '@testing-library/react';
import {LeaveEvidence} from './LeaveEvidence';
import {LeaveWorkspace} from '../LeaveWorkspace';
import {createApi} from '../api';
afterEach(()=>{cleanup();vi.unstubAllGlobals();});
it('uploads supplemental evidence as multipart after approval and renders the retained history',async()=>{
 const item={id:5,fileName:'receipt.png',uploadedAtUtc:'2026-12-07T01:00:00Z',uploadedBy:'alice',leaveStatusAtUpload:'APPROVED'};
 const api=vi.fn(async(path,options)=>({data:options?.method?[]:[item]}));
 render(<LeaveEvidence api={api} leaveId={2} canUpload/>);await screen.findByText('receipt.png');expect(screen.getByText(/Bổ sung sau duyệt/)).toBeTruthy();
 const file=new File(['image'],'new.png',{type:'image/png'});fireEvent.change(screen.getByLabelText('Ảnh minh chứng'),{target:{files:[file]}});fireEvent.click(screen.getByText('Bổ sung minh chứng'));
 await waitFor(()=>expect(api.mock.calls.some(([path,options])=>path==='/leave-requests/2/evidence'&&options?.method==='POST'&&options.body instanceof FormData&&options.body.get('files')===file)).toBe(true));
});
it('retains readable metadata when upload fails and hides uploader for readers',async()=>{
 const api=vi.fn(async(path,options)=>{if(options?.method)throw new Error('Không thể bổ sung');return{data:[]};});
 const view=render(<LeaveEvidence api={api} leaveId={2} canUpload/>);await screen.findByText('Chưa có ảnh minh chứng.');
 fireEvent.change(screen.getByLabelText('Ảnh minh chứng'),{target:{files:[new File(['image'],'test.png',{type:'image/png'})]}});fireEvent.click(screen.getByText('Bổ sung minh chứng'));expect(await screen.findByRole('alert')).toHaveProperty('textContent','Không thể bổ sung');
 view.rerender(<LeaveEvidence api={api} leaveId={2} canUpload={false}/>);expect(screen.queryByText('Bổ sung minh chứng')).toBeNull();
});
it('creates a leave with files atomically through the multipart endpoint',async()=>{
 const api=vi.fn(async(path,options)=>path==='/leave-types?pageSize=100&page=1'?{total:1,data:[{id:1,code:'ANNUAL',name:'Annual',isActive:true}]}:options?.method?{}:{total:0,data:[]});
 render(<LeaveWorkspace api={api} permissions={[{code:'WEB_LEAVE_REQUESTS',canView:'Y',canNew:'Y'}]} mode="my"/>);
 fireEvent.click(await screen.findByText('Tạo nghỉ phép'));await screen.findByText('ANNUAL · Annual');
 fireEvent.change(screen.getByLabelText('Loại phép'),{target:{value:'1'}});fireEvent.change(screen.getByLabelText('Từ ngày'),{target:{value:'2027-01-04'}});fireEvent.change(screen.getByLabelText('Đến ngày'),{target:{value:'2027-01-04'}});fireEvent.change(screen.getByLabelText('Lý do'),{target:{value:'Medical'}});
 fireEvent.change(screen.getByLabelText('Ảnh minh chứng'),{target:{files:[new File(['image'],'receipt.png',{type:'image/png'})]}});fireEvent.click(screen.getByText('Lưu'));
 await waitFor(()=>expect(api.mock.calls.some(([path,options])=>path==='/leave-requests/with-evidence'&&options.body instanceof FormData&&options.body.get('reason')==='Medical'&&options.body.getAll('files').length===1)).toBe(true));
});
it('does not set a JSON content type on FormData requests',async()=>{
 const fetchMock=vi.fn(async()=>({ok:true,status:200,json:async()=>({success:true})}));vi.stubGlobal('fetch',fetchMock);
 const body=new FormData();body.append('files',new File(['image'],'receipt.png',{type:'image/png'}));await createApi('test-token')('/leave-requests/2/evidence',{method:'POST',body});
 const [,options]=fetchMock.mock.calls[0];expect(options.body).toBe(body);expect(options.headers['Content-Type']).toBeUndefined();expect(options.headers.Authorization).toBe('Bearer test-token');
});
