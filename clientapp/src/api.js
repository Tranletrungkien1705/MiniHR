const base = '/api/v1'

async function req(path, opts = {}) {
  const res = await fetch(base + path, {
    headers: { 'Content-Type': 'application/json' },
    credentials: 'same-origin',
    ...opts,
    body: opts.body !== undefined ? JSON.stringify(opts.body) : undefined
  })
  const text = await res.text()
  let data = null
  if (text) {
    try { data = JSON.parse(text) } catch { data = { raw: text } }
  }
  if (!res.ok) throw new Error(data?.error || data?.msg || `Lỗi HTTP ${res.status}`)
  return { data, cache: res.headers.get('X-Cache') }
}

function qs(params = {}) {
  const sp = new URLSearchParams()
  Object.entries(params).forEach(([k, v]) => {
    if (v !== undefined && v !== null && v !== '') sp.set(k, String(v))
  })
  const s = sp.toString()
  return s ? `?${s}` : ''
}

export const api = {
  dashboard: () => req('/dashboard'),

  orgs: () => req('/orgs'),
  createOrg: (b) => req('/orgs', { method: 'POST', body: b }),
  updateOrg: (id, b) => req(`/orgs/${id}`, { method: 'PUT', body: b }),
  switchOrg: (b) => req('/orgs/switch', { method: 'POST', body: b }),
  resetOrg: () => req('/orgs/reset', { method: 'POST' }),

  departments: (params) => req(`/departments${qs(params)}`),
  deptTree: () => req('/departments/tree'),
  createDept: (b) => req('/departments', { method: 'POST', body: b }),
  updateDept: (id, b) => req(`/departments/${id}`, { method: 'PUT', body: b }),
  deleteDept: (id) => req(`/departments/${id}`, { method: 'DELETE' }),

  employees: (qOrParams, deptId) => {
    const params = typeof qOrParams === 'object' && qOrParams !== null ? qOrParams : { q: qOrParams, deptId }
    return req(`/employees${qs(params)}`)
  },
  employee: (id) => req(`/employees/${id}`),
  createEmployee: (b) => req('/employees', { method: 'POST', body: b }),
  updateEmployee: (id, b) => req(`/employees/${id}`, { method: 'PUT', body: b }),
  deleteEmployee: (id) => req(`/employees/${id}`, { method: 'DELETE' }),

  leaves: (statusOrParams) => {
    const params = typeof statusOrParams === 'object' && statusOrParams !== null ? statusOrParams : { status: statusOrParams }
    return req(`/leaves${qs(params)}`)
  },
  fileLeave: (b) => req('/leaves', { method: 'POST', body: b }),
  updateLeave: (id, b) => req(`/leaves/${id}`, { method: 'PUT', body: b }),
  approve: (id, approveOrBody) => req(`/leaves/${id}/approve`, {
    method: 'POST',
    body: typeof approveOrBody === 'object' ? approveOrBody : { approve: approveOrBody }
  }),
  cancelLeave: (id, reason) => req(`/leaves/${id}/cancel`, { method: 'POST', body: { reason } }),
  deleteLeave: (id) => req(`/leaves/${id}`, { method: 'DELETE' }),

  overtimes: (params) => req(`/overtimes${qs(params)}`),
  overtimeCaps: (empId, workDate) => req(`/overtimes/caps/${empId}${qs({ workDate })}`),
  createOvertime: (b) => req('/overtimes', { method: 'POST', body: b }),
  updateOvertime: (id, b) => req(`/overtimes/${id}`, { method: 'PUT', body: b }),
  submitOvertime: (id) => req(`/overtimes/${id}/submit`, { method: 'POST' }),
  approveOvertime: (id, b) => req(`/overtimes/${id}/approve`, { method: 'POST', body: b }),
  cancelOvertime: (id, reason) => req(`/overtimes/${id}/cancel`, { method: 'POST', body: { reason } }),
  deleteOvertime: (id) => req(`/overtimes/${id}`, { method: 'DELETE' }),

  commissionPolicies: () => req('/commission-policies'),
  saveCommissionPolicy: (b) => req('/commission-policies', { method: 'POST', body: b }),
  simulateCommission: (b) => req('/commissions/simulate', { method: 'POST', body: b }),
  commissions: (params) => req(`/commissions${qs(params)}`),
  createCommission: (b) => req('/commissions', { method: 'POST', body: b }),
  updateCommission: (id, b) => req(`/commissions/${id}`, { method: 'PUT', body: b }),
  approveCommission: (id, b) => req(`/commissions/${id}/approve`, { method: 'POST', body: b }),
  deleteCommission: (id) => req(`/commissions/${id}`, { method: 'DELETE' }),

  payrolls: (params) => req(`/payrolls${qs(params)}`),
  payroll: (id) => req(`/payrolls/${id}`),
  runPayroll: (period) => req('/payrolls', { method: 'POST', body: { period } }),
  closePayroll: (id) => req(`/payrolls/${id}/close`, { method: 'POST' }),
  reopenPayroll: (id, reason) => req(`/payrolls/${id}/reopen`, { method: 'POST', body: { reason } }),
  simulatePayroll: (b) => req('/payroll-simulate', { method: 'POST', body: b }),

  attendances: (periodOrParams) => {
    const params = typeof periodOrParams === 'object' && periodOrParams !== null ? periodOrParams : { period: periodOrParams }
    return req(`/attendances${qs(params)}`)
  },
  attSummary: (period) => req(`/attendance-summary${qs({ period })}`),
  checkIn: (id) => req(`/attendances/${id}/checkin`, { method: 'POST' }),
  checkOut: (id) => req(`/attendances/${id}/checkout`, { method: 'POST' }),

  payrollCostReport: (period) => req(`/reports/payroll-cost${qs({ period })}`),

  exportPayrollUrl: (id) => `${base}/payrolls/${id}/export`,
  exportExcelUrl: () => `${base}/export/hr.xlsx`,
  exportPdfUrl: () => `${base}/export/hr.pdf`,
  exportPayslipUrl: (id) => `${base}/export/employees/${id}/payslip.pdf`,
  exportPayrollCostExcelUrl: (period) => `${base}/export/payroll-cost.xlsx${qs({ period })}`,
  exportPayrollCostPdfUrl: (period) => `${base}/export/payroll-cost.pdf${qs({ period })}`
}

export const fmtMoney = (n) => Math.round(Number(n ?? 0)).toLocaleString('vi-VN') + 'đ'
export const fmtDate = (s) => s ? new Date(s).toLocaleDateString('vi-VN') : '—'

export function vnTodayIso() {
  try { return new Intl.DateTimeFormat('en-CA', { timeZone: 'Asia/Ho_Chi_Minh' }).format(new Date()) }
  catch { return new Date().toISOString().slice(0, 10) }
}
export function vnPeriodIso() { return vnTodayIso().slice(0, 7) }

export const LEAVETYPES = ['Phép năm', 'Nghỉ ốm', 'Không lương', 'Thai sản']
export const LEAVESESSIONS = ['Cả ngày', 'Buổi sáng (0.5)', 'Buổi chiều (0.5)']
export const LSTATUS = ['Chờ duyệt C1', 'Đã duyệt', 'Từ chối', 'Chờ duyệt C2 (HR)', 'Đã hủy']
export const EMPSTATUS = ['Đang làm', 'Nghỉ phép', 'Đã nghỉ việc']
export const OTTYPES = ['Ngày thường (150%)', 'Cuối tuần (200%)', 'Ngày lễ (300%)']
export const OTSTATUS = ['Nháp', 'Chờ duyệt C1', 'Chờ duyệt C2 (HR)', 'Đã duyệt', 'Từ chối', 'Đã hủy']
export const COMMMODES = ['Sales / TMĐT', 'KTV Xưởng']
export const COMMSTATUS = ['Nháp', 'Chờ duyệt', 'Đã duyệt', 'Từ chối', 'Đã chi trả']
export const WAGEREGIONS = [
  { value: 1, label: 'Vùng I (4.960.000đ)' },
  { value: 2, label: 'Vùng II (4.410.000đ)' },
  { value: 3, label: 'Vùng III (3.860.000đ)' },
  { value: 4, label: 'Vùng IV (3.450.000đ)' }
]
