const base = '/api/v1'
async function req(path, opts = {}) {
  const res = await fetch(base + path, {
    headers: { 'Content-Type': 'application/json' },
    credentials: 'same-origin',
    ...opts,
    body: opts.body ? JSON.stringify(opts.body) : undefined
  })
  const text = await res.text()
  const data = text ? JSON.parse(text) : null
  if (!res.ok) throw new Error(data?.error || `Lỗi ${res.status}`)
  return { data, cache: res.headers.get('X-Cache') }
}

export const api = {
  dashboard: () => req('/dashboard'),
  orgs: () => req('/orgs'),
  departments: () => req('/departments'),
  createDept: (b) => req('/departments', { method: 'POST', body: b }),
  employees: (q, deptId) => req(`/employees?${q ? `q=${encodeURIComponent(q)}&` : ''}${deptId ? `deptId=${deptId}` : ''}`),
  employee: (id) => req(`/employees/${id}`),
  createEmployee: (b) => req('/employees', { method: 'POST', body: b }),
  updateEmployee: (id, b) => req(`/employees/${id}`, { method: 'PUT', body: b }),
  leaves: (status) => req(`/leaves${status != null ? `?status=${status}` : ''}`),
  fileLeave: (b) => req('/leaves', { method: 'POST', body: b }),
  approve: (id, approve) => req(`/leaves/${id}/approve`, { method: 'POST', body: { approve } }),
  payrolls: () => req('/payrolls'),
  payroll: (id) => req(`/payrolls/${id}`),
  runPayroll: (period) => req('/payrolls', { method: 'POST', body: { period } }),
  closePayroll: (id) => req(`/payrolls/${id}/close`, { method: 'POST' }),
  exportPayrollUrl: (id) => `${base}/payrolls/${id}/export`,
  exportExcelUrl: () => `${base}/export/hr.xlsx`,
  exportPdfUrl: () => `${base}/export/hr.pdf`,
  exportPayslipUrl: (id) => `${base}/export/employees/${id}/payslip.pdf`,
  attendances: (period) => req(`/attendances${period ? `?period=${period}` : ''}`),
  attSummary: (period) => req(`/attendance-summary${period ? `?period=${period}` : ''}`),
  checkIn: (id) => req(`/attendances/${id}/checkin`, { method: 'POST' }),
  checkOut: (id) => req(`/attendances/${id}/checkout`, { method: 'POST' })
}

export const fmtMoney = (n) => (n ?? 0).toLocaleString('vi-VN') + 'đ'
export const fmtDate = (s) => s ? new Date(s).toLocaleDateString('vi-VN') : '—'
export const LEAVETYPES = ['Phép năm', 'Nghỉ ốm', 'Không lương', 'Thai sản']
export const LSTATUS = ['Chờ duyệt', 'Đã duyệt', 'Từ chối']
export const EMPSTATUS = ['Đang làm', 'Nghỉ phép', 'Đã nghỉ']
