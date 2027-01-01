import React, { useCallback, useEffect, useMemo, useState } from 'react'
import { HrPending } from '../components/hrMotion.jsx'
import { Link, useNavigate, useParams } from 'react-router-dom'
import {
  api,
  downloadExport,
  exportCurrentTable,
  fetchExportBlob,
  fmtDate,
  fmtMoney
} from '../api'
import { Badge, Field, Flash, HorizontalBarChart, Icon, WorkflowStepper } from '../components/EnterprisePrimitives'
import { openVinaPdfPreview, useVinaPageExport } from '../vinacore-ui/index.js'

function fmtDateTime(v) {
  if (!v) return '—'
  try {
    return new Date(v).toLocaleString('vi-VN', {
      day: '2-digit',
      month: '2-digit',
      year: 'numeric',
      hour: '2-digit',
      minute: '2-digit'
    })
  } catch {
    return String(v)
  }
}

export function PayrollDetailPage() {
  const { id } = useParams()
  const runId = Number(id)
  const navigate = useNavigate()

  const [run, setRun] = useState(null)
  const [bhxhRep, setBhxhRep] = useState(null)
  const [comms, setComms] = useState([])
  const [ots, setOts] = useState([])
  const [tab, setTab] = useState('lines')
  const [q, setQ] = useState('')
  const [deptFilter, setDeptFilter] = useState('')
  const [expandedEmpId, setExpandedEmpId] = useState(null)
  const [reopenMode, setReopenMode] = useState(false)
  const [reason, setReason] = useState('')
  const [loading, setLoading] = useState(true)
  const [busyAction, setBusyAction] = useState('')
  const [msg, setMsg] = useState(null)

  const load = useCallback(() => {
    if (!runId || Number.isNaN(runId)) {
      setLoading(false)
      return
    }
    setLoading(true)
    api.payroll(runId)
      .then(r => {
        const d = r.data
        setRun(d)
        if (d?.period) {
          Promise.allSettled([
            api.bhxhPitReport(d.period),
            api.commissions({ period: d.period }),
            api.overtimes({ period: d.period })
          ]).then(([bhR, cR, otR]) => {
            if (bhR.status === 'fulfilled') setBhxhRep(bhR.value?.data || null)
            if (cR.status === 'fulfilled') {
              const cd = cR.value?.data
              setComms(Array.isArray(cd) ? cd : (cd?.items || []))
            }
            if (otR.status === 'fulfilled') {
              const od = otR.value?.data
              setOts(Array.isArray(od) ? od : (od?.items || []))
            }
          })
        }
      })
      .catch(ex => setMsg({ ok: false, text: ex.message || 'Không tải được chi tiết kỳ bảng lương.' }))
      .finally(() => setLoading(false))
  }, [runId])

  useEffect(() => { load() }, [load])

  const lines = run?.lines || []

  const departments = useMemo(() => {
    const set = new Set(lines.map(l => l.deptName).filter(x => x && x !== '—'))
    return Array.from(set).sort()
  }, [lines])

  const filteredLines = useMemo(() => {
    const kw = q.trim().toLowerCase()
    return lines.filter(l => {
      if (deptFilter && l.deptName !== deptFilter) return false
      if (!kw) return true
      return `${l.employeeName} ${l.employeeCode} ${l.deptName}`.toLowerCase().includes(kw)
    })
  }, [lines, q, deptFilter])

  const totals = useMemo(() => {
    return lines.reduce((acc, l) => {
      acc.base += Number(l.baseSalary || 0)
      acc.ot += Number(l.overtimePay || 0)
      acc.otHours += Number(l.overtimeHours || 0)
      acc.comm += Number(l.commissionAmount || 0)
      acc.allow += Number(l.mealAllowance || 0) + Number(l.taxableAllowances || 0)
      acc.gross += Number(l.grossPay || 0)
      acc.bhxhEmp += Number(l.bhxhEmp || 0)
      acc.bhytEmp += Number(l.bhytEmp || 0)
      acc.bhtnEmp += Number(l.bhtnEmp || 0)
      acc.empIns += Number(l.totalEmpIns || 0)
      acc.bhxhEr += Number(l.bhxhEr || 0)
      acc.bhytEr += Number(l.bhytEr || 0)
      acc.bhtnEr += Number(l.bhtnEr || 0)
      acc.unionEr += Number(l.tradeUnionEr || 0)
      acc.erIns += Number(l.totalErIns || 0)
      acc.pit += Number(l.pitTax || 0)
      acc.pitCount += Number(l.pitTax || 0) > 0 ? 1 : 0
      acc.net += Number(l.net || 0)
      acc.ctc += Number(l.totalEmployerCost || 0)
      return acc
    }, {
      base: 0, ot: 0, otHours: 0, comm: 0, allow: 0, gross: 0,
      bhxhEmp: 0, bhytEmp: 0, bhtnEmp: 0, empIns: 0,
      bhxhEr: 0, bhytEr: 0, bhtnEr: 0, unionEr: 0, erIns: 0,
      pit: 0, pitCount: 0, net: 0, ctc: 0
    })
  }, [lines])

  const statutoryIns32 = totals.empIns + totals.bhxhEr + totals.bhytEr + totals.bhtnEr

  const exportExcelRun = useCallback(() => {
    if (!run) return Promise.resolve()
    return exportCurrentTable(
      'xlsx',
      `Bảng lương chi tiết kỳ ${run.period}`,
      ['Mã NV', 'Nhân viên', 'Phòng ban', 'Công', 'Lương PR', 'OT', 'Hoa hồng', 'Phụ cấp', 'Tổng Gross', 'BH 10.5%', 'TNCN', 'Thực nhận (Net)', 'CTC (DN)'],
      lines.map(l => [
        l.employeeCode || '', l.employeeName || '', l.deptName || '',
        `${l.paidDays}/${l.standardDays}`, Number(l.baseSalary || 0), Number(l.overtimePay || 0),
        Number(l.commissionAmount || 0), Number((l.mealAllowance || 0) + (l.taxableAllowances || 0)),
        Number(l.grossPay || 0), Number(l.totalEmpIns || 0), Number(l.pitTax || 0),
        Number(l.net || 0), Number(l.totalEmployerCost || 0)
      ]),
      `BangLuong_${run.period}`
    )
  }, [run, lines])

  const previewPayrollPdf = useCallback(async () => {
    if (!run) return
    setBusyAction('pdf')
    try {
      const blob = await fetchExportBlob(api.exportPayrollCostPdfUrl(run.period))
      openVinaPdfPreview(
        blob,
        `Bảng lương Tổng hợp Kỳ ${run.period} (A4)`,
        `MiniHR-BangLuong-${run.period}.pdf`
      )
    } catch (ex) {
      setMsg({ ok: false, text: ex.message || 'Không tạo được bản xem trước PDF bảng lương.' })
    } finally {
      setBusyAction('')
    }
  }, [run])

  const previewEmpPayslip = async (empId, empName, empCode) => {
    if (!run) return
    setBusyAction(`payslip-${empId}`)
    try {
      const blob = await fetchExportBlob(api.exportPayslipUrl(empId, run.period))
      openVinaPdfPreview(
        blob,
        `Phiếu lương ${run.period} — ${empCode} ${empName}`,
        `PhieuLuong-${empCode}-${run.period}.pdf`
      )
    } catch (ex) {
      setMsg({ ok: false, text: ex.message || 'Không tạo được phiếu lương PDF.' })
    } finally {
      setBusyAction('')
    }
  }

  const exportConfig = useMemo(() => {
    if (!run) return null
    return {
      screenKey: `hr-payroll-${run.id}`,
      title: `Bảng lương Chi tiết Kỳ ${run.period}`,
      onExportExcel: exportExcelRun,
      onExportPdf: () => downloadExport(api.exportPayrollCostPdfUrl(run.period), `MiniHR-BangLuong-${run.period}.pdf`)
    }
  }, [run, exportExcelRun])
  useVinaPageExport(exportConfig, [exportConfig])

  const handleRecalculate = async () => {
    if (!run || run.closed) return
    setBusyAction('recalc')
    try {
      const r = await api.recalculatePayroll(run.id)
      setMsg({ ok: true, text: r.data?.msg || 'Đã tính lại bảng lương.' })
      load()
    } catch (ex) {
      setMsg({ ok: false, text: ex.message })
    } finally {
      setBusyAction('')
    }
  }

  const handleClose = async () => {
    if (!run) return
    setBusyAction('close')
    try {
      const r = await api.closePayroll(run.id)
      setMsg({ ok: true, text: r.data?.msg || 'Đã chốt sổ bảng lương.' })
      setReopenMode(false)
      load()
    } catch (ex) {
      setMsg({ ok: false, text: ex.message })
    } finally {
      setBusyAction('')
    }
  }

  const handleReopen = async () => {
    if (!run) return
    if (!reason.trim() || reason.trim().length < 5) {
      setMsg({ ok: false, text: 'Cần nhập lý do mở lại kỳ bảng lương tối thiểu 5 ký tự.' })
      return
    }
    setBusyAction('reopen')
    try {
      const r = await api.reopenPayroll(run.id, reason.trim())
      setMsg({ ok: true, text: r.data?.msg || 'Đã mở lại kỳ bảng lương.' })
      setReopenMode(false)
      setReason('')
      load()
    } catch (ex) {
      setMsg({ ok: false, text: ex.message })
    } finally {
      setBusyAction('')
    }
  }

  const handleLockTransition = async (step) => {
    if (!run) return
    setBusyAction(`lock-${step}`)
    try {
      const r = step === 'submit'
        ? await api.submitPayrollLock(run.id, { note: 'Gửi khóa bảng lương kiểm tra' })
        : step === 'hr'
          ? await api.approvePayrollHr(run.id, { note: 'HR/C&B đã đối soát công, OT & BHXH/TNCN' })
          : await api.approvePayrollCfo(run.id, { note: 'CFO khóa cứng bất biến SHA-256' })
      setMsg({ ok: true, text: r.data?.msg || 'Đã chuyển trạng thái khóa lương.' })
      load()
    } catch (ex) {
      setMsg({ ok: false, text: ex.message })
    } finally {
      setBusyAction('')
    }
  }

  if (loading) {
    return <HrPending scene="ledger" label="Đang tải chi tiết kỳ bảng lương…" />
  }

  if (!run) {
    return (
      <div className="card">
        <Flash msg={msg || { ok: false, text: 'Không tìm thấy kỳ bảng lương.' }} />
        <button type="button" className="btn ghost sm" onClick={() => navigate('/payrolls')}>← Quay lại danh sách bảng lương</button>
      </div>
    )
  }

  const lockInfo = run.lockApproval || { stage: run.closed ? 'CfoLocked' : 'Draft', isImmutableLocked: false, approvalSteps: [] }
  const isImmutable = Boolean(lockInfo.isImmutableLocked)
  const gateIdx = lockInfo.stage === 'Disbursed' ? 3 : lockInfo.stage === 'CfoLocked' ? 2 : lockInfo.stage === 'HrApproved' ? 1 : 0
  const grossDelta = Math.round(totals.gross - Number(run.totalGross || 0))
  const netDelta = Math.round(totals.net - Number(run.total || 0))
  const ctcDelta = Math.round(totals.ctc - Number(run.totalEmployerCost || 0))

  const pitBracketBars = (bhxhRep?.bracketDistribution || []).map(b => ({
    code: `B${b.bracket}`,
    label: b.label,
    value: b.employeeCount
  }))

  return (
    <div className="hr-fullpage">
      <div className="hr-fp-header">
        <div className="hr-fp-crumb">
          <button type="button" className="btn ghost sm" onClick={() => navigate('/payrolls')}>
            ← Quay lại
          </button>
          <div className="breadcrumb">
            <Link to="/payrolls" className="hr-link">Kỳ tính lương</Link>
            <span>›</span>
            <strong>Bảng lương kỳ {run.period}</strong>
          </div>
        </div>

        <div className="hr-fp-title-row">
          <div style={{ minWidth: 0 }}>
            <div style={{ display: 'flex', alignItems: 'center', gap: 10, flexWrap: 'wrap' }}>
              <span className="detail-code-pill">PAYROLL {run.period}</span>
              <h1 style={{ margin: 0 }}>Bảng lương Chi tiết Kỳ {run.period}</h1>
              {run.closed ? <Badge text="Đã chốt sổ" css="success" /> : <Badge text="Đang mở · Chờ duyệt" css="info" />}
            </div>
            <div className="muted" style={{ marginTop: 4 }}>
              Khởi tạo: {fmtDateTime(run.createdAt)} · {lines.length} nhân sự · Tổng chi DN (CTC): <b>{fmtMoney(run.totalEmployerCost)}</b>
              {run.closedAt ? ` · Chốt sổ: ${fmtDateTime(run.closedAt)}` : ''}
            </div>
          </div>

          <div className="hr-fp-actions">
            {!run.closed && !isImmutable && (
              <button type="button" className="btn ghost sm" disabled={Boolean(busyAction)} onClick={handleRecalculate}>
                {busyAction === 'recalc' ? 'Đang tính lại…' : 'Tính lại lương'}
              </button>
            )}
            <button type="button" className="btn ghost sm" disabled={Boolean(busyAction)} onClick={previewPayrollPdf}>
              {busyAction === 'pdf' ? 'Đang dựng PDF…' : 'In Bảng lương A4'}
            </button>
            <button
              type="button"
              className="btn ghost sm"
              onClick={() => exportExcelRun().catch(ex => setMsg({ ok: false, text: ex.message }))}
            >
              Xuất Excel
            </button>
            <a href={api.exportPayrollUrl(run.id)} className="btn ghost sm">CSV</a>
            {!run.closed && !isImmutable ? (
              <button type="button" className="btn success sm" disabled={Boolean(busyAction)} onClick={handleClose}>
                {busyAction === 'close' ? 'Đang chốt…' : 'Chốt sổ bảng lương'}
              </button>
            ) : !isImmutable ? (
              <button type="button" className="btn warn sm" disabled={Boolean(busyAction)} onClick={() => setReopenMode(v => !v)}>
                Mở lại kỳ lương
              </button>
            ) : (
              <Badge text="Bất biến SHA-256" css="success" />
            )}
          </div>
        </div>
      </div>

      {/* PayrollApprovalGate: 3-Step Lock Chain */}
      <div className="card" style={{ padding: '14px 18px' }}>
        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 12, flexWrap: 'wrap', marginBottom: 10 }}>
          <div>
            <b style={{ fontSize: 13.5 }}>Cổng Phê duyệt Khóa Lương 3 Cấp (Draft → HR Checked → CFO Locked → Disbursed)</b>
            <div className="muted">
              {isImmutable
                ? `Đã khóa cứng bất biến bởi ${lockInfo.cfoApprovedBy || 'CFO'} · SHA-256: ${(lockInfo.lockHash || '').slice(0, 18)}…`
                : lockInfo.stage === 'HrApproved'
                  ? `HR (${lockInfo.hrApprovedBy || 'C&B'}) đã xác nhận — chờ CFO khóa cứng`
                  : lockInfo.stage === 'SubmittedLock'
                    ? `Đã gửi khóa bởi ${lockInfo.submittedBy || 'C&B'} — chờ HR kiểm tra`
                    : 'Bảng lương đang ở trạng thái Nháp (Draft), có thể tính lại trước khi gửi khóa.'}
            </div>
          </div>
          <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
            {lockInfo.stage === 'Draft' && !isImmutable && (
              <button type="button" className="btn sm" disabled={Boolean(busyAction)} onClick={() => handleLockTransition('submit')}>
                {busyAction === 'lock-submit' ? 'Đang gửi…' : '1. Gửi khóa (Submit Lock)'}
              </button>
            )}
            {lockInfo.stage === 'SubmittedLock' && !isImmutable && (
              <button type="button" className="btn sm" disabled={Boolean(busyAction)} onClick={() => handleLockTransition('hr')}>
                {busyAction === 'lock-hr' ? 'Đang duyệt…' : '2. HR Kiểm tra (Approve HR)'}
              </button>
            )}
            {lockInfo.stage === 'HrApproved' && !isImmutable && (
              <button type="button" className="btn success sm" disabled={Boolean(busyAction)} onClick={() => handleLockTransition('cfo')}>
                {busyAction === 'lock-cfo' ? 'Đang khóa cứng…' : '3. CFO Khóa cứng (Approve CFO)'}
              </button>
            )}
          </div>
        </div>
        <WorkflowStepper steps={['Draft (Nháp / Gửi khóa)', 'HR Checked (Đã kiểm tra)', 'CFO Locked (Bất biến SHA-256)', 'Disbursed (Chi trả)']} currentIdx={gateIdx} />
      </div>

      {reopenMode && run.closed && (
        <div className="card" style={{ borderColor: 'var(--warn-border)', background: 'var(--warn-bg)' }}>
          <Field label="Lý do mở lại kỳ bảng lương (bắt buộc ≥ 5 ký tự) *">
            <div style={{ display: 'flex', gap: 10, flexWrap: 'wrap' }}>
              <input
                style={{ flex: 1, minWidth: 240 }}
                value={reason}
                onChange={e => setReason(e.target.value)}
                placeholder="VD: Bổ sung phiếu hoa hồng TMĐT hoặc điều chỉnh công OT tháng..."
              />
              <button type="button" className="btn warn sm" disabled={busyAction === 'reopen'} onClick={handleReopen}>
                Xác nhận mở lại
              </button>
              <button type="button" className="btn ghost sm" onClick={() => { setReopenMode(false); setReason('') }}>
                Hủy
              </button>
            </div>
          </Field>
        </div>
      )}

      <Flash msg={msg} onClose={() => setMsg(null)} />

      {/* 4 KPI Cards */}
      <div className="kpi-grid">
        <div className="kpi">
          <div className="kpi-top">
            <span className="kpi-label">Tổng Gross</span>
            <span className="kpi-icon"><Icon name="chart" /></span>
          </div>
          <div className="kpi-val" style={{ fontSize: 19 }}>{fmtMoney(run.totalGross)}</div>
          <div className="kpi-sub">
            <span>{lines.length} nhân sự</span>
            <span className="muted">CTC: {fmtMoney(run.totalEmployerCost)}</span>
          </div>
        </div>
        <div className="kpi">
          <div className="kpi-top">
            <span className="kpi-label">Tổng Thực nhận (Net)</span>
            <span className="kpi-icon"><Icon name="finance" /></span>
          </div>
          <div className="kpi-val" style={{ color: 'var(--brand)', fontSize: 19 }}>{fmtMoney(run.total)}</div>
          <div className="kpi-sub">
            <span>TB: {lines.length ? fmtMoney(run.total / lines.length) : '0đ'} / NV</span>
            <span className="delta-up">Net Pay</span>
          </div>
        </div>
        <div className="kpi">
          <div className="kpi-top">
            <span className="kpi-label">Tổng BHXH 32% (NLĐ + DN)</span>
            <span className="kpi-icon"><Icon name="layers" /></span>
          </div>
          <div className="kpi-val" style={{ fontSize: 19 }}>{fmtMoney(statutoryIns32)}</div>
          <div className="kpi-sub">
            <span>NLĐ 10.5%: {fmtMoney(totals.empIns)}</span>
            <span>KPCĐ 2%: {fmtMoney(totals.unionEr)}</span>
          </div>
        </div>
        <div className="kpi">
          <div className="kpi-top">
            <span className="kpi-label">Tổng Thuế TNCN</span>
            <span className="kpi-icon"><Icon name="award" /></span>
          </div>
          <div className="kpi-val" style={{ color: totals.pit > 0 ? 'var(--err)' : 'var(--ok)', fontSize: 19 }}>{fmtMoney(totals.pit)}</div>
          <div className="kpi-sub">
            <span>{totals.pitCount}/{lines.length} NV phát sinh thuế</span>
            <span className="muted">Biểu 7 bậc VN</span>
          </div>
        </div>
      </div>

      {/* 4 Structured Tabs */}
      <div className="hr-tabs" role="tablist" aria-label="Phân mục Chi tiết Bảng lương">
        <button type="button" role="tab" aria-selected={tab === 'lines'} className={`hr-tab ${tab === 'lines' ? 'active' : ''}`} onClick={() => setTab('lines')}>
          1. Bảng lương chi tiết ({lines.length} NV)
        </button>
        <button type="button" role="tab" aria-selected={tab === 'statutory'} className={`hr-tab ${tab === 'statutory' ? 'active' : ''}`} onClick={() => setTab('statutory')}>
          2. Phân tích BHXH, BHYT, BHTN &amp; Thuế TNCN
        </button>
        <button type="button" role="tab" aria-selected={tab === 'comm-ot'} className={`hr-tab ${tab === 'comm-ot' ? 'active' : ''}`} onClick={() => setTab('comm-ot')}>
          3. Tổng hợp Hoa hồng &amp; OT ({comms.length + ots.length})
        </button>
        <button type="button" role="tab" aria-selected={tab === 'audit'} className={`hr-tab ${tab === 'audit' ? 'active' : ''}`} onClick={() => setTab('audit')}>
          4. Đối soát &amp; Nhật ký mở/chốt sổ ({(run.auditLogs || []).length})
        </button>
      </div>

      {/* TAB 1: Full-width 10-column payroll sheet + inline payslip breakdown */}
      {tab === 'lines' && (
        <div className="card" style={{ padding: 0 }}>
          <div className="card-header" style={{ margin: 0, padding: '14px 18px' }}>
            <div>
              <h2 className="card-title">Bảng lương Chi tiết Kỳ {run.period} (10 cột full-width)</h2>
              <div className="muted">Bấm vào dòng để mở giải trình phiếu lương trực tiếp, hoặc bấm mã/tên nhân viên để mở Hồ sơ 360°.</div>
            </div>
            <div style={{ display: 'flex', gap: 8, flexWrap: 'nowrap', alignItems: 'center' }}>
              <select style={{ width: 185 }} value={deptFilter} onChange={e => setDeptFilter(e.target.value)}>
                <option value="">— Tất cả phòng ban —</option>
                {departments.map(d => <option key={d} value={d}>{d}</option>)}
              </select>
              <input
                style={{ width: 210 }}
                value={q}
                onChange={e => setQ(e.target.value)}
                placeholder="Lọc mã NV / họ tên…"
              />
            </div>
          </div>

          <div className="table-wrap">
            <table data-no-row-detail="true" className="hr-payroll-table">
              <thead>
                <tr>
                  <th>Nhân viên</th>
                  <th className="right">Công</th>
                  <th className="right">Lương PR</th>
                  <th className="right">OT</th>
                  <th className="right">Hoa hồng</th>
                  <th className="right">Phụ cấp</th>
                  <th className="right">BH 10.5%</th>
                  <th className="right">TNCN</th>
                  <th className="right">Thực nhận</th>
                  <th className="right">CTC (DN)</th>
                </tr>
              </thead>
              <tbody>
                {filteredLines.map(l => {
                  const isExp = expandedEmpId === l.employeeId
                  const allowSum = Number(l.mealAllowance || 0) + Number(l.taxableAllowances || 0)
                  return (
                    <React.Fragment key={l.employeeId}>
                      <tr
                        className="clickable"
                        onClick={() => setExpandedEmpId(isExp ? null : l.employeeId)}
                        style={isExp ? { background: 'var(--brand-soft)' } : undefined}
                      >
                        <td>
                          <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
                            <span style={{ fontSize: 11, color: 'var(--brand)', width: 12 }}>{isExp ? '▾' : '▸'}</span>
                            <div>
                              <Link
                                to={`/employees/${l.employeeId}`}
                                className="hr-link"
                                onClick={e => e.stopPropagation()}
                              >
                                <b>{l.employeeName}</b>
                              </Link>
                              <div className="muted mono" style={{ fontSize: 11 }}>{l.employeeCode} · {l.deptName}</div>
                            </div>
                          </div>
                        </td>
                        <td className="right tnum">{l.paidDays}/{l.standardDays}</td>
                        <td className="right tnum">{fmtMoney(l.baseSalary)}</td>
                        <td className="right tnum">{fmtMoney(l.overtimePay)}</td>
                        <td className="right tnum">{fmtMoney(l.commissionAmount)}</td>
                        <td className="right tnum">{fmtMoney(allowSum)}</td>
                        <td className="right tnum">{fmtMoney(l.totalEmpIns)}</td>
                        <td className="right tnum" style={{ color: l.pitTax > 0 ? 'var(--err)' : undefined }}>{fmtMoney(l.pitTax)}</td>
                        <td className="right tnum"><b style={{ color: 'var(--brand)' }}>{fmtMoney(l.net)}</b></td>
                        <td className="right tnum muted">{fmtMoney(l.totalEmployerCost)}</td>
                      </tr>

                      {isExp && (
                        <tr>
                          <td colSpan={10} style={{ background: '#f8fafc', padding: 14 }}>
                            <div className="detail-section">
                              <div className="detail-section-head">
                                <span>Giải trình Phiếu lương · {l.employeeCode} — {l.employeeName} (Kỳ {run.period})</span>
                                <div style={{ display: 'flex', gap: 8 }}>
                                  <button
                                    type="button"
                                    className="btn xs ghost"
                                    disabled={busyAction === `payslip-${l.employeeId}`}
                                    onClick={() => previewEmpPayslip(l.employeeId, l.employeeName, l.employeeCode)}
                                  >
                                    Xem Phiếu lương PDF A4
                                  </button>
                                  <Link to={`/employees/${l.employeeId}`} className="btn xs">Mở Hồ sơ 360° →</Link>
                                </div>
                              </div>
                              <div className="hr-breakdown-grid">
                                <div className="detail-kv">
                                  <div className="detail-kv-label">Lương HĐ / Pro-rata ({l.paidDays}/{l.standardDays} công)</div>
                                  <div className="detail-kv-val tnum">{fmtMoney(l.contractBaseSalary)} → <b>{fmtMoney(l.baseSalary)}</b></div>
                                </div>
                                <div className="detail-kv">
                                  <div className="detail-kv-label">OT ({l.overtimeHours}h · Miễn thuế {fmtMoney(l.exemptOtAmount)})</div>
                                  <div className="detail-kv-val tnum">{fmtMoney(l.overtimePay)} · Hoa hồng: {fmtMoney(l.commissionAmount)}</div>
                                </div>
                                <div className="detail-kv">
                                  <div className="detail-kv-label">Tổng Thu nhập (Gross Pay)</div>
                                  <div className="detail-kv-val tnum"><b>{fmtMoney(l.grossPay)}</b> (Ăn ca: {fmtMoney(l.mealAllowance)} · PC chịu thuế: {fmtMoney(l.taxableAllowances)})</div>
                                </div>
                                <div className="detail-kv">
                                  <div className="detail-kv-label">Khấu trừ BH NLĐ 10.5% ({l.insEligible ? 'Đủ ĐK BHXH' : 'Miễn BH ≥14d'})</div>
                                  <div className="detail-kv-val tnum">BHXH {fmtMoney(l.bhxhEmp)} + BHYT {fmtMoney(l.bhytEmp)} + BHTN {fmtMoney(l.bhtnEmp)} = <b>-{fmtMoney(l.totalEmpIns)}</b></div>
                                </div>
                                <div className="detail-kv">
                                  <div className="detail-kv-label">Thuế TNCN ({l.dependentsCount} NPT · Vùng {l.wageRegion})</div>
                                  <div className="detail-kv-val tnum">Giảm trừ {fmtMoney((l.personalDeduction || 0) + (l.dependentDeduction || 0))} · TNTT {fmtMoney(l.assessableIncome)} → <b style={{ color: 'var(--err)' }}>-{fmtMoney(l.pitTax)}</b></div>
                                </div>
                                <div className="detail-kv">
                                  <div className="detail-kv-label">Chi phí Doanh nghiệp 23.5% &amp; Ngân hàng</div>
                                  <div className="detail-kv-val tnum">DN đóng {fmtMoney(l.totalErIns)} (CTC {fmtMoney(l.totalEmployerCost)}) · {l.bankName} {l.bankAccountNo}</div>
                                </div>
                              </div>
                            </div>
                          </td>
                        </tr>
                      )}
                    </React.Fragment>
                  )
                })}
                {filteredLines.length === 0 && (
                  <tr><td colSpan={10} className="muted center" style={{ padding: 24 }}>Không có dòng lương phù hợp bộ lọc.</td></tr>
                )}
              </tbody>
              <tfoot>
                <tr style={{ background: '#f8fafc' }}>
                  <td colSpan={2} style={{ fontWeight: 700, padding: '11px 12px' }}>TỔNG CỘNG ({filteredLines.length} NV)</td>
                  <td className="right tnum" style={{ fontWeight: 700 }}>{fmtMoney(filteredLines.reduce((s, l) => s + Number(l.baseSalary || 0), 0))}</td>
                  <td className="right tnum" style={{ fontWeight: 700 }}>{fmtMoney(filteredLines.reduce((s, l) => s + Number(l.overtimePay || 0), 0))}</td>
                  <td className="right tnum" style={{ fontWeight: 700 }}>{fmtMoney(filteredLines.reduce((s, l) => s + Number(l.commissionAmount || 0), 0))}</td>
                  <td className="right tnum" style={{ fontWeight: 700 }}>{fmtMoney(filteredLines.reduce((s, l) => s + Number(l.mealAllowance || 0) + Number(l.taxableAllowances || 0), 0))}</td>
                  <td className="right tnum" style={{ fontWeight: 700 }}>{fmtMoney(filteredLines.reduce((s, l) => s + Number(l.totalEmpIns || 0), 0))}</td>
                  <td className="right tnum" style={{ fontWeight: 700, color: 'var(--err)' }}>{fmtMoney(filteredLines.reduce((s, l) => s + Number(l.pitTax || 0), 0))}</td>
                  <td className="right tnum" style={{ fontWeight: 800, color: 'var(--brand)' }}>{fmtMoney(filteredLines.reduce((s, l) => s + Number(l.net || 0), 0))}</td>
                  <td className="right tnum" style={{ fontWeight: 700 }}>{fmtMoney(filteredLines.reduce((s, l) => s + Number(l.totalEmployerCost || 0), 0))}</td>
                </tr>
              </tfoot>
            </table>
          </div>
        </div>
      )}

      {/* TAB 2: Statutory BHXH / BHYT / BHTN & PIT */}
      {tab === 'statutory' && (
        <>
          <div className="charts-grid">
            <div className="card">
              <div className="card-header">
                <h2 className="card-title">Đối chiếu Tỷ lệ BHXH / BHYT / BHTN &amp; KPCĐ (NLĐ vs Doanh nghiệp)</h2>
                <span className="badge primary">Luật BHXH 2024–2026</span>
              </div>
              <div className="table-wrap">
                <table data-no-row-detail="true">
                  <thead>
                    <tr><th>Quỹ nghĩa vụ</th><th className="right">NLĐ đóng</th><th className="right">DN đóng</th><th className="right">Tổng nộp</th></tr>
                  </thead>
                  <tbody>
                    <tr>
                      <td><b>BHXH bắt buộc</b> (8% NLĐ + 17.5% DN)</td>
                      <td className="right tnum">{fmtMoney(totals.bhxhEmp)}</td>
                      <td className="right tnum">{fmtMoney(totals.bhxhEr)}</td>
                      <td className="right tnum"><b>{fmtMoney(totals.bhxhEmp + totals.bhxhEr)}</b></td>
                    </tr>
                    <tr>
                      <td><b>BHYT bắt buộc</b> (1.5% NLĐ + 3% DN)</td>
                      <td className="right tnum">{fmtMoney(totals.bhytEmp)}</td>
                      <td className="right tnum">{fmtMoney(totals.bhytEr)}</td>
                      <td className="right tnum"><b>{fmtMoney(totals.bhytEmp + totals.bhytEr)}</b></td>
                    </tr>
                    <tr>
                      <td><b>BHTN theo vùng I–IV</b> (1% NLĐ + 1% DN)</td>
                      <td className="right tnum">{fmtMoney(totals.bhtnEmp)}</td>
                      <td className="right tnum">{fmtMoney(totals.bhtnEr)}</td>
                      <td className="right tnum"><b>{fmtMoney(totals.bhtnEmp + totals.bhtnEr)}</b></td>
                    </tr>
                    <tr>
                      <td><b>Kinh phí Công đoàn</b> (2% DN)</td>
                      <td className="right tnum muted">0đ</td>
                      <td className="right tnum">{fmtMoney(totals.unionEr)}</td>
                      <td className="right tnum"><b>{fmtMoney(totals.unionEr)}</b></td>
                    </tr>
                    <tr style={{ background: 'var(--brand-soft)' }}>
                      <td><b>TỔNG CỘNG (10.5% NLĐ + 23.5% DN)</b></td>
                      <td className="right tnum"><b>{fmtMoney(totals.empIns)}</b></td>
                      <td className="right tnum"><b>{fmtMoney(totals.erIns)}</b></td>
                      <td className="right tnum" style={{ color: 'var(--brand)', fontWeight: 800 }}>{fmtMoney(totals.empIns + totals.erIns)}</td>
                    </tr>
                  </tbody>
                </table>
              </div>
            </div>

            <div className="card">
              <div className="card-header">
                <h2 className="card-title">Phân bố Bậc Thuế TNCN Lũy tiến 7 bậc</h2>
                <span className="muted">Tổng TNCN: {fmtMoney(totals.pit)}</span>
              </div>
              {pitBracketBars.length > 0 ? (
                <HorizontalBarChart data={pitBracketBars} unit="NV" />
              ) : (
                <div className="muted center" style={{ padding: 20 }}>Chưa có phân bố bậc thuế kỳ này.</div>
              )}
            </div>
          </div>

          <div className="card" style={{ padding: 0 }}>
            <div className="card-header" style={{ margin: 0, padding: '14px 18px' }}>
              <h2 className="card-title">Chi tiết Đóng BHXH &amp; Khấu trừ Thuế TNCN từng Nhân sự ({lines.length} NV)</h2>
              <Link to="/reports/bhxh-pit" className="btn xs ghost">Mở báo cáo D02-LT &amp; 05/KK →</Link>
            </div>
            <div className="table-wrap">
              <table data-no-row-detail="true">
                <thead>
                  <tr>
                    <th>Nhân viên</th><th>MST / Sổ BHXH</th><th className="right">Quỹ BHXH</th>
                    <th className="right">NLĐ 10.5%</th><th className="right">DN 23.5%</th>
                    <th className="right">Giảm trừ GC</th><th className="right">TN Tính thuế</th><th className="right">Thuế TNCN</th>
                  </tr>
                </thead>
                <tbody>
                  {lines.map(l => (
                    <tr key={l.employeeId}>
                      <td>
                        <Link to={`/employees/${l.employeeId}`} className="hr-link"><b>{l.employeeName}</b></Link>
                        <div className="muted mono" style={{ fontSize: 11 }}>{l.employeeCode} · Vùng {l.wageRegion} · {l.dependentsCount} NPT</div>
                      </td>
                      <td className="mono" style={{ fontSize: 11.5 }}>
                        <div>MST: {l.taxCode}</div>
                        <div className="muted">BHXH: {l.socialInsNo}</div>
                      </td>
                      <td className="right tnum">{fmtMoney(l.bhxhBhytBase)}</td>
                      <td className="right tnum">{fmtMoney(l.totalEmpIns)}</td>
                      <td className="right tnum">{fmtMoney(l.totalErIns)}</td>
                      <td className="right tnum">{fmtMoney((l.personalDeduction || 0) + (l.dependentDeduction || 0))}</td>
                      <td className="right tnum">{fmtMoney(l.assessableIncome)}</td>
                      <td className="right tnum"><b style={{ color: l.pitTax > 0 ? 'var(--err)' : 'var(--ok)' }}>{fmtMoney(l.pitTax)}</b></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </div>
        </>
      )}

      {/* TAB 3: Commissions & Overtimes Summary */}
      {tab === 'comm-ot' && (
        <>
          <div className="kpi-grid">
            <div className="kpi">
              <div className="kpi-label">Tổng tiền OT đã tính vào lương</div>
              <div className="kpi-val" style={{ color: 'var(--brand)', fontSize: 19 }}>{fmtMoney(totals.ot)}</div>
              <div className="kpi-sub"><span>{totals.otHours} giờ OT trong kỳ {run.period}</span></div>
            </div>
            <div className="kpi">
              <div className="kpi-label">Tổng Hoa hồng đã tính vào lương</div>
              <div className="kpi-val" style={{ color: 'var(--ok)', fontSize: 19 }}>{fmtMoney(totals.comm)}</div>
              <div className="kpi-sub"><span>{comms.length} phiếu hoa hồng kỳ {run.period}</span></div>
            </div>
            <div className="kpi">
              <div className="kpi-label">Số phiếu OT phát sinh kỳ {run.period}</div>
              <div className="kpi-val">{ots.length}</div>
              <div className="kpi-sub"><span>Đã duyệt: {ots.filter(o => o.status === 3).length} phiếu</span></div>
            </div>
            <div className="kpi">
              <div className="kpi-label">Hoa hồng chờ duyệt</div>
              <div className="kpi-val" style={{ color: 'var(--warn)' }}>{comms.filter(c => c.status <= 1).length}</div>
              <div className="kpi-sub"><span>Duyệt rồi bấm "Tính lại lương"</span></div>
            </div>
          </div>

          <div className="charts-grid">
            <div className="card" style={{ padding: 0 }}>
              <div className="card-header" style={{ margin: 0, padding: '14px 18px' }}>
                <h2 className="card-title">Phiếu Hoa hồng Kỳ {run.period} ({comms.length})</h2>
                <Link to="/commissions" className="btn xs ghost">Mở quản lý hoa hồng →</Link>
              </div>
              <div className="table-wrap">
                <table data-no-row-detail="true">
                  <thead>
                    <tr><th>Nhân viên</th><th>Mô hình</th><th className="right">Thực chi</th><th>Trạng thái</th></tr>
                  </thead>
                  <tbody>
                    {comms.map(c => (
                      <tr key={c.id}>
                        <td>
                          <Link to={`/employees/${c.employeeId}`} className="hr-link"><b>{c.employee}</b></Link>
                          <div className="muted mono" style={{ fontSize: 11 }}>{c.employeeCode} · {c.dept}</div>
                        </td>
                        <td><Badge text={c.modeName} css={c.mode === 0 ? 'primary' : 'info'} /></td>
                        <td className="right tnum"><b style={{ color: 'var(--brand)' }}>{fmtMoney(c.finalAmount)}</b></td>
                        <td><Badge text={c.statusText} css={c.statusCss} /></td>
                      </tr>
                    ))}
                    {comms.length === 0 && (
                      <tr><td colSpan={4} className="muted center" style={{ padding: 24 }}>Chưa có phiếu hoa hồng nào trong kỳ {run.period}.</td></tr>
                    )}
                  </tbody>
                </table>
              </div>
            </div>

            <div className="card" style={{ padding: 0 }}>
              <div className="card-header" style={{ margin: 0, padding: '14px 18px' }}>
                <h2 className="card-title">Phiếu Làm thêm giờ OT Kỳ {run.period} ({ots.length})</h2>
                <Link to="/overtimes" className="btn xs ghost">Mở quản lý OT →</Link>
              </div>
              <div className="table-wrap">
                <table data-no-row-detail="true">
                  <thead>
                    <tr><th>Ngày</th><th>Nhân viên</th><th className="right">Giờ OT</th><th className="right">Ước tính</th><th>Trạng thái</th></tr>
                  </thead>
                  <tbody>
                    {ots.map(o => (
                      <tr key={o.id}>
                        <td className="mono">{o.workDate}</td>
                        <td>
                          <Link to={`/employees/${o.employeeId}`} className="hr-link"><b>{o.employee}</b></Link>
                          <div className="muted" style={{ fontSize: 11 }}>{o.otTypeName}</div>
                        </td>
                        <td className="right tnum"><b>{o.hours}h</b></td>
                        <td className="right tnum">{fmtMoney(o.estPay)}</td>
                        <td><Badge text={o.statusText} css={o.statusCss} /></td>
                      </tr>
                    ))}
                    {ots.length === 0 && (
                      <tr><td colSpan={5} className="muted center" style={{ padding: 24 }}>Chưa có phiếu OT nào trong kỳ {run.period}.</td></tr>
                    )}
                  </tbody>
                </table>
              </div>
            </div>
          </div>
        </>
      )}

      {/* TAB 4: Reconciliation & Audit Logs */}
      {tab === 'audit' && (
        <>
          <div className="card">
            <div className="card-header">
              <h2 className="card-title">Kiểm tra Đối soát Sổ cái Kỳ {run.period}</h2>
              <Badge text={grossDelta === 0 && netDelta === 0 && ctcDelta === 0 ? 'Khớp 100% (0 chênh lệch)' : 'Cần tính lại'} css={grossDelta === 0 && netDelta === 0 && ctcDelta === 0 ? 'success' : 'warning'} />
            </div>
            <div className="hr-breakdown-grid">
              <div className="detail-kv">
                <div className="detail-kv-label">Đối soát Tổng Gross</div>
                <div className="detail-kv-val tnum">{fmtMoney(totals.gross)} vs {fmtMoney(run.totalGross)} · Chênh lệch: <b>{fmtMoney(grossDelta)}</b></div>
              </div>
              <div className="detail-kv">
                <div className="detail-kv-label">Đối soát Tổng Thực nhận (Net)</div>
                <div className="detail-kv-val tnum">{fmtMoney(totals.net)} vs {fmtMoney(run.total)} · Chênh lệch: <b>{fmtMoney(netDelta)}</b></div>
              </div>
              <div className="detail-kv">
                <div className="detail-kv-label">Đối soát Tổng chi DN (CTC)</div>
                <div className="detail-kv-val tnum">{fmtMoney(totals.ctc)} vs {fmtMoney(run.totalEmployerCost)} · Chênh lệch: <b>{fmtMoney(ctcDelta)}</b></div>
              </div>
              <div className="detail-kv">
                <div className="detail-kv-label">Mốc Khởi tạo / Chốt sổ / Mở lại</div>
                <div className="detail-kv-val">
                  Tạo: {fmtDateTime(run.createdAt)}
                  {run.closedAt ? ` · Chốt: ${fmtDateTime(run.closedAt)}` : ''}
                  {run.reopenedAt ? ` · Mở lại: ${fmtDateTime(run.reopenedAt)}` : ''}
                  {run.reopenReason ? ` (${run.reopenReason})` : ''}
                </div>
              </div>
            </div>
          </div>

          <div className="card" style={{ padding: 0 }}>
            <div className="card-header" style={{ margin: 0, padding: '14px 18px' }}>
              <h2 className="card-title">Nhật ký Mở / Chốt sổ &amp; Tính lại Bảng lương ({(run.auditLogs || []).length})</h2>
            </div>
            <div className="table-wrap">
              <table data-no-row-detail="true">
                <thead>
                  <tr><th>Thời gian</th><th>Tác nhân</th><th>Hành động</th><th>Đối tượng</th><th>Chi tiết</th></tr>
                </thead>
                <tbody>
                  {(run.auditLogs || []).map(a => (
                    <tr key={a.id}>
                      <td className="mono muted">{fmtDateTime(a.createdAt)}</td>
                      <td><b>{a.actor}</b></td>
                      <td><Badge text={a.action} css={a.action.includes('Reopen') ? 'warning' : a.action.includes('Close') ? 'success' : 'primary'} /></td>
                      <td className="mono">{a.entityName} #{a.entityId}</td>
                      <td>{a.summary}</td>
                    </tr>
                  ))}
                  {(run.auditLogs || []).length === 0 && (
                    <tr><td colSpan={5} className="muted center" style={{ padding: 24 }}>Chưa có nhật ký kiểm toán phát sinh cho kỳ bảng lương này.</td></tr>
                  )}
                </tbody>
              </table>
            </div>
          </div>
        </>
      )}
    </div>
  )
}
