import React from 'react';
import {LeaveEvidence} from '../../leave/LeaveEvidence';
export function LeaveDetails({ details, api }) {
  if (!details) return <p>Không có chi tiết đơn nghỉ phép.</p>;
  return <><p>{details.leaveTypeName}</p><p>{details.fromDate} → {details.toDate} · {details.requestedDays} ngày</p><p>{details.reason}</p>{api&&details.id&&<LeaveEvidence api={api} leaveId={details.id}/>}</>;
}
