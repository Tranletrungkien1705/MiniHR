import React, { useCallback, useEffect, useMemo, useState } from 'react'
import { api, downloadExport, exportCurrentTable, fmtMoney } from '../api'
import { Badge, Field, Flash } from '../components/EnterprisePrimitives'
import {
  VinaAuditDiffDrawer,
  VinaFloatingBulkBar,
  VinaKpiStrip,
  VinaListToolbar,
  VinaSavedViewsBar,
  useVinaPageExport
} from '../vinacore-ui/index.js'

const TABS = [
  { id: 'bhxh', label: '1. Luật BHXH 2024 & D02-LT' },
  { id: 'ess', label: '2. Cổng Nhân viên ESS (PIN)' },
  { id: 'locks', label: '3. Khóa Lương 3 cấp & Lô Ngân hàng' },
  { id: 'pit', label: '4. Quyết toán 05/QTT-TNCN' }
]

const AUDIT_FIELD_LABELS = {
  approvalStep: 'Cấp phê duyệt (1 → 3)',
  status: 'Trạng thái bảng lương',
  isImmutableLocked: 'Khóa bất biến SHA-256',
  lockHash: 'Mã băm SHA-256',
  step2By: 'Kế toán trưởng duyệt',
  step3By: 'Giám đốc khóa cứng',
  varianceAlert: 'Cảnh báo biến động > 10%',
  referenceSalary: 'Mức tham chiếu BHXH 2024',
  bhxhBhytCap: 'Trần đóng BHXH/BHYT (20×)',
  minWageRegion1: 'Lương tối thiểu Vùng I',
  minWageRegion2: 'Lương tối thiểu Vùng II',
  minWageRegion3: 'Lương tối thiểu Vùng III',
  minWageRegion4: 'Lương tối thiểu Vùng IV',
  mandatoryContract1MonthPlus: 'Bắt buộc BHXH HĐ >= 1 tháng',
  mandatoryPartTimeEligible: 'Bắt buộc BHXH bán thời gian',
  mandatoryHouseholdOwner: 'Chủ hộ kinh doanh ĐKKD',
  personalDeduction: 'Giảm trừ bản thân',
  dependentDeduction: 'Giảm trừ người phụ thuộc'
}

const BANKS = [
  { code: 'VCB', name: 'Vietcombank (VCB)' },
  { code: 'TCB', name: 'Techcombank (TCB)' },
  { code: 'BIDV', name: 'BIDV iBank' },
  { code: 'MB', name: 'MBBank Biz (MB)' }
]

function fmtUtcShort(iso) {
  if (!iso) return '—'
  try {
    return new Date(iso).toLocaleString('vi-VN', {
      day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit'
    })
  } catch {
    return iso
  }
}

export function HrComplianceEssPage() {
  const [tab, setTab] = useState('bhxh')
  const [loading, setLoading] = useState(true)
  const [msg, setMsg] = useState(null)

  // Shared summary & tab data
  const [summary, setSummary] = useState(null)
  const [statutory, setStatutory] = useState(null)
  const [statForm, setStatForm] = useState(null)
  const [statSaving, setStatSaving] = useState(false)
  const [d02Period, setD02Period] = useState('2026-12')

  // Tab 2: ESS
  const [essItems, setEssItems] = useState([])
  const [essEmployees, setEssEmployees] = useState([])
  const [essSearch, setEssSearch] = useState('')
  const [essTypeFilter, setEssTypeFilter] = useState('all')
  const [essStatusFilter, setEssStatusFilter] = useState('all')
  const [essFormOpen, setEssFormOpen] = useState(false)
  const [essNew, setEssNew] = useState({
    employeeCode: 'NV0002',
    requestType: 'LEAVE',
    title: 'Xin nghỉ phép năm',
    fromDate: '2026-12-24',
    toDate: '2026-12-25',
    quantity: 2,
    reason: ''
  })
  const [essSubmitting, setEssSubmitting] = useState(false)

  // PIN unlock state
  const [pinEmpCode, setPinEmpCode] = useState('NV0001')
  const [pinInput, setPinInput] = useState('')
  const [pinPeriod, setPinPeriod] = useState('2026-12')
  const [pinBusy, setPinBusy] = useState(false)
  const [pinError, setPinError] = useState('')
  const [unlockedPayslip, setUnlockedPayslip] = useState(null)

  // Tab 3: Payroll Locks
  const [locks, setLocks] = useState([])
  const [lockSearch, setLockSearch] = useState('')
  const [lockStatusFilter, setLockStatusFilter] = useState('all')
  const [selectedBankByRun, setSelectedBankByRun] = useState({})
  const [approvingId, setApprovingId] = useState('')
  const [expandedJournalId, setExpandedJournalId] = useState('prl-2026-12')

  // Tab 4: PIT 05/QTT-TNCN
  const [pitItems, setPitItems] = useState([])
  const [pitSummary, setPitSummary] = useState(null)
  const [pitSearch, setPitSearch] = useState('')
  const [pitStatusFilter, setPitStatusFilter] = useState('all')
  const [selectedPitIds, setSelectedPitIds] = useState([])
  const [expandedPitId, setExpandedPitId] = useState(null)
  const [issuingCerts, setIssuingCerts] = useState(false)

  // Audit diff drawer
  const [auditDrawer, setAuditDrawer] = useState({ open: false, title: '', subtitle: '', entries: [] })

  const loadAll = useCallback(async () => {
    setLoading(true)
    try {
      const [sumR, statR, essR, lockR, pitR] = await Promise.all([
        api.hrSuiteSummary(),
        api.hrSuiteStatutoryParams(),
        api.hrSuiteEssRequests({}),
        api.hrSuitePayrollLocks({}),
        api.hrSuitePit05Qtt({ year: 2026 })
      ])
      setSummary(sumR.data)
      setStatutory(statR.data)
      setStatForm({ ...statR.data, note: '' })
      setEssItems(essR.data?.items || [])
      setEssEmployees(essR.data?.employees || [])
      setLocks(lockR.data?.items || [])
      setPitItems(pitR.data?.items || [])
      setPitSummary(pitR.data?.summary || null)
    } catch (e) {
      setMsg({ ok: false, text: e?.message || 'Không tải được dữ liệu phân hệ BHXH 2024 & ESS.' })
    } finally {
      setLoading(false)
    }
  }, [])

  useEffect(() => { loadAll() }, [loadAll])

  // Page-level Excel/PDF export integration with MiniHR subbar
  const exportConfig = useMemo(() => {
    if (tab === 'pit') {
      const cols = ['Mã NV', 'Họ và tên', 'MST', 'NPT', 'Thu nhập năm', 'BHXH năm', 'TN tính thuế', 'Bậc cao nhất', 'Thuế TNCN năm', 'Chứng từ NĐ 70']
      const rows = pitItems.map(x => [
        x.employeeCode, x.fullName, x.taxCode, x.dependentsCount,
        Number(x.annualGrossIncome), Number(x.annualInsuranceDeduction), Number(x.annualTaxableIncome),
        `Bậc ${x.highestBracket}`, Number(x.annualPitPayable), x.certSerial || 'Chưa cấp'
      ])
      return {
        screenKey: 'hr-compliance-pit',
        title: 'Quyết toán 05/QTT-TNCN Năm 2026',
        onExportExcel: () => exportCurrentTable('xlsx', 'Quyet-Toan-05-QTT-TNCN-2026', cols, rows, '05QTT'),
        onExportPdf: () => exportCurrentTable('pdf', 'Quyết toán Thuế TNCN 05/QTT-TNCN 2026', cols, rows)
      }
    }
    if (tab === 'locks') {
      const cols = ['Kỳ lương', 'Tiêu đề', 'Quân số', 'Gross', 'Biến động (%)', 'Thực lĩnh NET', 'Cấp duyệt', 'SHA-256']
      const rows = locks.map(x => [
        x.period, x.title, x.employeeCount, Number(x.grossTotal), `${x.variancePct}%`, Number(x.totalNetPay), x.statusLabel, x.lockHash ? x.lockHash.slice(0, 16) : 'Chưa khóa'
      ])
      return {
        screenKey: 'hr-compliance-locks',
        title: 'Khóa Bảng lương 3 cấp & Lô Ngân hàng',
        onExportExcel: () => exportCurrentTable('xlsx', 'Khoa-Bang-Luong-3-Cap', cols, rows, 'KhoaLuong'),
        onExportPdf: () => exportCurrentTable('pdf', 'Khóa Bảng lương 3 cấp SHA-256', cols, rows)
      }
    }
    return {
      screenKey: 'hr-compliance-d02lt',
      title: `Mẫu D02-LT BHXH 2024 Kỳ ${d02Period}`,
      onExportExcel: () => downloadExport(api.hrSuiteD02LtExportUrl(d02Period, 'csv'), `D02-LT-BHXH2024-${d02Period}.csv`),
      onExportPdf: () => downloadExport(api.exportBhxhPitPdfUrl(d02Period), `BHXH-TNCN-${d02Period}.pdf`)
    }
  }, [tab, pitItems, locks, d02Period])
  useVinaPageExport(exportConfig, [exportConfig])

  // KPI strip across the entire F14 HR suite
  const kpiItems = useMemo(() => [
    {
      key: 'bhxh',
      label: 'Mức tham chiếu BHXH 2024',
      value: statutory ? fmtMoney(statutory.referenceSalary) : '2.340.000đ',
      delta: `Trần ${statutory ? fmtMoney(statutory.bhxhBhytCap) : '46.800.000đ'}`,
      deltaType: 'up',
      subtext: 'Luật 41/2024 · HĐ >= 1 tháng',
      tone: 'brand',
      onClick: () => setTab('bhxh')
    },
    {
      key: 'ess',
      label: 'Yêu cầu Cổng ESS (Mobile)',
      value: String(summary?.ess?.totalRequests ?? essItems.length),
      delta: `${summary?.ess?.pendingRequests ?? 0} chờ duyệt`,
      deltaType: (summary?.ess?.pendingRequests ?? 0) > 0 ? 'warn' : 'up',
      subtext: 'Phiếu lương bảo vệ PIN NĐ 13',
      tone: 'info',
      onClick: () => setTab('ess')
    },
    {
      key: 'locks',
      label: 'Kỳ lương khóa cứng SHA-256',
      value: `${summary?.payrollLocks?.lockedCount ?? 0} / ${summary?.payrollLocks?.totalRuns ?? locks.length}`,
      delta: (summary?.payrollLocks?.varianceAlertCount ?? 0) > 0
        ? `${summary.payrollLocks.varianceAlertCount} cảnh báo >10%`
        : 'Ổn định',
      deltaType: (summary?.payrollLocks?.varianceAlertCount ?? 0) > 0 ? 'down' : 'up',
      subtext: 'VCB · TCB · BIDV · MB · 334/338',
      tone: (summary?.payrollLocks?.varianceAlertCount ?? 0) > 0 ? 'warn' : 'ok',
      onClick: () => setTab('locks')
    },
    {
      key: 'pit',
      label: 'Chứng từ TNCN 05/QTT (NĐ 70)',
      value: `${pitSummary?.issuedCertCount ?? 0} / ${pitSummary?.totalRecords ?? pitItems.length}`,
      delta: fmtMoney(pitSummary?.totalAnnualPitPayable ?? 0),
      deltaType: 'up',
      subtext: `${pitSummary?.pendingCertCount ?? 0} hồ sơ chờ phát hành`,
      tone: 'ok',
      onClick: () => setTab('pit')
    }
  ], [statutory, summary, essItems.length, locks.length, pitSummary, pitItems.length])

  // Handlers
  const saveStatutoryParams = async (e) => {
    e.preventDefault()
    if (!statForm) return
    setStatSaving(true)
    try {
      const payload = {
        referenceSalary: Number(statForm.referenceSalary),
        bhxhCapMultiplier: Number(statForm.bhxhCapMultiplier),
        minWageRegion1: Number(statForm.minWageRegion1),
        minWageRegion2: Number(statForm.minWageRegion2),
        minWageRegion3: Number(statForm.minWageRegion3),
        minWageRegion4: Number(statForm.minWageRegion4),
        empBhxhRate: Number(statForm.empBhxhRate),
        empBhytRate: Number(statForm.empBhytRate),
        empBhtnRate: Number(statForm.empBhtnRate),
        erBhxhRate: Number(statForm.erBhxhRate),
        erBhytRate: Number(statForm.erBhytRate),
        erBhtnRate: Number(statForm.erBhtnRate),
        erTradeUnionRate: Number(statForm.erTradeUnionRate),
        mandatoryContract1MonthPlus: Boolean(statForm.mandatoryContract1MonthPlus),
        mandatoryPartTimeEligible: Boolean(statForm.mandatoryPartTimeEligible),
        mandatoryHouseholdOwner: Boolean(statForm.mandatoryHouseholdOwner),
        personalDeduction: Number(statForm.personalDeduction),
        dependentDeduction: Number(statForm.dependentDeduction),
        effectiveDate: statForm.effectiveDate,
        legalBasis: statForm.legalBasis,
        note: statForm.note || 'Cập nhật định mức BHXH 2024 & Thuế TNCN'
      }
      const r = await api.hrSuiteUpdateStatutoryParams(payload)
      setStatutory(r.data)
      setStatForm({ ...r.data, note: '' })
      setMsg({ ok: true, text: 'Đã lưu tham số Luật BHXH 2024 & ghi nhận Audit Diff thành công.' })
      loadAll()
    } catch (err) {
      setMsg({ ok: false, text: err?.message || 'Lưu tham số thất bại.' })
    } finally {
      setStatSaving(false)
    }
  }

  const handleDownloadD02Lt = async (format) => {
    try {
      await downloadExport(api.hrSuiteD02LtExportUrl(d02Period, format), `D02-LT-BHXH2024-${d02Period}.${format}`)
      setMsg({ ok: true, text: `Đã xuất mẫu D02-LT BHXH điện tử kỳ ${d02Period} (.${format}).` })
    } catch (e) {
      setMsg({ ok: false, text: e?.message || 'Xuất D02-LT thất bại.' })
    }
  }

  const handleUnlockPayslip = async (e) => {
    e.preventDefault()
    setPinError('')
    setPinBusy(true)
    try {
      const r = await api.hrSuiteUnlockPayslip({
        employeeCode: pinEmpCode,
        pin: pinInput.trim(),
        period: pinPeriod
      })
      setUnlockedPayslip(r.data)
      setMsg({ ok: true, text: `Đã xác thực PIN NĐ 13/2023 cho ${r.data.employeeCode} — ${r.data.fullName}.` })
    } catch (err) {
      setUnlockedPayslip(null)
      setPinError(err?.message || 'Mã PIN không đúng.')
    } finally {
      setPinBusy(false)
    }
  }

  const handleCreateEss = async (e) => {
    e.preventDefault()
    setEssSubmitting(true)
    try {
      const r = await api.hrSuiteCreateEssRequest({
        ...essNew,
        quantity: Number(essNew.quantity) || 1
      })
      setMsg({ ok: true, text: `Đã gửi yêu cầu ESS ${r.data.requestCode} thành công.` })
      setEssFormOpen(false)
      setEssNew(prev => ({ ...prev, reason: '' }))
      loadAll()
    } catch (err) {
      setMsg({ ok: false, text: err?.message || 'Gửi yêu cầu ESS thất bại.' })
    } finally {
      setEssSubmitting(false)
    }
  }

  const handleAdvanceStep = async (run) => {
    setApprovingId(run.id)
    try {
      const nextLabel = run.approvalStep === 1 ? 'Lê Hoàng Cường (Kế toán trưởng)' : 'Trịnh Minh Quân (Giám đốc)'
      const r = await api.hrSuiteApprovePayrollStep(run.id, {
        actorName: nextLabel,
        note: run.approvalStep === 1
          ? 'Đã đối chiếu công, BHXH 2024 & bút toán 334/338'
          : 'Phê duyệt khóa cứng SHA-256 bất biến & xuất lô chuyển khoản ngân hàng'
      })
      const updated = r.data?.item
      setMsg({
        ok: true,
        text: updated?.isImmutableLocked
          ? `Đã khóa cứng SHA-256 kỳ ${updated.period} (${updated.lockHash.slice(0, 16)}…).`
          : `Đã duyệt Bước ${updated?.approvalStep}/3 kỳ ${updated?.period}.`
      })
      await loadAll()
      if (updated?.auditEntries?.length) {
        setAuditDrawer({
          open: true,
          title: `Audit Diff · Bảng lương kỳ ${updated.period}`,
          subtitle: `${updated.statusLabel}${updated.lockHash ? ` · SHA-256: ${updated.lockHash.slice(0, 18)}…` : ''}`,
          entries: updated.auditEntries
        })
      }
    } catch (err) {
      setMsg({ ok: false, text: err?.message || 'Không thể phê duyệt bước bảng lương.' })
    } finally {
      setApprovingId('')
    }
  }

  const handleDownloadBankBatch = async (run) => {
    const bank = selectedBankByRun[run.id] || 'VCB'
    try {
      await downloadExport(api.hrSuiteBankBatchUrl(run.id, bank), `LoLuong-${run.period}-${bank}.csv`)
      setMsg({ ok: true, text: `Đã xuất lô chuyển khoản ngân hàng ${bank} kỳ ${run.period}.` })
    } catch (e) {
      setMsg({ ok: false, text: e?.message || 'Xuất lô ngân hàng thất bại.' })
    }
  }

  const handleBatchIssuePitCerts = async (idsToIssue) => {
    setIssuingCerts(true)
    try {
      const r = await api.hrSuiteBatchIssuePitCert({
        ids: idsToIssue && idsToIssue.length > 0 ? idsToIssue : null,
        taxYear: 2026,
        symbol: '1C26TVC'
      })
      setMsg({
        ok: true,
        text: `Đã phát hành ${r.data.issuedCount} chứng từ khấu trừ thuế TNCN điện tử NĐ 70/2025 (bỏ qua ${r.data.skippedCount} đã cấp).`
      })
      setSelectedPitIds([])
      loadAll()
    } catch (err) {
      setMsg({ ok: false, text: err?.message || 'Phát hành chứng từ NĐ 70 thất bại.' })
    } finally {
      setIssuingCerts(false)
    }
  }

  // Filtered datasets
  const filteredEss = useMemo(() => {
    const q = essSearch.trim().toLowerCase()
    return essItems.filter(x => {
      if (essTypeFilter !== 'all' && x.requestType !== essTypeFilter) return false
      if (essStatusFilter !== 'all' && x.status !== essStatusFilter) return false
      if (q && !`${x.requestCode} ${x.employeeCode} ${x.employeeName} ${x.title} ${x.reason}`.toLowerCase().includes(q)) return false
      return true
    })
  }, [essItems, essSearch, essTypeFilter, essStatusFilter])

  const filteredLocks = useMemo(() => {
    const q = lockSearch.trim().toLowerCase()
    return locks.filter(x => {
      if (lockStatusFilter === 'LOCKED' && !x.isImmutableLocked) return false
      if (lockStatusFilter === 'PENDING' && x.isImmutableLocked) return false
      if (lockStatusFilter === 'ALERT' && !x.varianceAlert) return false
      if (q && !`${x.period} ${x.title} ${x.lockHash}`.toLowerCase().includes(q)) return false
      return true
    })
  }, [locks, lockSearch, lockStatusFilter])

  const filteredPit = useMemo(() => {
    const q = pitSearch.trim().toLowerCase()
    return pitItems.filter(x => {
      if (pitStatusFilter !== 'all' && x.certStatus !== pitStatusFilter) return false
      if (q && !`${x.employeeCode} ${x.fullName} ${x.taxCode} ${x.certSerial} ${x.department}`.toLowerCase().includes(q)) return false
      return true
    })
  }, [pitItems, pitSearch, pitStatusFilter])

  const togglePitSelect = (id) => {
    setSelectedPitIds(prev => prev.includes(id) ? prev.filter(x => x !== id) : [...prev, id])
  }

  const selectedEmpHint = useMemo(() => essEmployees.find(e => e.code === pinEmpCode), [essEmployees, pinEmpCode])

  return (
    <div style={{ minWidth: 0, maxWidth: '100%' }}>
      <div className="toolbar" style={{ marginBottom: 10 }}>
        <div style={{ minWidth: 0 }}>
          <h1>BHXH 2024 · Cổng ESS (PIN) · Khóa Lương 3 cấp · 05/QTT-TNCN</h1>
          <div className="muted">
            Tuân thủ Luật BHXH 41/2024/QH15 (hiệu lực 01/07/2025), NĐ 13/2023/NĐ-CP bảo vệ phiếu lương bằng PIN, khóa lương SHA-256 3 cấp &amp; Chứng từ khấu trừ TNCN NĐ 70/2025.
          </div>
        </div>
        <div className="sp" />
        <button
          type="button"
          className="btn ghost sm"
          onClick={() => setAuditDrawer({
            open: true,
            title: 'Lịch sử Audit Diff · Tham số BHXH 2024',
            subtitle: statutory?.legalBasis || 'Luật BHXH 41/2024/QH15',
            entries: statutory?.auditEntries || []
          })}
        >
          Nhật ký Audit Diff
        </button>
        <button type="button" className="btn sm" onClick={loadAll} disabled={loading}>
          {loading ? 'Đang tải...' : 'Làm mới'}
        </button>
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      <VinaKpiStrip items={kpiItems} activeKey={tab} loading={loading && !statutory} />

      <div className="hr-tabs" role="tablist" aria-label="Phân hệ tuân thủ HR 2025-2026" style={{ maxWidth: '100%', marginTop: 12 }}>
        {TABS.map(t => (
          <button
            key={t.id}
            type="button"
            role="tab"
            aria-selected={tab === t.id}
            className={`hr-tab ${tab === t.id ? 'active' : ''}`}
            onClick={() => setTab(t.id)}
          >
            {t.label}
          </button>
        ))}
      </div>

      {/* TAB 1: LUẬT BHXH 2024 & D02-LT */}
      {tab === 'bhxh' && statForm && (
        <div style={{ display: 'grid', gap: 16 }}>
          <div className="card">
            <div className="card-header">
              <div>
                <h2 className="card-title">Tham số Luật BHXH 41/2024/QH15 (Hiệu lực 01/07/2025) &amp; NĐ 74/2024</h2>
                <div className="muted">Cập nhật lần cuối bởi <b>{statForm.updatedBy}</b> lúc {fmtUtcShort(statForm.updatedAtUtc)}</div>
              </div>
              <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap', alignItems: 'center' }}>
                <input
                  type="month"
                  value={d02Period}
                  onChange={e => setD02Period(e.target.value)}
                  style={{ width: 145 }}
                  aria-label="Kỳ xuất D02-LT"
                />
                <button type="button" className="btn sm success" onClick={() => handleDownloadD02Lt('csv')}>
                  Xuất Mẫu D02-LT (.CSV)
                </button>
                <button type="button" className="btn sm ghost" onClick={() => handleDownloadD02Lt('tsv')}>
                  Xuất D02-LT (.TSV)
                </button>
              </div>
            </div>

            <form onSubmit={saveStatutoryParams} style={{ display: 'grid', gap: 14 }}>
              <div className="form-grid">
                <Field label="Ngày hiệu lực Luật BHXH 2024">
                  <input value={statForm.effectiveDate || ''} onChange={e => setStatForm({ ...statForm, effectiveDate: e.target.value })} />
                </Field>
                <Field label="Mức tham chiếu BHXH 2024 (VNĐ)">
                  <input type="number" step="10000" value={statForm.referenceSalary} onChange={e => setStatForm({ ...statForm, referenceSalary: e.target.value })} />
                </Field>
                <Field label="Hệ số trần BHXH/BHYT (mặc định 20×)">
                  <input type="number" value={statForm.bhxhCapMultiplier} onChange={e => setStatForm({ ...statForm, bhxhCapMultiplier: e.target.value })} />
                </Field>
                <Field label="Trần đóng BHXH/BHYT tính tự động">
                  <input readOnly className="mono" value={fmtMoney(Number(statForm.referenceSalary || 0) * Number(statForm.bhxhCapMultiplier || 20))} />
                </Field>
              </div>

              <div className="form-grid">
                <Field label="Lương tối thiểu Vùng I (VNĐ)">
                  <input type="number" step="10000" value={statForm.minWageRegion1} onChange={e => setStatForm({ ...statForm, minWageRegion1: e.target.value })} />
                </Field>
                <Field label="Lương tối thiểu Vùng II (VNĐ)">
                  <input type="number" step="10000" value={statForm.minWageRegion2} onChange={e => setStatForm({ ...statForm, minWageRegion2: e.target.value })} />
                </Field>
                <Field label="Lương tối thiểu Vùng III (VNĐ)">
                  <input type="number" step="10000" value={statForm.minWageRegion3} onChange={e => setStatForm({ ...statForm, minWageRegion3: e.target.value })} />
                </Field>
                <Field label="Lương tối thiểu Vùng IV (VNĐ)">
                  <input type="number" step="10000" value={statForm.minWageRegion4} onChange={e => setStatForm({ ...statForm, minWageRegion4: e.target.value })} />
                </Field>
              </div>

              <div className="form-grid">
                <Field label="BHXH NLĐ (%)">
                  <input type="number" step="0.1" value={statForm.empBhxhRate} onChange={e => setStatForm({ ...statForm, empBhxhRate: e.target.value })} />
                </Field>
                <Field label="BHYT NLĐ (%)">
                  <input type="number" step="0.1" value={statForm.empBhytRate} onChange={e => setStatForm({ ...statForm, empBhytRate: e.target.value })} />
                </Field>
                <Field label="BHTN NLĐ (%)">
                  <input type="number" step="0.1" value={statForm.empBhtnRate} onChange={e => setStatForm({ ...statForm, empBhtnRate: e.target.value })} />
                </Field>
                <Field label="BHXH DN (%) / BHYT DN (%) / BHTN DN (%)">
                  <div style={{ display: 'grid', gridTemplateColumns: 'repeat(3, minmax(0, 1fr))', gap: 6 }}>
                    <input type="number" step="0.1" value={statForm.erBhxhRate} onChange={e => setStatForm({ ...statForm, erBhxhRate: e.target.value })} title="BHXH DN" />
                    <input type="number" step="0.1" value={statForm.erBhytRate} onChange={e => setStatForm({ ...statForm, erBhytRate: e.target.value })} title="BHYT DN" />
                    <input type="number" step="0.1" value={statForm.erBhtnRate} onChange={e => setStatForm({ ...statForm, erBhtnRate: e.target.value })} title="BHTN DN" />
                  </div>
                </Field>
              </div>

              <div className="form-grid">
                <Field label="Giảm trừ bản thân TNCN (VNĐ/tháng)">
                  <input type="number" step="100000" value={statForm.personalDeduction} onChange={e => setStatForm({ ...statForm, personalDeduction: e.target.value })} />
                </Field>
                <Field label="Giảm trừ người phụ thuộc (VNĐ/người)">
                  <input type="number" step="100000" value={statForm.dependentDeduction} onChange={e => setStatForm({ ...statForm, dependentDeduction: e.target.value })} />
                </Field>
                <Field label="Ghi chú thay đổi (lưu Audit Diff)">
                  <input placeholder="VD: Cập nhật theo Nghị định mới..." value={statForm.note || ''} onChange={e => setStatForm({ ...statForm, note: e.target.value })} />
                </Field>
              </div>

              <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(240px, 1fr))', gap: 10, padding: '12px 14px', borderRadius: 10, background: '#ecfdf5', border: '1px solid #a7f3d0' }}>
                <label style={{ display: 'flex', alignItems: 'center', gap: 8, margin: 0, cursor: 'pointer', color: '#065f46' }}>
                  <input type="checkbox" style={{ width: 16, height: 16 }} checked={Boolean(statForm.mandatoryContract1MonthPlus)} onChange={e => setStatForm({ ...statForm, mandatoryContract1MonthPlus: e.target.checked })} />
                  <span>Bắt buộc đóng BHXH với HĐLĐ từ đủ <b>&gt;= 1 tháng</b> (Luật 41/2024)</span>
                </label>
                <label style={{ display: 'flex', alignItems: 'center', gap: 8, margin: 0, cursor: 'pointer', color: '#065f46' }}>
                  <input type="checkbox" style={{ width: 16, height: 16 }} checked={Boolean(statForm.mandatoryPartTimeEligible)} onChange={e => setStatForm({ ...statForm, mandatoryPartTimeEligible: e.target.checked })} />
                  <span>Mở rộng BHXH bắt buộc cho <b>nhân viên bán thời gian</b> (&gt;= mức tham chiếu)</span>
                </label>
                <label style={{ display: 'flex', alignItems: 'center', gap: 8, margin: 0, cursor: 'pointer', color: '#065f46' }}>
                  <input type="checkbox" style={{ width: 16, height: 16 }} checked={Boolean(statForm.mandatoryHouseholdOwner)} onChange={e => setStatForm({ ...statForm, mandatoryHouseholdOwner: e.target.checked })} />
                  <span>Áp dụng diện <b>Chủ hộ kinh doanh có ĐKKD</b> tham gia BHXH bắt buộc</span>
                </label>
              </div>

              <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 10, flexWrap: 'wrap' }}>
                <div className="muted">
                  Tổng tỷ lệ: NLĐ <b>{(Number(statForm.empBhxhRate) + Number(statForm.empBhytRate) + Number(statForm.empBhtnRate)).toFixed(1)}%</b> ·
                  DN <b>{(Number(statForm.erBhxhRate) + Number(statForm.erBhytRate) + Number(statForm.erBhtnRate)).toFixed(1)}%</b> (+{Number(statForm.erTradeUnionRate).toFixed(1)}% KPCĐ)
                </div>
                <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
                  <button
                    type="button"
                    className="btn ghost sm"
                    onClick={() => setAuditDrawer({
                      open: true,
                      title: 'Lịch sử điều chỉnh tham số BHXH 2024',
                      subtitle: statForm.legalBasis,
                      entries: statForm.auditEntries || []
                    })}
                  >
                    Xem Audit Diff ({statForm.auditEntries?.length || 0})
                  </button>
                  <button type="submit" className="btn sm" disabled={statSaving}>
                    {statSaving ? 'Đang lưu...' : 'Lưu tham số BHXH 2024'}
                  </button>
                </div>
              </div>
            </form>
          </div>
        </div>
      )}

      {/* TAB 2: CỔNG NHÂN VIÊN ESS (MOBILE PIN/OTP) */}
      {tab === 'ess' && (
        <div style={{ display: 'grid', gap: 16 }}>
          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(290px, 1fr))', gap: 16 }}>
            {/* PIN Unlock card */}
            <div className="card" style={{ marginBottom: 0 }}>
              <div className="card-header">
                <div>
                  <h2 className="card-title">Mở khóa Phiếu lương Cá nhân (PIN · NĐ 13/2023)</h2>
                  <div className="muted">Xác thực mã PIN 4–6 số — chỉ trả về duy nhất phiếu lương của chủ thể.</div>
                </div>
                <Badge text="Bảo mật PIN" css="info" />
              </div>

              <form onSubmit={handleUnlockPayslip} style={{ display: 'grid', gap: 10 }}>
                <div className="form-grid">
                  <Field label="Nhân viên">
                    <select value={pinEmpCode} onChange={e => { setPinEmpCode(e.target.value); setUnlockedPayslip(null); setPinError('') }}>
                      {essEmployees.length === 0 ? (
                        <option value="">— Đang tải nhân viên —</option>
                      ) : (
                        essEmployees.map(e => (
                          <option key={e.code} value={e.code}>{e.code} — {e.fullName} ({e.department})</option>
                        ))
                      )}
                    </select>
                  </Field>
                  <Field label="Kỳ lương">
                    <input type="month" value={pinPeriod} onChange={e => setPinPeriod(e.target.value)} />
                  </Field>
                </div>
                <Field label={`Mã PIN cá nhân (4–6 chữ số)${selectedEmpHint ? ` · Gợi ý demo: ${selectedEmpHint.demoPinHint}` : ''}`}>
                  <div style={{ display: 'flex', gap: 8 }}>
                    <input
                      type="password"
                      inputMode="numeric"
                      maxLength={6}
                      placeholder="Nhập 4–6 chữ số PIN..."
                      value={pinInput}
                      onChange={e => setPinInput(e.target.value)}
                    />
                    <button type="submit" className="btn sm" disabled={pinBusy || !pinInput.trim()}>
                      {pinBusy ? 'Đang kiểm tra...' : 'Mở khóa'}
                    </button>
                  </div>
                </Field>
                {pinError && (
                  <div style={{ padding: '8px 12px', borderRadius: 8, background: '#fef2f2', border: '1px solid #fecaca', color: '#b91c1c', fontSize: 12.5, fontWeight: 600 }}>
                    {pinError}
                  </div>
                )}
              </form>
            </div>

            {/* Unlocked personal payslip card */}
            <div className="card" style={{ marginBottom: 0 }}>
              <div className="card-header">
                <h2 className="card-title">Phiếu lương Cá nhân (Chỉ chủ thể)</h2>
                {unlockedPayslip ? <Badge text="Đã xác thực PIN" css="success" /> : <Badge text="Đang khóa" css="warning" />}
              </div>
              {!unlockedPayslip ? (
                <div className="muted" style={{ padding: '18px 0' }}>
                  Nhập đúng mã PIN 4–6 chữ số ở khung bên cạnh để giải mã và xem chi tiết phiếu lương cá nhân theo Nghị định 13/2023/NĐ-CP.
                </div>
              ) : (
                <div style={{ display: 'grid', gap: 8, fontSize: 13 }}>
                  <div style={{ display: 'flex', justifyContent: 'space-between', flexWrap: 'wrap', gap: 6 }}>
                    <span><b>{unlockedPayslip.employeeCode}</b> · {unlockedPayslip.fullName}</span>
                    <span className="muted">Kỳ {unlockedPayslip.period} · {unlockedPayslip.bankName} ({unlockedPayslip.maskedBankAccount})</span>
                  </div>
                  <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(145px, 1fr))', gap: 8 }}>
                    <div style={{ padding: 10, borderRadius: 8, background: '#f8fafc', border: '1px solid #e2e8f0' }}>
                      <div className="muted">Tổng thu nhập (Gross)</div>
                      <div className="tnum" style={{ fontWeight: 800, fontSize: 15 }}>{fmtMoney(unlockedPayslip.grossIncome)}</div>
                    </div>
                    <div style={{ padding: 10, borderRadius: 8, background: '#fffbeb', border: '1px solid #fde68a' }}>
                      <div className="muted">BHXH+BHYT+BHTN (10.5%)</div>
                      <div className="tnum" style={{ fontWeight: 700, fontSize: 14, color: '#b45309' }}>-{fmtMoney(unlockedPayslip.totalInsuranceEmp)}</div>
                    </div>
                    <div style={{ padding: 10, borderRadius: 8, background: '#fef2f2', border: '1px solid #fecaca' }}>
                      <div className="muted">Thuế TNCN tạm khấu trừ</div>
                      <div className="tnum" style={{ fontWeight: 700, fontSize: 14, color: '#b91c1c' }}>-{fmtMoney(unlockedPayslip.pitTax)}</div>
                    </div>
                    <div style={{ padding: 10, borderRadius: 8, background: '#ecfdf5', border: '1px solid #a7f3d0' }}>
                      <div className="muted">Thực lĩnh (NET)</div>
                      <div className="tnum" style={{ fontWeight: 800, fontSize: 16, color: '#047857' }}>{fmtMoney(unlockedPayslip.netSalary)}</div>
                    </div>
                  </div>
                  <div className="muted" style={{ fontSize: 11.5 }}>{unlockedPayslip.privacyCompliance}</div>
                </div>
              )}
            </div>
          </div>

          {/* ESS Requests List */}
          <div className="card" style={{ padding: 16 }}>
            <VinaSavedViewsBar
              appCode="minihr"
              screenKey="hr-ess-requests"
              currentFilters={{ type: essTypeFilter, status: essStatusFilter }}
              defaultViews={[
                { id: 'ess-pending', name: 'Chờ duyệt', filters: { type: 'all', status: 'PENDING' } },
                { id: 'ess-leave', name: 'Đơn nghỉ phép', filters: { type: 'LEAVE', status: 'all' } },
                { id: 'ess-ot', name: 'Đăng ký OT', filters: { type: 'OT', status: 'all' } },
                { id: 'ess-nd70', name: 'Chứng từ TNCN NĐ 70', filters: { type: 'PIT_CERT_ND70', status: 'all' } }
              ]}
              onApplyView={(f) => { setEssTypeFilter(f?.type || 'all'); setEssStatusFilter(f?.status || 'all') }}
              onResetFilters={() => { setEssTypeFilter('all'); setEssStatusFilter('all'); setEssSearch('') }}
            />

            <VinaListToolbar
              searchValue={essSearch}
              onSearchChange={setEssSearch}
              searchPlaceholder="Tìm mã đơn ESS, tên nhân viên, lý do..."
              filters={[
                { key: 'all', label: 'Tất cả', count: essItems.length, active: essTypeFilter === 'all', onClick: () => setEssTypeFilter('all') },
                { key: 'LEAVE', label: 'Nghỉ phép', count: essItems.filter(x => x.requestType === 'LEAVE').length, active: essTypeFilter === 'LEAVE', onClick: () => setEssTypeFilter('LEAVE') },
                { key: 'OT', label: 'OT', count: essItems.filter(x => x.requestType === 'OT').length, active: essTypeFilter === 'OT', onClick: () => setEssTypeFilter('OT') },
                { key: 'PIT_CERT_ND70', label: 'Chứng từ NĐ 70', count: essItems.filter(x => x.requestType === 'PIT_CERT_ND70').length, active: essTypeFilter === 'PIT_CERT_ND70', onClick: () => setEssTypeFilter('PIT_CERT_ND70') }
              ]}
              primaryAction={{ label: 'Gửi yêu cầu ESS mới', onClick: () => setEssFormOpen(v => !v) }}
            />

            {essFormOpen && (
              <form onSubmit={handleCreateEss} style={{ padding: 14, marginBottom: 14, borderRadius: 10, background: '#f8fafc', border: '1px solid #cbd5e1', display: 'grid', gap: 10 }}>
                <div className="form-grid">
                  <Field label="Nhân viên *">
                    <select value={essNew.employeeCode} onChange={e => setEssNew({ ...essNew, employeeCode: e.target.value })}>
                      {essEmployees.length === 0 ? (
                        <option value="">— Đang tải nhân viên —</option>
                      ) : (
                        essEmployees.map(e => <option key={e.code} value={e.code}>{e.code} — {e.fullName}</option>)
                      )}
                    </select>
                  </Field>
                  <Field label="Loại yêu cầu *">
                    <select value={essNew.requestType} onChange={e => setEssNew({ ...essNew, requestType: e.target.value })}>
                      <option value="LEAVE">Đơn nghỉ phép</option>
                      <option value="OT">Đăng ký làm thêm giờ (OT)</option>
                      <option value="PIT_CERT_ND70">Tải chứng từ khấu trừ TNCN NĐ 70/2025</option>
                    </select>
                  </Field>
                  <Field label="Tiêu đề *">
                    <input required value={essNew.title} onChange={e => setEssNew({ ...essNew, title: e.target.value })} />
                  </Field>
                  <Field label="Số ngày / giờ">
                    <input type="number" step="0.5" min="0.5" value={essNew.quantity} onChange={e => setEssNew({ ...essNew, quantity: e.target.value })} />
                  </Field>
                </div>
                <div className="form-grid">
                  <Field label="Từ ngày"><input type="date" value={essNew.fromDate} onChange={e => setEssNew({ ...essNew, fromDate: e.target.value })} /></Field>
                  <Field label="Đến ngày"><input type="date" value={essNew.toDate} onChange={e => setEssNew({ ...essNew, toDate: e.target.value })} /></Field>
                  <Field label="Lý do chi tiết"><input placeholder="Nhập lý do gửi quản lý / kế toán..." value={essNew.reason} onChange={e => setEssNew({ ...essNew, reason: e.target.value })} /></Field>
                </div>
                <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8 }}>
                  <button type="button" className="btn ghost sm" onClick={() => setEssFormOpen(false)}>Hủy</button>
                  <button type="submit" className="btn sm" disabled={essSubmitting}>{essSubmitting ? 'Đang gửi...' : 'Gửi đơn ESS'}</button>
                </div>
              </form>
            )}

            <div className="table-wrap">
              <table>
                <thead>
                  <tr>
                    <th>Mã đơn</th>
                    <th>Nhân viên</th>
                    <th>Loại yêu cầu</th>
                    <th>Nội dung</th>
                    <th>Thời gian</th>
                    <th className="right">SL</th>
                    <th>Trạng thái</th>
                  </tr>
                </thead>
                <tbody>
                  {filteredEss.map(r => (
                    <tr key={r.id}>
                      <td className="mono"><b>{r.requestCode}</b></td>
                      <td><b>{r.employeeName}</b><div className="muted">{r.employeeCode} · {r.department}</div></td>
                      <td><Badge text={r.requestTypeLabel} css={r.requestType === 'PIT_CERT_ND70' ? 'info' : r.requestType === 'OT' ? 'warning' : 'success'} /></td>
                      <td><div>{r.title}</div><div className="muted">{r.reason}</div></td>
                      <td className="tnum">{r.fromDate} → {r.toDate}</td>
                      <td className="right tnum">{r.quantity} {r.requestType === 'OT' ? 'giờ' : r.requestType === 'LEAVE' ? 'ngày' : 'bản'}</td>
                      <td><Badge text={r.statusLabel} css={r.status === 'PENDING' ? 'warning' : 'success'} /></td>
                    </tr>
                  ))}
                  {filteredEss.length === 0 && (
                    <tr><td colSpan={7} className="center muted" style={{ padding: 20 }}>Không có yêu cầu ESS phù hợp bộ lọc.</td></tr>
                  )}
                </tbody>
              </table>
            </div>
          </div>
        </div>
      )}

      {/* TAB 3: KHÓA BẢNG LƯƠNG 3 CẤP BẤT BIẾN & LÔ NGÂN HÀNG */}
      {tab === 'locks' && (
        <div style={{ display: 'grid', gap: 16 }}>
          <div className="card" style={{ padding: 16 }}>
            <VinaSavedViewsBar
              appCode="minihr"
              screenKey="hr-payroll-locks"
              currentFilters={{ status: lockStatusFilter }}
              defaultViews={[
                { id: 'lock-pending', name: 'Chờ khóa 3 cấp', filters: { status: 'PENDING' } },
                { id: 'lock-alert', name: 'Cảnh báo biến động > 10%', filters: { status: 'ALERT' } },
                { id: 'lock-immutable', name: 'Đã khóa SHA-256', filters: { status: 'LOCKED' } }
              ]}
              onApplyView={(f) => setLockStatusFilter(f?.status || 'all')}
              onResetFilters={() => { setLockStatusFilter('all'); setLockSearch('') }}
            />

            <VinaListToolbar
              searchValue={lockSearch}
              onSearchChange={setLockSearch}
              searchPlaceholder="Tìm kỳ lương (2026-12), tiêu đề, mã SHA-256..."
              filters={[
                { key: 'all', label: 'Tất cả kỳ', count: locks.length, active: lockStatusFilter === 'all', onClick: () => setLockStatusFilter('all') },
                { key: 'PENDING', label: 'Chờ duyệt', count: locks.filter(x => !x.isImmutableLocked).length, active: lockStatusFilter === 'PENDING', onClick: () => setLockStatusFilter('PENDING') },
                { key: 'LOCKED', label: 'Đã khóa SHA-256', count: locks.filter(x => x.isImmutableLocked).length, active: lockStatusFilter === 'LOCKED', onClick: () => setLockStatusFilter('LOCKED') },
                { key: 'ALERT', label: 'Biến động > 10%', count: locks.filter(x => x.varianceAlert).length, active: lockStatusFilter === 'ALERT', onClick: () => setLockStatusFilter('ALERT') }
              ]}
            />

            <div className="table-wrap">
              <table>
                <thead>
                  <tr>
                    <th>Kỳ lương</th>
                    <th className="right">Gross kỳ này</th>
                    <th className="right">Biến động MoM</th>
                    <th className="right">Thực lĩnh NET</th>
                    <th>Quy trình 3 cấp (HR → KTT → GĐ)</th>
                    <th>Mã khóa SHA-256</th>
                    <th className="right">Thao tác &amp; Lô Ngân hàng</th>
                  </tr>
                </thead>
                <tbody>
                  {filteredLocks.map(run => (
                    <React.Fragment key={run.id}>
                      <tr>
                        <td>
                          <b className="mono">{run.period}</b>
                          <div className="muted">{run.title} · {run.employeeCount} NV</div>
                        </td>
                        <td className="right tnum">
                          <b>{fmtMoney(run.grossTotal)}</b>
                          <div className="muted">Kỳ trước: {fmtMoney(run.prevGrossTotal)}</div>
                        </td>
                        <td className="right tnum">
                          <Badge
                            text={`${run.variancePct >= 0 ? '+' : ''}${run.variancePct}%${run.varianceAlert ? ' · CẢNH BÁO >10%' : ''}`}
                            css={run.varianceAlert ? 'danger' : 'success'}
                          />
                        </td>
                        <td className="right tnum" style={{ color: '#047857', fontWeight: 700 }}>{fmtMoney(run.totalNetPay)}</td>
                        <td>
                          <Badge
                            text={run.statusLabel}
                            css={run.isImmutableLocked ? 'success' : run.approvalStep === 2 ? 'info' : 'warning'}
                          />
                          <div className="muted" style={{ marginTop: 3 }}>
                            B1: {run.step1By || '—'} · B2: {run.step2By || 'Chờ KTT'} · B3: {run.step3By || 'Chờ GĐ'}
                          </div>
                        </td>
                        <td className="mono" style={{ maxWidth: 165, wordBreak: 'break-all', fontSize: 11.5 }}>
                          {run.isImmutableLocked ? (
                            <span style={{ color: '#065f46', fontWeight: 700 }} title={run.lockHash}>{run.lockHash.slice(0, 18)}…</span>
                          ) : (
                            <span className="muted">Chưa khóa cứng</span>
                          )}
                        </td>
                        <td className="right">
                          <div style={{ display: 'inline-flex', gap: 6, flexWrap: 'wrap', justifyContent: 'flex-end', alignItems: 'center' }}>
                            {!run.isImmutableLocked ? (
                              <button
                                type="button"
                                className={`btn xs ${run.approvalStep === 2 ? 'success' : ''}`}
                                disabled={approvingId === run.id}
                                onClick={() => handleAdvanceStep(run)}
                              >
                                {approvingId === run.id
                                  ? 'Đang xử lý...'
                                  : run.approvalStep === 1 ? 'Duyệt B2 (KTT)' : 'Khóa B3 (GĐ SHA-256)'}
                              </button>
                            ) : (
                              <Badge text="Bất biến" css="success" />
                            )}
                            <select
                              aria-label={`Chọn ngân hàng xuất lô kỳ ${run.period}`}
                              style={{ width: 92, padding: '3px 6px', fontSize: 11.5 }}
                              value={selectedBankByRun[run.id] || 'VCB'}
                              onChange={e => setSelectedBankByRun(prev => ({ ...prev, [run.id]: e.target.value }))}
                            >
                              {BANKS.map(b => <option key={b.code} value={b.code}>{b.code}</option>)}
                            </select>
                            <button type="button" className="btn xs ghost" onClick={() => handleDownloadBankBatch(run)}>
                              Xuất Lô NH
                            </button>
                            <button
                              type="button"
                              className="btn xs ghost"
                              onClick={() => setExpandedJournalId(expandedJournalId === run.id ? null : run.id)}
                            >
                              334/338
                            </button>
                            <button
                              type="button"
                              className="btn xs ghost"
                              onClick={() => setAuditDrawer({
                                open: true,
                                title: `Nhật ký Audit Diff · Kỳ ${run.period}`,
                                subtitle: `${run.title} · ${run.statusLabel}`,
                                entries: run.auditEntries || []
                              })}
                            >
                              Audit ({run.auditEntries?.length || 0})
                            </button>
                          </div>
                        </td>
                      </tr>
                      {expandedJournalId === run.id && (
                        <tr>
                          <td colSpan={7} style={{ background: '#f8fafc', padding: '12px 14px' }}>
                            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 8, flexWrap: 'wrap', gap: 6 }}>
                              <b>Bút toán Hạch toán Tiền lương &amp; Bảo hiểm TK 334 / 338 — Kỳ {run.period}</b>
                              <span className="muted">Tổng BHXH NLĐ: {fmtMoney(run.totalBhxhEmp)} · Tổng BHXH DN: {fmtMoney(run.totalBhxhEr)} · Thuế TNCN: {fmtMoney(run.totalPitTax)}</span>
                            </div>
                            <div className="table-wrap">
                              <table>
                                <thead>
                                  <tr>
                                    <th>#</th>
                                    <th>TK Nợ</th>
                                    <th>TK Có</th>
                                    <th>Diễn giải hạch toán</th>
                                    <th className="right">Số tiền (VNĐ)</th>
                                  </tr>
                                </thead>
                                <tbody>
                                  {(run.accountingJournal || []).map(j => (
                                    <tr key={j.lineNo}>
                                      <td className="mono">{j.lineNo}</td>
                                      <td className="mono"><b>{j.debitAccount}</b></td>
                                      <td className="mono"><b>{j.creditAccount}</b></td>
                                      <td>{j.description}</td>
                                      <td className="right tnum"><b>{fmtMoney(j.amount)}</b></td>
                                    </tr>
                                  ))}
                                </tbody>
                              </table>
                            </div>
                          </td>
                        </tr>
                      )}
                    </React.Fragment>
                  ))}
                  {filteredLocks.length === 0 && (
                    <tr><td colSpan={7} className="center muted" style={{ padding: 20 }}>Không có kỳ bảng lương phù hợp.</td></tr>
                  )}
                </tbody>
              </table>
            </div>
          </div>
        </div>
      )}

      {/* TAB 4: QUYẾT TOÁN 05/QTT-TNCN & CHỨNG TỪ KHẤU TRỪ NĐ 70 */}
      {tab === 'pit' && (
        <div style={{ display: 'grid', gap: 16 }}>
          <div className="card" style={{ padding: 16 }}>
            <VinaSavedViewsBar
              appCode="minihr"
              screenKey="hr-pit-05qtt"
              currentFilters={{ status: pitStatusFilter }}
              defaultViews={[
                { id: 'pit-pending', name: 'Chưa cấp chứng từ NĐ 70', filters: { status: 'PENDING' } },
                { id: 'pit-issued', name: 'Đã cấp chứng từ NĐ 70', filters: { status: 'ISSUED' } }
              ]}
              onApplyView={(f) => setPitStatusFilter(f?.status || 'all')}
              onResetFilters={() => { setPitStatusFilter('all'); setPitSearch('') }}
            />

            <VinaListToolbar
              searchValue={pitSearch}
              onSearchChange={setPitSearch}
              searchPlaceholder="Tìm mã NV, họ tên, MST, số chứng từ NĐ 70..."
              filters={[
                { key: 'all', label: 'Tất cả 05/QTT', count: pitItems.length, active: pitStatusFilter === 'all', onClick: () => setPitStatusFilter('all') },
                { key: 'PENDING', label: 'Chờ cấp NĐ 70', count: pitItems.filter(x => x.certStatus !== 'ISSUED').length, active: pitStatusFilter === 'PENDING', onClick: () => setPitStatusFilter('PENDING') },
                { key: 'ISSUED', label: 'Đã phát hành', count: pitItems.filter(x => x.certStatus === 'ISSUED').length, active: pitStatusFilter === 'ISSUED', onClick: () => setPitStatusFilter('ISSUED') }
              ]}
              primaryAction={{
                label: issuingCerts ? 'Đang phát hành...' : 'Cấp hết Chứng từ NĐ 70',
                disabled: issuingCerts || pitItems.every(x => x.certStatus === 'ISSUED'),
                onClick: () => handleBatchIssuePitCerts([])
              }}
            />

            <div className="table-wrap">
              <table>
                <thead>
                  <tr>
                    <th style={{ width: 34 }}>
                      <input
                        type="checkbox"
                        aria-label="Chọn tất cả hồ sơ quyết toán"
                        style={{ width: 15, height: 15 }}
                        checked={filteredPit.length > 0 && filteredPit.every(x => selectedPitIds.includes(x.id))}
                        onChange={e => setSelectedPitIds(e.target.checked ? filteredPit.map(x => x.id) : [])}
                      />
                    </th>
                    <th>Nhân viên &amp; MST</th>
                    <th className="right">Thu nhập năm</th>
                    <th className="right">Giảm trừ (11tr + NPT)</th>
                    <th className="right">TN tính thuế</th>
                    <th>Bậc thuế</th>
                    <th className="right">Thuế phải nộp / Đã KT</th>
                    <th>Chứng từ điện tử NĐ 70</th>
                  </tr>
                </thead>
                <tbody>
                  {filteredPit.map(p => (
                    <React.Fragment key={p.id}>
                      <tr>
                        <td>
                          <input
                            type="checkbox"
                            aria-label={`Chọn ${p.employeeCode}`}
                            style={{ width: 15, height: 15 }}
                            checked={selectedPitIds.includes(p.id)}
                            onChange={() => togglePitSelect(p.id)}
                          />
                        </td>
                        <td>
                          <b>{p.fullName}</b> <span className="mono muted">({p.employeeCode})</span>
                          <div className="muted">MST: <span className="mono">{p.taxCode}</span> · {p.dependentsCount} NPT · {p.department}</div>
                        </td>
                        <td className="right tnum">
                          <b>{fmtMoney(p.annualGrossIncome)}</b>
                          <div className="muted">BHXH: -{fmtMoney(p.annualInsuranceDeduction)}</div>
                        </td>
                        <td className="right tnum">
                          {fmtMoney(Number(p.personalDeductionAnnual) + Number(p.dependentDeductionAnnual))}
                          <div className="muted">132tr + {p.dependentsCount}×52.8tr</div>
                        </td>
                        <td className="right tnum">{fmtMoney(p.annualTaxableIncome)}</td>
                        <td>
                          <button
                            type="button"
                            className="btn xs ghost"
                            onClick={() => setExpandedPitId(expandedPitId === p.id ? null : p.id)}
                          >
                            Bậc {p.highestBracket}/7 ▾
                          </button>
                        </td>
                        <td className="right tnum">
                          <b>{fmtMoney(p.annualPitPayable)}</b>
                          <div className="muted">
                            Đã KT: {fmtMoney(p.annualPitWithheld)} ·{' '}
                            <span style={{ color: p.pitDifference > 0 ? '#dc2626' : '#059669', fontWeight: 700 }}>
                              {p.pitDifference > 0 ? `Nộp thêm ${fmtMoney(p.pitDifference)}` : `Hoàn ${fmtMoney(Math.abs(p.pitDifference))}`}
                            </span>
                          </div>
                        </td>
                        <td>
                          {p.certStatus === 'ISSUED' ? (
                            <div>
                              <Badge text="Đã cấp NĐ 70" css="success" />
                              <div className="mono" style={{ fontSize: 11.5, marginTop: 3 }}>{p.certSymbol} · {p.certSerial}</div>
                            </div>
                          ) : (
                            <div style={{ display: 'flex', gap: 6, alignItems: 'center', flexWrap: 'wrap' }}>
                              <Badge text="Chờ cấp" css="warning" />
                              <button type="button" className="btn xs" disabled={issuingCerts} onClick={() => handleBatchIssuePitCerts([p.id])}>
                                Cấp ngay
                              </button>
                            </div>
                          )}
                        </td>
                      </tr>
                      {expandedPitId === p.id && (
                        <tr>
                          <td colSpan={8} style={{ background: '#f8fafc', padding: '10px 14px' }}>
                            <div style={{ fontWeight: 700, marginBottom: 6 }}>
                              Chi tiết biểu thuế lũy tiến 7 bậc 05/QTT-TNCN — {p.employeeCode} {p.fullName}
                            </div>
                            <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(210px, 1fr))', gap: 8 }}>
                              {(p.brackets || []).map(b => (
                                <div key={b.bracket} style={{ padding: '8px 10px', borderRadius: 8, background: '#fff', border: '1px solid #e2e8f0' }}>
                                  <div style={{ fontSize: 12, fontWeight: 700 }}>{b.label}</div>
                                  <div className="muted tnum">Phần TN: {fmtMoney(b.taxableSlice)} → Thuế: <b>{fmtMoney(b.taxAmount)}</b></div>
                                </div>
                              ))}
                              {(!p.brackets || p.brackets.length === 0) && (
                                <div className="muted">Thu nhập tính thuế = 0đ (không phát sinh thuế TNCN).</div>
                              )}
                            </div>
                          </td>
                        </tr>
                      )}
                    </React.Fragment>
                  ))}
                  {filteredPit.length === 0 && (
                    <tr><td colSpan={8} className="center muted" style={{ padding: 20 }}>Không tìm thấy hồ sơ quyết toán 05/QTT-TNCN.</td></tr>
                  )}
                </tbody>
              </table>
            </div>
          </div>

          <VinaFloatingBulkBar
            selectedCount={selectedPitIds.length}
            totalCount={filteredPit.length}
            unitLabel="hồ sơ 05/QTT-TNCN"
            onSelectAll={() => setSelectedPitIds(filteredPit.map(x => x.id))}
            onClearSelection={() => setSelectedPitIds([])}
            actions={[
              {
                key: 'issue-nd70',
                label: 'Cấp Chứng từ Khấu trừ TNCN NĐ 70/2025',
                variant: 'primary',
                loading: issuingCerts,
                onClick: () => handleBatchIssuePitCerts(selectedPitIds)
              }
            ]}
          />
        </div>
      )}

      <VinaAuditDiffDrawer
        open={auditDrawer.open}
        onClose={() => setAuditDrawer(prev => ({ ...prev, open: false }))}
        title={auditDrawer.title}
        subtitle={auditDrawer.subtitle}
        entries={auditDrawer.entries}
        fieldLabels={AUDIT_FIELD_LABELS}
        initialChangedOnly={true}
      />
    </div>
  )
}
