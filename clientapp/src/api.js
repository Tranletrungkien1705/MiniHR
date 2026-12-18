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
  if (!res.ok) throw new Error(data?.message || data?.error || data?.msg || `Lỗi HTTP ${res.status}`)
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
  calculateOvertime: (b) => req('/overtimes/calculate', { method: 'POST', body: b }),

  shifts: () => req('/shifts'),
  saveShift: (b) => req('/shifts', { method: 'POST', body: b }),
  deleteShift: (id) => req(`/shifts/${id}`, { method: 'DELETE' }),
  shiftSchedules: (params) => req(`/shift-schedules${qs(params)}`),
  bulkAssignShift: (b) => req('/shift-schedules/bulk', { method: 'POST', body: b }),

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
  recalculatePayroll: (id) => req(`/payrolls/${id}/recalculate`, { method: 'POST' }),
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

  // Wave 2-3: ATS Recruitment
  requisitions: (params) => req(`/recruitment/requisitions${qs(params)}`),
  saveRequisition: (b) => req('/recruitment/requisitions', { method: 'POST', body: b }),
  candidates: (params) => req(`/recruitment/candidates${qs(params)}`),
  createCandidate: (b) => req('/recruitment/candidates', { method: 'POST', body: b }),
  advanceCandidate: (id, b) => req(`/recruitment/candidates/${id}/stage`, { method: 'POST', body: b }),
  scorecards: (candidateId) => req(`/recruitment/scorecards${qs({ candidateId })}`),
  createScorecard: (b) => req('/recruitment/scorecards', { method: 'POST', body: b }),

  // Wave 2-3: Checklists
  checklists: (params) => req(`/checklists${qs(params)}`),
  createChecklist: (b) => req('/checklists', { method: 'POST', body: b }),
  addChecklistItem: (id, b) => req(`/checklists/${id}/items`, { method: 'POST', body: b }),
  toggleChecklistItem: (itemId) => req(`/checklist-tasks/${itemId}/toggle`, { method: 'POST' }),
  deleteChecklist: (id) => req(`/checklists/${id}`, { method: 'DELETE' }),

  // Wave 2-3: OKR / KPI Performance
  perfCycles: () => req('/performance/cycles'),
  savePerfCycle: (b) => req('/performance/cycles', { method: 'POST', body: b }),
  perfReviews: (params) => req(`/performance/reviews${qs(params)}`),
  savePerfReview: (b) => req('/performance/reviews', { method: 'POST', body: b }),
  advancePerfReview: (id, b) => req(`/performance/reviews/${id}/advance`, { method: 'POST', body: b }),

  // Wave 2-3: Statutory Policies & Reports
  statutoryPolicies: () => req('/statutory-policies'),
  saveStatutoryPolicy: (b) => req('/statutory-policies', { method: 'POST', body: b }),
  payrollCostReport: (period) => req(`/reports/payroll-cost${qs({ period })}`),
  bhxhPitReport: (period) => req(`/reports/bhxh-pit${qs({ period })}`),
  auditLogs: (params) => req(`/reports/audit-logs${qs(params)}`),

  exportPayrollUrl: (id) => `${base}/payrolls/${id}/export`,
  exportExcelUrl: () => `${base}/export/hr.xlsx`,
  exportPdfUrl: () => `${base}/export/hr.pdf`,
  exportEmployeeProfileUrl: (id) => `${base}/export/employees/${id}/profile.pdf`,
  exportPayslipUrl: (id, period) => `${base}/export/employees/${id}/payslip.pdf${qs({ period })}`,
  exportOfferUrl: (candidateId) => `${base}/export/candidates/${candidateId}/offer.pdf`,
  exportPayrollCostExcelUrl: (period) => `${base}/export/payroll-cost.xlsx${qs({ period })}`,
  exportPayrollCostPdfUrl: (period) => `${base}/export/payroll-cost.pdf${qs({ period })}`,
  exportBhxhPitExcelUrl: (period) => `${base}/export/bhxh-pit.xlsx${qs({ period })}`,
  exportBhxhPitPdfUrl: (period) => `${base}/export/bhxh-pit.pdf${qs({ period })}`,

  // Track F14-HR: Luật BHXH 2024 · ESS Mobile PIN · Khóa Lương 3 cấp · 05/QTT-TNCN
  hrSuiteSummary: () => req('/hr-suite/summary'),
  hrSuiteStatutoryParams: () => req('/hr-suite/statutory-params'),
  hrSuiteUpdateStatutoryParams: (b) => req('/hr-suite/statutory-params', { method: 'PUT', body: b }),
  hrSuiteD02LtExportUrl: (period = '2026-12', format = 'csv') => `${base}/hr-suite/d02-lt/export${qs({ period, format })}`,
  hrSuiteEssRequests: (params) => req(`/hr-suite/ess/requests${qs(params)}`),
  hrSuiteCreateEssRequest: (b) => req('/hr-suite/ess/requests', { method: 'POST', body: b }),
  hrSuiteUnlockPayslip: (b) => req('/hr-suite/ess/payslip/unlock', { method: 'POST', body: b }),
  hrSuitePayrollLocks: (params) => req(`/hr-suite/payroll-locks${qs(params)}`),
  hrSuiteApprovePayrollStep: (id, b) => req(`/hr-suite/payroll-locks/${encodeURIComponent(id)}/approve-step`, { method: 'POST', body: b || {} }),
  hrSuiteBankBatchUrl: (id, bank = 'VCB') => `${base}/hr-suite/payroll-locks/${encodeURIComponent(id)}/bank-batch${qs({ bank })}`,
  hrSuitePit05Qtt: (params) => req(`/hr-suite/pit-05qtt${qs(params)}`),
  hrSuiteBatchIssuePitCert: (b) => req('/hr-suite/pit-05qtt/batch-issue-cert', { method: 'POST', body: b || {} }),

  // BIZ-DEPTH: Multi-step approvals, Shift Conflict Guard, Bulk actions, ESS & BI Drilldown/Snapshots
  advanceLeaveApproval: (id, b) => req(`/hr/leave-requests/${id}/advance-approval`, { method: 'POST', body: b }),
  bulkLeaveAction: (b) => req('/hr/leave-requests/bulk-action', { method: 'POST', body: b }),
  bulkEmployeeAction: (b) => req('/employees/bulk-action', { method: 'POST', body: b }),
  validateShiftConflicts: (b) => req('/hr/shifts/validate-conflicts', { method: 'POST', body: b }),
  payrollLockStatus: (id) => req(`/hr/payroll-runs/${id}/lock-status`),
  submitPayrollLock: (id, b) => req(`/hr/payroll-runs/${id}/submit-lock`, { method: 'POST', body: b || {} }),
  approvePayrollHr: (id, b) => req(`/hr/payroll-runs/${id}/approve-hr`, { method: 'POST', body: b || {} }),
  approvePayrollCfo: (id, b) => req(`/hr/payroll-runs/${id}/approve-cfo`, { method: 'POST', body: b || {} }),
  essMyPayslips: (params) => req(`/hr/ess/my-payslips${qs(params)}`),
  essMyLeaveBalance: (params) => req(`/hr/ess/my-leave-balance${qs(params)}`),
  essFileMyLeave: (b) => req('/hr/ess/my-leave-requests', { method: 'POST', body: b }),
  biDrilldown: (params) => req(`/bi/drilldown${qs(params)}`),
  createBiSnapshot: (b) => req('/bi/snapshots', { method: 'POST', body: b }),
  getBiSnapshot: (token) => req(`/bi/snapshots/${encodeURIComponent(token)}`),

  // Scheduled BI Pulses & Threshold Alert Rules
  biPulses: () => req('/bi/pulses'),
  createBiPulse: (b) => req('/bi/pulses', { method: 'POST', body: b }),
  updateBiPulse: (id, b) => req(`/bi/pulses/${id}`, { method: 'PUT', body: b }),
  deleteBiPulse: (id) => req(`/bi/pulses/${id}`, { method: 'DELETE' }),
  sendTestBiPulse: (id) => req(`/bi/pulses/${id}/send-test`, { method: 'POST' }),
  biAlertRules: () => req('/bi/alert-rules'),
  createBiAlertRule: (b) => req('/bi/alert-rules', { method: 'POST', body: b }),
  updateBiAlertRule: (id, b) => req(`/bi/alert-rules/${id}`, { method: 'PUT', body: b }),
  deleteBiAlertRule: (id) => req(`/bi/alert-rules/${id}`, { method: 'DELETE' }),
  biAlertEvents: (params) => req(`/bi/alert-rules/events${qs(params)}`),
  acknowledgeBiAlertEvent: (id) => req(`/bi/alert-rules/events/${id}/acknowledge`, { method: 'POST' }),
  evaluateBiAlertsNow: (b) => req('/bi/alert-rules/evaluate-now', { method: 'POST', body: b || {} })
}

export async function fetchExportBlob(url, opts = {}) {
  const headers = opts.body !== undefined ? { 'Content-Type': 'application/json' } : {}
  const res = await fetch(url, {
    method: opts.method || 'GET',
    credentials: 'same-origin',
    headers,
    body: opts.body !== undefined ? JSON.stringify(opts.body) : undefined
  })
  if (!res.ok) throw new Error(`Xuất tệp thất bại (HTTP ${res.status})`)
  return await res.blob()
}

export async function downloadExport(url, fallbackName, opts = {}) {
  const blob = await fetchExportBlob(url, opts)
  const blobUrl = URL.createObjectURL(blob)
  const a = document.createElement('a')
  a.href = blobUrl
  a.download = fallbackName
  document.body.appendChild(a)
  a.click()
  a.remove()
  setTimeout(() => URL.revokeObjectURL(blobUrl), 1500)
}

export function exportCurrentTable(kind, title, columns, rows, sheetName) {
  const url = kind === 'xlsx' ? `${base}/export/table.xlsx` : `${base}/export/table.pdf`
  const slug = String(title || 'minihr-export')
    .toLowerCase()
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .replace(/đ/g, 'd')
    .replace(/[^a-z0-9]+/g, '-')
    .replace(/(^-|-$)/g, '')
  return downloadExport(url, `${slug || 'minihr-export'}.${kind}`, {
    method: 'POST',
    body: { title, columns, rows, sheetName }
  })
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
export const REQSTATUS = ['Nháp', 'Đang tuyển', 'Đang phỏng vấn', 'Đã đóng', 'Đã hủy']
export const CANDSTAGES = ['Mới nộp CV', 'Sàng lọc CV', 'Phỏng vấn V1', 'Bài test Chuyên môn', 'Phỏng vấn GĐ', 'Đã gửi Offer', 'Đã nhận việc', 'Không phù hợp']
export const RECS = ['Rất nên tuyển', 'Đề xuất tuyển', 'Cân nhắc thêm', 'Không đạt']
export const CHECKFLOWS = ['Onboarding (Tiếp nhận)', 'Offboarding (Nghỉ việc)']
export const CHECKSTATUS = ['Chưa bắt đầu', 'Đang thực hiện', 'Hoàn tất']
export const PERFSTATUS = ['Mục tiêu Nháp', 'NV đã tự chấm', 'QL đã đánh giá', 'Đã hiệu chuẩn', 'NV đã xác nhận']
export const WAGEREGIONS = [
  { value: 1, label: 'Vùng I (4.960.000đ)' },
  { value: 2, label: 'Vùng II (4.410.000đ)' },
  { value: 3, label: 'Vùng III (3.860.000đ)' },
  { value: 4, label: 'Vùng IV (3.450.000đ)' }
]
