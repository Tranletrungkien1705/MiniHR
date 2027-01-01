import React, { useCallback, useEffect, useMemo, useState } from 'react'
import { HrPending } from '../components/hrMotion.jsx'
import { Link, useNavigate, useParams } from 'react-router-dom'
import {
  api,
  downloadExport,
  EMPSTATUS,
  exportCurrentTable,
  fetchExportBlob,
  fmtDate,
  fmtMoney,
  vnPeriodIso,
  vnTodayIso,
  WAGEREGIONS
} from '../api'
import { Badge, Field, Flash, Icon } from '../components/EnterprisePrimitives'
import { openVinaPdfPreview, useVinaPageExport } from '../vinacore-ui/index.js'

const EMPTY_FORM = {
  code: '',
  fullName: '',
  position: '',
  departmentId: '',
  phone: '',
  email: '',
  joinDate: vnTodayIso(),
  baseSalary: 15000000,
  insuranceSalary: 15000000,
  wageRegion: 1,
  dependentsCount: 0,
  mealAllowance: 730000,
  transportAllowance: 500000,
  phoneAllowance: 0,
  responsibilityAllowance: 0,
  bankName: '',
  bankAccountNo: '',
  taxCode: '',
  socialInsNo: '',
  annualLeaveDays: 12,
  status: 0
}

function toInputDate(v) {
  if (!v) return vnTodayIso()
  try {
    const s = String(v)
    if (/^\d{4}-\d{2}-\d{2}/.test(s)) return s.slice(0, 10)
    return new Date(v).toISOString().slice(0, 10)
  } catch {
    return vnTodayIso()
  }
}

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

function fmtTime(v) {
  if (!v) return '—'
  try {
    return new Date(v).toLocaleTimeString('vi-VN', { hour: '2-digit', minute: '2-digit' })
  } catch {
    return '—'
  }
}

export function EmployeeDetailPage() {
  const { id } = useParams()
  const isNew = !id || id === 'new'
  const empId = isNew ? null : Number(id)
  const navigate = useNavigate()

  const [emp, setEmp] = useState(null)
  const [depts, setDepts] = useState([])
  const [form, setForm] = useState(EMPTY_FORM)
  const [tab, setTab] = useState('profile')
  const [payslipPeriod, setPayslipPeriod] = useState(vnPeriodIso())
  const [loading, setLoading] = useState(!isNew)
  const [saving, setSaving] = useState(false)
  const [busyPdf, setBusyPdf] = useState(false)
  const [msg, setMsg] = useState(null)
  const [newTaskByCl, setNewTaskByCl] = useState({})

  const loadDepts = useCallback(() => {
    api.departments()
      .then(r => setDepts(Array.isArray(r.data) ? r.data : (r.data?.items || [])))
      .catch(() => {})
  }, [])

  const loadEmployee = useCallback(() => {
    if (isNew || !empId || Number.isNaN(empId)) {
      setLoading(false)
      setEmp(null)
      setForm({ ...EMPTY_FORM, joinDate: vnTodayIso() })
      return
    }
    setLoading(true)
    api.employee(empId)
      .then(r => {
        const d = r.data
        setEmp(d)
        setForm({
          code: d.code || '',
          fullName: d.fullName || '',
          position: d.position || '',
          departmentId: d.deptId || '',
          phone: d.phone || '',
          email: d.email || '',
          joinDate: toInputDate(d.joinDate),
          baseSalary: d.baseSalary ?? 0,
          insuranceSalary: d.insuranceSalary ?? d.baseSalary ?? 0,
          wageRegion: d.wageRegion ?? 1,
          dependentsCount: d.dependentsCount ?? 0,
          mealAllowance: d.mealAllowance ?? 0,
          transportAllowance: d.transportAllowance ?? 0,
          phoneAllowance: d.phoneAllowance ?? 0,
          responsibilityAllowance: d.responsibilityAllowance ?? 0,
          bankName: d.bankName || '',
          bankAccountNo: d.bankAccountNo || '',
          taxCode: d.taxCode || '',
          socialInsNo: d.socialInsNo || '',
          annualLeaveDays: d.annualLeaveDays ?? 12,
          status: d.status ?? 0
        })
        if (d.payrollLines?.[0]?.period) {
          setPayslipPeriod(d.payrollLines[0].period)
        }
      })
      .catch(ex => setMsg({ ok: false, text: ex.message || 'Không tải được hồ sơ nhân sự.' }))
      .finally(() => setLoading(false))
  }, [empId, isNew])

  useEffect(() => { loadDepts() }, [loadDepts])
  useEffect(() => { loadEmployee() }, [loadEmployee])

  const up = (k, v) => setForm(prev => ({ ...prev, [k]: v }))

  const previewProfilePdf = async () => {
    if (!empId || busyPdf) return
    setBusyPdf(true)
    try {
      const blob = await fetchExportBlob(api.exportEmployeeProfileUrl(empId))
      openVinaPdfPreview(
        blob,
        `Hồ sơ Nhân sự 360° — ${emp?.code || ''} ${emp?.fullName || ''}`.trim(),
        `HoSoNhanSu-${emp?.code || empId}.pdf`
      )
    } catch (ex) {
      setMsg({ ok: false, text: ex.message || 'Không tạo được bản xem trước PDF hồ sơ.' })
    } finally {
      setBusyPdf(false)
    }
  }

  const previewPayslipPdf = async (periodOverride) => {
    if (!empId || busyPdf) return
    const p = periodOverride || payslipPeriod
    setBusyPdf(true)
    try {
      const blob = await fetchExportBlob(api.exportPayslipUrl(empId, p))
      openVinaPdfPreview(
        blob,
        `Phiếu lương Kỳ ${p} — ${emp?.code || ''} ${emp?.fullName || ''}`.trim(),
        `PhieuLuong-${emp?.code || empId}-${p}.pdf`
      )
    } catch (ex) {
      setMsg({ ok: false, text: ex.message || 'Không tạo được phiếu lương PDF.' })
    } finally {
      setBusyPdf(false)
    }
  }

  const exportConfig = useMemo(() => {
    if (isNew || !emp) return null
    const title = `Hồ sơ Nhân sự ${emp.code} — ${emp.fullName}`
    return {
      screenKey: `hr-employee-${emp.id}`,
      title,
      onExportExcel: () => exportCurrentTable(
        'xlsx',
        title,
        ['Trường thông tin', 'Giá trị'],
        [
          ['Mã nhân viên', emp.code || ''],
          ['Họ và tên', emp.fullName || ''],
          ['Chức vụ', emp.position || '—'],
          ['Phòng ban', emp.dept || '—'],
          ['Trạng thái', emp.statusText || '—'],
          ['Ngày vào làm', fmtDate(emp.joinDate)],
          ['Điện thoại', emp.phone || '—'],
          ['Email', emp.email || '—'],
          ['Mã số thuế (MST)', emp.taxCode || '—'],
          ['Số sổ BHXH', emp.socialInsNo || '—'],
          ['Ngân hàng / STK', `${emp.bankName || '—'} / ${emp.bankAccountNo || '—'}`],
          ['Lương cơ bản', Number(emp.baseSalary || 0)],
          ['Lương đóng BHXH', Number(emp.insuranceSalary || 0)],
          ['Vùng lương / NPT', `Vùng ${emp.wageRegion || 1} · ${emp.dependentsCount || 0} NPT`],
          ['Phụ cấp ăn ca', Number(emp.mealAllowance || 0)],
          ['Phụ cấp xăng xe', Number(emp.transportAllowance || 0)],
          ['Phụ cấp điện thoại', Number(emp.phoneAllowance || 0)],
          ['Phụ cấp trách nhiệm', Number(emp.responsibilityAllowance || 0)],
          ['Phép năm còn lại', Number(emp.leaveBalanceDays ?? emp.annualLeaveDays ?? 0)]
        ],
        `HoSo_${emp.code || emp.id}`
      ),
      onExportPdf: () => downloadExport(api.exportEmployeeProfileUrl(emp.id), `HoSoNhanSu-${emp.code || emp.id}.pdf`)
    }
  }, [emp, isNew])
  useVinaPageExport(exportConfig, [exportConfig])

  const save = async (ev) => {
    if (ev) ev.preventDefault()
    if (!form.fullName.trim()) {
      setMsg({ ok: false, text: 'Vui lòng nhập họ và tên nhân viên.' })
      return
    }
    setSaving(true)
    setMsg(null)
    try {
      const payload = {
        code: form.code?.trim() || undefined,
        fullName: form.fullName.trim(),
        position: form.position?.trim() || '',
        departmentId: form.departmentId ? Number(form.departmentId) : (isNew ? null : 0),
        phone: form.phone?.trim() || '',
        email: form.email?.trim() || '',
        joinDate: form.joinDate || vnTodayIso(),
        baseSalary: Number(form.baseSalary || 0),
        insuranceSalary: Number(form.insuranceSalary || form.baseSalary || 0),
        wageRegion: Number(form.wageRegion || 1),
        dependentsCount: Number(form.dependentsCount || 0),
        mealAllowance: Number(form.mealAllowance || 0),
        transportAllowance: Number(form.transportAllowance || 0),
        phoneAllowance: Number(form.phoneAllowance || 0),
        responsibilityAllowance: Number(form.responsibilityAllowance || 0),
        bankName: form.bankName?.trim() || '',
        bankAccountNo: form.bankAccountNo?.trim() || '',
        taxCode: form.taxCode?.trim() || '',
        socialInsNo: form.socialInsNo?.trim() || '',
        annualLeaveDays: Number(form.annualLeaveDays || 12),
        status: Number(form.status || 0)
      }
      if (isNew) {
        const res = await api.createEmployee(payload)
        const newId = res.data?.id
        if (newId) {
          navigate(`/employees/${newId}`, { replace: true })
          setMsg({ ok: true, text: 'Đã tạo hồ sơ nhân sự mới thành công.' })
        } else {
          navigate('/employees')
        }
      } else {
        await api.updateEmployee(empId, payload)
        setMsg({ ok: true, text: 'Đã lưu cập nhật hồ sơ nhân sự, BHXH & MST.' })
        loadEmployee()
      }
    } catch (ex) {
      setMsg({ ok: false, text: ex.message || 'Lưu hồ sơ thất bại.' })
    } finally {
      setSaving(false)
    }
  }

  const handleCheckIn = async () => {
    try {
      const r = await api.checkIn(empId)
      setMsg({ ok: true, text: r.data?.msg || 'Đã chấm công vào.' })
      loadEmployee()
    } catch (ex) {
      setMsg({ ok: false, text: ex.message })
    }
  }

  const handleCheckOut = async () => {
    try {
      const r = await api.checkOut(empId)
      setMsg({ ok: true, text: r.data?.msg || 'Đã chấm công ra.' })
      loadEmployee()
    } catch (ex) {
      setMsg({ ok: false, text: ex.message })
    }
  }

  const handleArchive = async () => {
    if (!emp) return
    if (!window.confirm(`Lưu trữ / xóa nhân viên ${emp.code} (${emp.fullName})?`)) return
    try {
      await api.deleteEmployee(emp.id)
      navigate('/employees')
    } catch (ex) {
      setMsg({ ok: false, text: ex.message })
    }
  }

  const handleToggleChecklistItem = async (itemId) => {
    try {
      const r = await api.toggleChecklistItem(itemId)
      setMsg({ ok: true, text: r.data?.msg || 'Đã cập nhật tiến độ checklist.' })
      loadEmployee()
    } catch (ex) {
      setMsg({ ok: false, text: ex.message })
    }
  }

  const handleAddChecklistItem = async (clId) => {
    const title = (newTaskByCl[clId] || '').trim()
    if (!title) return
    try {
      await api.addChecklistItem(clId, { category: 'HR', title, assigneeRole: 'HR' })
      setNewTaskByCl(prev => ({ ...prev, [clId]: '' }))
      setMsg({ ok: true, text: 'Đã bổ sung hạng mục checklist.' })
      loadEmployee()
    } catch (ex) {
      setMsg({ ok: false, text: ex.message })
    }
  }

  const handleCreateOnboardingChecklist = async (flowType) => {
    if (!emp) return
    try {
      await api.createChecklist({
        employeeId: emp.id,
        flowType,
        title: `${flowType === 0 ? 'Onboarding tiếp nhận' : 'Offboarding bàn giao'} — ${emp.fullName}`
      })
      setMsg({ ok: true, text: `Đã tạo checklist ${flowType === 0 ? 'Onboarding' : 'Offboarding'}.` })
      loadEmployee()
    } catch (ex) {
      setMsg({ ok: false, text: ex.message })
    }
  }

  const grossEstimate = useMemo(() => (
    Number(form.baseSalary || 0)
    + Number(form.mealAllowance || 0)
    + Number(form.transportAllowance || 0)
    + Number(form.phoneAllowance || 0)
    + Number(form.responsibilityAllowance || 0)
  ), [form])

  const curPeriod = vnPeriodIso()
  const monthAtts = useMemo(
    () => (emp?.attendances || []).filter(a => String(a.workDate || '').startsWith(curPeriod)),
    [emp, curPeriod]
  )
  const attPresentCount = monthAtts.filter(a => a.status === 0 || a.status === 1).length
  const attLateCount = monthAtts.filter(a => a.status === 1).length
  const latestReview = emp?.reviews?.[0] || null

  const tabs = [
    { id: 'profile', label: '1. Hồ sơ & Lương / BHXH / MST' },
    { id: 'attendance', label: `2. Chấm công & Ca làm việc (${(emp?.attendances || []).length})` },
    { id: 'leave-ot', label: `3. Nghỉ phép & Tăng ca (${(emp?.leaves || []).length + (emp?.overtimes || []).length})` },
    { id: 'payroll', label: `4. Phiếu lương & Hoa hồng (${(emp?.payrollLines || []).length})` },
    { id: 'okr', label: `5. Đánh giá & OKR (${(emp?.reviews || []).length})` },
    { id: 'checklist', label: `6. Checklist On/Offboarding (${(emp?.checklists || []).length})` },
    { id: 'audit', label: `7. Nhật ký thay đổi (${(emp?.auditLogs || []).length})` }
  ]

  if (loading) {
    return <HrPending scene="roster" label="Đang tải hồ sơ nhân sự 360°…" />
  }

  if (!isNew && !emp) {
    return (
      <div className="card">
        <Flash msg={msg || { ok: false, text: 'Không tìm thấy hồ sơ nhân sự.' }} />
        <button type="button" className="btn ghost sm" onClick={() => navigate('/employees')}>← Quay lại danh sách nhân viên</button>
      </div>
    )
  }

  return (
    <div className="hr-fullpage">
      <div className="hr-fp-header">
        <div className="hr-fp-crumb">
          <button type="button" className="btn ghost sm" onClick={() => navigate('/employees')}>
            ← Quay lại danh sách
          </button>
          <div className="breadcrumb">
            <Link to="/employees" className="hr-link">Hồ sơ nhân viên</Link>
            <span>›</span>
            <strong>{isNew ? 'Thêm nhân sự mới' : `${emp.code} · ${emp.fullName}`}</strong>
          </div>
        </div>
        <div className="hr-fp-title-row">
          <div style={{ minWidth: 0 }}>
            <div style={{ display: 'flex', alignItems: 'center', gap: 10, flexWrap: 'wrap' }}>
              {!isNew && <span className="detail-code-pill">{emp.code}</span>}
              <h1 style={{ margin: 0 }}>{isNew ? 'Tạo mới Hồ sơ Nhân sự & Hợp đồng' : emp.fullName}</h1>
              {!isNew && <Badge text={emp.statusText} css={emp.statusCss} />}
            </div>
            <div className="muted" style={{ marginTop: 4 }}>
              {isNew
                ? 'Nhập đầy đủ thông tin hành chính, mã số thuế (MST), số sổ BHXH, ngân hàng nhận lương và cơ cấu phụ cấp VN 2024–2026.'
                : `${emp.position || 'Nhân viên'} · ${emp.dept || 'Chưa phân phòng ban'} · Vào làm ${fmtDate(emp.joinDate)} · MST: ${emp.taxCode || 'Chưa cập nhật'} · BHXH: ${emp.socialInsNo || 'Chưa cập nhật'}`}
            </div>
          </div>
          <div className="hr-fp-actions">
            {!isNew && (
              <>
                <button type="button" className="btn ghost sm" onClick={handleCheckIn}>Chấm vào</button>
                <button type="button" className="btn ghost sm" onClick={handleCheckOut}>Chấm ra</button>
                <button type="button" className="btn ghost sm" disabled={busyPdf} onClick={previewProfilePdf}>
                  {busyPdf ? 'Đang dựng PDF…' : 'In Hồ sơ Nhân sự A4'}
                </button>
                <button type="button" className="btn danger sm" onClick={handleArchive}>Lưu trữ / Xóa</button>
              </>
            )}
            <button type="button" className="btn sm" disabled={saving} onClick={save}>
              {saving ? 'Đang lưu…' : (isNew ? 'Tạo hồ sơ nhân sự' : 'Lưu hồ sơ')}
            </button>
          </div>
        </div>
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      {/* 4 KPI Cards */}
      <div className="kpi-grid">
        <div className="kpi">
          <div className="kpi-top">
            <span className="kpi-label">Lương gộp (Gross ước tính)</span>
            <span className="kpi-icon"><Icon name="finance" /></span>
          </div>
          <div className="kpi-val" style={{ color: 'var(--brand)', fontSize: 19 }}>{fmtMoney(grossEstimate)}</div>
          <div className="kpi-sub">
            <span>CB: {fmtMoney(form.baseSalary)}</span>
            <span className="muted">BH: {fmtMoney(form.insuranceSalary || form.baseSalary)}</span>
          </div>
        </div>
        <div className="kpi">
          <div className="kpi-top">
            <span className="kpi-label">Chấm công tháng {curPeriod}</span>
            <span className="kpi-icon"><Icon name="clock" /></span>
          </div>
          <div className="kpi-val">{isNew ? '—' : `${attPresentCount} ngày`}</div>
          <div className="kpi-sub">
            <span>{isNew ? 'Chưa phát sinh chấm công' : `Đi muộn: ${attLateCount} lượt · Tổng ${(emp?.attendances || []).length} bản ghi`}</span>
          </div>
        </div>
        <div className="kpi">
          <div className="kpi-top">
            <span className="kpi-label">Phép năm còn lại</span>
            <span className="kpi-icon"><Icon name="calendar" /></span>
          </div>
          <div className="kpi-val" style={{ color: 'var(--ok)' }}>
            {isNew ? `${form.annualLeaveDays} ngày` : `${emp.leaveBalanceDays ?? emp.annualLeaveDays} ngày`}
          </div>
          <div className="kpi-sub">
            <span>Định mức: {form.annualLeaveDays} ngày/năm</span>
            {!isNew && <span className="muted">{(emp.leaves || []).length} đơn phép</span>}
          </div>
        </div>
        <div className="kpi">
          <div className="kpi-top">
            <span className="kpi-label">OKR / Trạng thái</span>
            <span className="kpi-icon"><Icon name="award" /></span>
          </div>
          <div className="kpi-val" style={{ fontSize: 19 }}>
            {latestReview ? `Hạng ${latestReview.ratingGrade} · ${latestReview.finalScore}đ` : EMPSTATUS[Number(form.status)] || 'Đang làm'}
          </div>
          <div className="kpi-sub">
            <span>{latestReview ? (latestReview.cycleName || 'Chu kỳ gần nhất') : `Vùng ${form.wageRegion} · ${form.dependentsCount} NPT`}</span>
            {!isNew && <Badge text={emp.statusText} css={emp.statusCss} />}
          </div>
        </div>
      </div>

      {/* 7 Structured Tabs */}
      {!isNew && (
        <div className="hr-tabs" role="tablist" aria-label="Phân mục Hồ sơ Nhân sự 360">
          {tabs.map(t => (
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
      )}

      {/* TAB 1: Profile + Salary / BHXH / MST */}
      {(isNew || tab === 'profile') && (
        <form onSubmit={save}>
          <div className="card">
            <div className="card-header">
              <h2 className="card-title">1. Thông tin Hành chính, Hợp đồng &amp; Tổ chức</h2>
              <span className="muted">Dữ liệu đồng bộ trực tiếp bảng lương &amp; chấm công</span>
            </div>
            <div className="form-grid">
              <Field label="Mã nhân viên">
                <input value={form.code} onChange={e => up('code', e.target.value)} disabled={!isNew} placeholder="Tự sinh nếu để trống (VD: NV0015)" />
              </Field>
              <Field label="Họ và tên *">
                <input required value={form.fullName} onChange={e => up('fullName', e.target.value)} placeholder="VD: Nguyễn Minh Anh" />
              </Field>
              <Field label="Chức vụ / Chức danh">
                <input value={form.position} onChange={e => up('position', e.target.value)} placeholder="VD: Chuyên viên C&B / KTV Xưởng" />
              </Field>
              <Field label="Phòng ban">
                <select value={form.departmentId} onChange={e => up('departmentId', e.target.value)}>
                  <option value="">— Chọn phòng ban —</option>
                  {depts.map(d => <option key={d.id} value={d.id}>{d.code ? `${d.code} · ` : ''}{d.name}</option>)}
                </select>
              </Field>
              <Field label="Ngày vào làm">
                <input type="date" value={form.joinDate} onChange={e => up('joinDate', e.target.value)} disabled={!isNew} />
              </Field>
              <Field label="Trạng thái làm việc">
                <select value={form.status} onChange={e => up('status', Number(e.target.value))}>
                  {EMPSTATUS.map((s, idx) => <option key={idx} value={idx}>{s}</option>)}
                </select>
              </Field>
              <Field label="Số điện thoại">
                <input value={form.phone} onChange={e => up('phone', e.target.value)} placeholder="09xx xxx xxx" />
              </Field>
              <Field label="Email công việc">
                <input type="email" value={form.email} onChange={e => up('email', e.target.value)} placeholder="name@vinacore.vn" />
              </Field>
              <Field label="Định mức phép năm (ngày)">
                <input type="number" min="0" max="30" value={form.annualLeaveDays} onChange={e => up('annualLeaveDays', e.target.value)} />
              </Field>
            </div>
          </div>

          <div className="card">
            <div className="card-header">
              <h2 className="card-title">2. Mã số thuế (MST), Số sổ BHXH &amp; Tài khoản Ngân hàng</h2>
              <span className="badge primary">Kê khai D02-LT &amp; 05/KK-TNCN</span>
            </div>
            <div className="form-grid">
              <Field label="Mã số thuế cá nhân (MST)">
                <input className="mono" value={form.taxCode} onChange={e => up('taxCode', e.target.value)} placeholder="VD: 8429104821" />
              </Field>
              <Field label="Số sổ BHXH (10 số)">
                <input className="mono" value={form.socialInsNo} onChange={e => up('socialInsNo', e.target.value)} placeholder="VD: 0123456789" />
              </Field>
              <Field label="Vùng lương tối thiểu (Trần BHTN)">
                <select value={form.wageRegion} onChange={e => up('wageRegion', Number(e.target.value))}>
                  {WAGEREGIONS.map(r => <option key={r.value} value={r.value}>{r.label}</option>)}
                </select>
              </Field>
              <Field label="Số người phụ thuộc (4.4M/người)">
                <input type="number" min="0" max="15" value={form.dependentsCount} onChange={e => up('dependentsCount', e.target.value)} />
              </Field>
              <Field label="Ngân hàng nhận lương">
                <input value={form.bankName} onChange={e => up('bankName', e.target.value)} placeholder="VD: Vietcombank / Techcombank" />
              </Field>
              <Field label="Số tài khoản ngân hàng">
                <input className="mono" value={form.bankAccountNo} onChange={e => up('bankAccountNo', e.target.value)} placeholder="VD: 19036288123456" />
              </Field>
            </div>
          </div>

          <div className="card">
            <div className="card-header">
              <h2 className="card-title">3. Cơ cấu Lương Hợp đồng &amp; Phụ cấp (VN 2024–2026)</h2>
              <span className="tnum" style={{ fontWeight: 700, color: 'var(--brand)' }}>Tổng Gross ước tính: {fmtMoney(grossEstimate)}</span>
            </div>
            <div className="form-grid">
              <Field label="Lương cơ bản hợp đồng (VNĐ)">
                <input type="number" step="500000" min="0" value={form.baseSalary} onChange={e => up('baseSalary', e.target.value)} />
              </Field>
              <Field label="Lương đóng BHXH/BHYT/BHTN (VNĐ)">
                <input type="number" step="500000" min="0" value={form.insuranceSalary} onChange={e => up('insuranceSalary', e.target.value)} />
              </Field>
              <Field label="Phụ cấp ăn ca (miễn thuế ≤ 730k)">
                <input type="number" step="50000" min="0" value={form.mealAllowance} onChange={e => up('mealAllowance', e.target.value)} />
              </Field>
              <Field label="Phụ cấp xăng xe">
                <input type="number" step="100000" min="0" value={form.transportAllowance} onChange={e => up('transportAllowance', e.target.value)} />
              </Field>
              <Field label="Phụ cấp điện thoại">
                <input type="number" step="50000" min="0" value={form.phoneAllowance} onChange={e => up('phoneAllowance', e.target.value)} />
              </Field>
              <Field label="Phụ cấp trách nhiệm">
                <input type="number" step="100000" min="0" value={form.responsibilityAllowance} onChange={e => up('responsibilityAllowance', e.target.value)} />
              </Field>
            </div>
            <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 10, marginTop: 16, paddingTop: 14, borderTop: '1px solid #f1f5f9' }}>
              <button type="button" className="btn ghost sm" onClick={() => navigate('/employees')}>Hủy / Quay lại</button>
              <button type="submit" className="btn sm" disabled={saving}>
                {saving ? 'Đang lưu…' : (isNew ? 'Lưu & Tạo nhân sự' : 'Lưu hồ sơ nhân sự')}
              </button>
            </div>
          </div>
        </form>
      )}

      {/* TAB 2: Attendance & Shift Schedules */}
      {!isNew && tab === 'attendance' && (
        <div className="charts-grid" style={{ gridTemplateColumns: '1.25fr 1fr' }}>
          <div className="card" style={{ padding: 0 }}>
            <div className="card-header" style={{ margin: 0, padding: '14px 18px' }}>
              <h2 className="card-title">Lịch sử Chấm công ({(emp.attendances || []).length})</h2>
              <div style={{ display: 'flex', gap: 6 }}>
                <button type="button" className="btn xs" onClick={handleCheckIn}>Chấm vào</button>
                <button type="button" className="btn xs ghost" onClick={handleCheckOut}>Chấm ra</button>
              </div>
            </div>
            <div className="table-wrap">
              <table data-no-row-detail="true">
                <thead>
                  <tr>
                    <th>Ngày công</th><th>Giờ vào</th><th>Giờ ra</th><th className="right">Giờ công</th><th className="right">Muộn</th><th>Trạng thái</th>
                  </tr>
                </thead>
                <tbody>
                  {(emp.attendances || []).map(a => (
                    <tr key={a.id}>
                      <td className="mono">{a.workDate}</td>
                      <td className="mono">{fmtTime(a.checkIn)}</td>
                      <td className="mono">{fmtTime(a.checkOut)}</td>
                      <td className="right tnum">{a.workHours ? `${a.workHours}h` : '—'}</td>
                      <td className="right tnum">{a.lateMinutes > 0 ? <span style={{ color: 'var(--warn)', fontWeight: 700 }}>{a.lateMinutes}p</span> : '0p'}</td>
                      <td><Badge text={a.statusText} css={a.statusCss} /></td>
                    </tr>
                  ))}
                  {(emp.attendances || []).length === 0 && (
                    <tr><td colSpan={6} className="muted center" style={{ padding: 24 }}>Chưa có dữ liệu chấm công cho nhân sự này.</td></tr>
                  )}
                </tbody>
              </table>
            </div>
          </div>

          <div className="card" style={{ padding: 0 }}>
            <div className="card-header" style={{ margin: 0, padding: '14px 18px' }}>
              <h2 className="card-title">Lịch Phân ca làm việc ({(emp.shiftSchedules || []).length})</h2>
              <Link to="/attendance" className="btn xs ghost">Mở lịch phân ca →</Link>
            </div>
            <div className="table-wrap">
              <table data-no-row-detail="true">
                <thead>
                  <tr><th>Ngày</th><th>Ca làm việc</th><th>Khung giờ</th><th>Loại</th></tr>
                </thead>
                <tbody>
                  {(emp.shiftSchedules || []).map(s => (
                    <tr key={s.id}>
                      <td className="mono">{s.workDate}</td>
                      <td><b>{s.shiftCode || '—'}</b> <span className="muted">{s.shiftName || ''}</span></td>
                      <td className="mono">{s.shiftTime}</td>
                      <td>{s.isDayOff ? <Badge text="Ngày nghỉ" css="secondary" /> : <Badge text="Ca làm" css="primary" />}</td>
                    </tr>
                  ))}
                  {(emp.shiftSchedules || []).length === 0 && (
                    <tr><td colSpan={4} className="muted center" style={{ padding: 24 }}>Chưa có lịch phân ca riêng (áp dụng ca hành chính chuẩn).</td></tr>
                  )}
                </tbody>
              </table>
            </div>
          </div>
        </div>
      )}

      {/* TAB 3: Leaves & Overtimes */}
      {!isNew && tab === 'leave-ot' && (
        <>
          <div className="card" style={{ padding: 0 }}>
            <div className="card-header" style={{ margin: 0, padding: '14px 18px' }}>
              <h2 className="card-title">Đơn xin Nghỉ phép ({(emp.leaves || []).length})</h2>
              <Link to="/leaves" className="btn xs ghost">Quản lý đơn phép →</Link>
            </div>
            <div className="table-wrap">
              <table data-no-row-detail="true">
                <thead>
                  <tr>
                    <th>Loại phép</th><th>Ca nghỉ</th><th>Từ ngày</th><th>Đến ngày</th><th className="right">Số ngày</th><th>Lý do</th><th>Trạng thái</th>
                  </tr>
                </thead>
                <tbody>
                  {(emp.leaves || []).map(l => (
                    <tr key={l.id}>
                      <td><b>{l.type}</b></td>
                      <td>{l.sessionText || 'Cả ngày'}</td>
                      <td className="mono">{fmtDate(l.fromDate)}</td>
                      <td className="mono">{fmtDate(l.toDate)}</td>
                      <td className="right tnum"><b>{l.days}</b></td>
                      <td className="muted">{l.reason || '—'}</td>
                      <td><Badge text={l.status} css={l.statusCss} /></td>
                    </tr>
                  ))}
                  {(emp.leaves || []).length === 0 && (
                    <tr><td colSpan={7} className="muted center" style={{ padding: 24 }}>Chưa phát sinh đơn nghỉ phép.</td></tr>
                  )}
                </tbody>
              </table>
            </div>
          </div>

          <div className="card" style={{ padding: 0 }}>
            <div className="card-header" style={{ margin: 0, padding: '14px 18px' }}>
              <h2 className="card-title">Phiếu Làm thêm giờ — OT ({(emp.overtimes || []).length})</h2>
              <Link to="/overtimes" className="btn xs ghost">Quản lý tăng ca OT →</Link>
            </div>
            <div className="table-wrap">
              <table data-no-row-detail="true">
                <thead>
                  <tr>
                    <th>Ngày OT</th><th>Loại OT</th><th className="right">Hệ số</th><th className="right">Số giờ</th><th className="right">Ước tính tiền OT</th><th>Lý do</th><th>Trạng thái</th>
                  </tr>
                </thead>
                <tbody>
                  {(emp.overtimes || []).map(o => (
                    <tr key={o.id}>
                      <td className="mono">{o.workDate}</td>
                      <td>{o.otTypeName}</td>
                      <td className="right tnum">×{o.multiplier}</td>
                      <td className="right tnum"><b>{o.hours}h</b></td>
                      <td className="right tnum" style={{ color: 'var(--brand)', fontWeight: 700 }}>{fmtMoney(o.estPay)}</td>
                      <td className="muted">{o.reason || '—'}</td>
                      <td><Badge text={o.statusText} css={o.statusCss} /></td>
                    </tr>
                  ))}
                  {(emp.overtimes || []).length === 0 && (
                    <tr><td colSpan={7} className="muted center" style={{ padding: 24 }}>Chưa phát sinh phiếu làm thêm giờ.</td></tr>
                  )}
                </tbody>
              </table>
            </div>
          </div>
        </>
      )}

      {/* TAB 4: Payroll Lines & Commissions */}
      {!isNew && tab === 'payroll' && (
        <>
          <div className="card" style={{ padding: 0 }}>
            <div className="card-header" style={{ margin: 0, padding: '14px 18px' }}>
              <h2 className="card-title">Lịch sử Phiếu lương ({(emp.payrollLines || []).length} kỳ)</h2>
              <div style={{ display: 'flex', gap: 8, alignItems: 'center', flexWrap: 'wrap' }}>
                <input type="month" value={payslipPeriod} onChange={e => setPayslipPeriod(e.target.value)} style={{ width: 145, padding: '4px 8px' }} aria-label="Chọn kỳ phiếu lương" />
                <button type="button" className="btn xs" disabled={busyPdf} onClick={() => previewPayslipPdf(payslipPeriod)}>
                  Xem &amp; In Phiếu lương PDF
                </button>
              </div>
            </div>
            <div className="table-wrap">
              <table data-no-row-detail="true">
                <thead>
                  <tr>
                    <th>Kỳ lương</th><th className="right">Công</th><th className="right">Lương PR</th><th className="right">OT</th>
                    <th className="right">Hoa hồng</th><th className="right">Tổng Gross</th><th className="right">BH 10.5%</th>
                    <th className="right">Thuế TNCN</th><th className="right">Thực nhận (Net)</th><th className="right">Phiếu lương</th>
                  </tr>
                </thead>
                <tbody>
                  {(emp.payrollLines || []).map(l => (
                    <tr key={l.id}>
                      <td className="mono">
                        <Link to={`/payrolls/${l.runId}`} className="hr-link"><b>{l.period}</b></Link>
                        {' '}{l.closed ? <Badge text="Chốt" css="success" /> : <Badge text="Mở" css="info" />}
                      </td>
                      <td className="right tnum">{l.paidDays}/{l.standardDays}</td>
                      <td className="right tnum">{fmtMoney(l.baseSalary)}</td>
                      <td className="right tnum">{fmtMoney(l.overtimePay)}</td>
                      <td className="right tnum">{fmtMoney(l.commissionAmount)}</td>
                      <td className="right tnum">{fmtMoney(l.grossPay)}</td>
                      <td className="right tnum">{fmtMoney(l.totalEmpIns)}</td>
                      <td className="right tnum">{fmtMoney(l.pitTax)}</td>
                      <td className="right tnum"><b style={{ color: 'var(--brand)' }}>{fmtMoney(l.net)}</b></td>
                      <td className="right">
                        <button type="button" className="btn xs ghost" disabled={busyPdf} onClick={() => previewPayslipPdf(l.period)}>
                          Xem PDF A4
                        </button>
                      </td>
                    </tr>
                  ))}
                  {(emp.payrollLines || []).length === 0 && (
                    <tr><td colSpan={10} className="muted center" style={{ padding: 24 }}>Chưa có kỳ bảng lương nào — có thể bấm "Xem &amp; In Phiếu lương PDF" để xem phiếu tạm tính.</td></tr>
                  )}
                </tbody>
              </table>
            </div>
          </div>

          <div className="card" style={{ padding: 0 }}>
            <div className="card-header" style={{ margin: 0, padding: '14px 18px' }}>
              <h2 className="card-title">Lịch sử Hoa hồng Sales &amp; KTV ({(emp.commissions || []).length})</h2>
              <Link to="/commissions" className="btn xs ghost">Mở máy tính hoa hồng →</Link>
            </div>
            <div className="table-wrap">
              <table data-no-row-detail="true">
                <thead>
                  <tr>
                    <th>Kỳ</th><th>Mô hình</th><th className="right">Cơ sở tính</th><th className="right">Target / Hệ số</th>
                    <th className="right">Thực chi</th><th>Trạng thái</th><th>Ghi chú</th>
                  </tr>
                </thead>
                <tbody>
                  {(emp.commissions || []).map(c => (
                    <tr key={c.id}>
                      <td className="mono"><b>{c.period}</b></td>
                      <td><Badge text={c.modeName} css={c.mode === 0 ? 'primary' : 'info'} /></td>
                      <td className="right tnum">{c.mode === 0 ? fmtMoney(c.netRevenue) : `${c.standardBillableHours}h`}</td>
                      <td className="right tnum">{c.mode === 0 ? `${c.attainmentPct}% (${c.appliedRatePct}%)` : `×${c.qualityMultiplier}`}</td>
                      <td className="right tnum"><b style={{ color: 'var(--brand)' }}>{fmtMoney(c.finalAmount)}</b></td>
                      <td><Badge text={c.statusText} css={c.statusCss} /></td>
                      <td className="muted">{c.note || '—'}</td>
                    </tr>
                  ))}
                  {(emp.commissions || []).length === 0 && (
                    <tr><td colSpan={7} className="muted center" style={{ padding: 24 }}>Chưa phát sinh phiếu hoa hồng cho nhân sự này.</td></tr>
                  )}
                </tbody>
              </table>
            </div>
          </div>
        </>
      )}

      {/* TAB 5: Performance & OKR */}
      {!isNew && tab === 'okr' && (
        <div className="card" style={{ padding: 0 }}>
          <div className="card-header" style={{ margin: 0, padding: '14px 18px' }}>
            <h2 className="card-title">Đánh giá Hiệu suất &amp; Mục tiêu OKR ({(emp.reviews || []).length})</h2>
            <Link to="/performance" className="btn xs ghost">Quản lý chu kỳ OKR →</Link>
          </div>
          <div className="table-wrap">
            <table data-no-row-detail="true">
              <thead>
                <tr>
                  <th>Chu kỳ</th><th>Mục tiêu OKR / Kết quả then chốt</th><th>Người đánh giá</th>
                  <th className="right">Tự chấm</th><th className="right">QL chấm</th><th className="right">Điểm chốt</th><th>Hạng</th><th>Trạng thái</th>
                </tr>
              </thead>
              <tbody>
                {(emp.reviews || []).map(r => (
                  <tr key={r.id}>
                    <td><b>{r.cycleName || r.cycleCode || '—'}</b></td>
                    <td>
                      <b>{r.objectiveTitle}</b>
                      {r.keyResultsText && <div className="muted" style={{ fontSize: 12, marginTop: 2 }}>{r.keyResultsText}</div>}
                      {r.feedback && <div className="muted" style={{ fontSize: 11.5, fontStyle: 'italic' }}>Nhận xét: {r.feedback}</div>}
                    </td>
                    <td>{r.reviewerName}</td>
                    <td className="right tnum">{r.selfScore}</td>
                    <td className="right tnum">{r.managerScore}</td>
                    <td className="right tnum"><b>{r.finalScore}</b></td>
                    <td><Badge text={`Hạng ${r.ratingGrade}`} css={r.ratingGrade === 'S' || r.ratingGrade === 'A' ? 'success' : 'info'} /></td>
                    <td><Badge text={r.statusText} css={r.statusCss} /></td>
                  </tr>
                ))}
                {(emp.reviews || []).length === 0 && (
                  <tr><td colSpan={8} className="muted center" style={{ padding: 24 }}>Chưa có phiếu đánh giá OKR/KPI nào.</td></tr>
                )}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {/* TAB 6: Onboarding & Offboarding Checklists */}
      {!isNew && tab === 'checklist' && (
        <>
          <div className="toolbar">
            <div className="muted">Theo dõi bàn giao tài khoản, thiết bị IT, hợp đồng lao động &amp; thủ tục BHXH.</div>
            <div className="sp" />
            <button type="button" className="btn xs" onClick={() => handleCreateOnboardingChecklist(0)}>+ Tạo Checklist Onboarding</button>
            <button type="button" className="btn xs ghost" onClick={() => handleCreateOnboardingChecklist(1)}>+ Tạo Checklist Offboarding</button>
          </div>
          {(emp.checklists || []).length === 0 ? (
            <div className="card center muted" style={{ padding: 28 }}>
              Chưa có checklist Onboarding / Offboarding nào cho nhân sự này.
            </div>
          ) : (
            (emp.checklists || []).map(cl => (
              <div key={cl.id} className="card">
                <div className="card-header">
                  <div>
                    <div style={{ display: 'flex', alignItems: 'center', gap: 8, flexWrap: 'wrap' }}>
                      <Badge text={cl.flowTypeName} css={cl.flowType === 0 ? 'primary' : 'warning'} />
                      <h2 className="card-title">{cl.title}</h2>
                      <Badge text={cl.statusText} css={cl.statusCss} />
                    </div>
                    <div className="muted" style={{ marginTop: 3 }}>
                      Hạn hoàn tất: {cl.targetDate} · Tiến độ: <b>{cl.doneCount}/{cl.totalCount}</b> ({cl.progressPct}%)
                    </div>
                  </div>
                </div>
                <div className="hr-progress" style={{ marginBottom: 14 }}>
                  <div className="hr-progress-bar" style={{ width: `${cl.progressPct}%` }} />
                </div>
                <div className="table-wrap" style={{ marginBottom: 12 }}>
                  <table data-no-row-detail="true">
                    <thead>
                      <tr><th style={{ width: 42 }}>Xong</th><th>Nhóm</th><th>Hạng mục công việc</th><th>Phụ trách</th><th>Hoàn tất bởi</th></tr>
                    </thead>
                    <tbody>
                      {(cl.items || []).map(it => (
                        <tr key={it.id}>
                          <td className="center">
                            <input
                              type="checkbox"
                              checked={Boolean(it.isCompleted)}
                              onChange={() => handleToggleChecklistItem(it.id)}
                              style={{ width: 16, height: 16, cursor: 'pointer' }}
                              aria-label={it.title}
                            />
                          </td>
                          <td><span className="pill">{it.category}</span></td>
                          <td style={{ textDecoration: it.isCompleted ? 'line-through' : 'none', opacity: it.isCompleted ? 0.65 : 1 }}>
                            <b>{it.title}</b>
                          </td>
                          <td>{it.assigneeRole}</td>
                          <td className="muted">{it.isCompleted ? `${it.completedBy || 'HR'} · ${fmtDateTime(it.completedAt)}` : 'Chưa xong'}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
                <div style={{ display: 'flex', gap: 8 }}>
                  <input
                    value={newTaskByCl[cl.id] || ''}
                    onChange={e => setNewTaskByCl(prev => ({ ...prev, [cl.id]: e.target.value }))}
                    onKeyDown={e => e.key === 'Enter' && handleAddChecklistItem(cl.id)}
                    placeholder="Bổ sung hạng mục checklist mới..."
                  />
                  <button type="button" className="btn xs ghost" onClick={() => handleAddChecklistItem(cl.id)}>+ Thêm mục</button>
                </div>
              </div>
            ))
          )}
        </>
      )}

      {/* TAB 7: Audit Logs */}
      {!isNew && tab === 'audit' && (
        <div className="card" style={{ padding: 0 }}>
          <div className="card-header" style={{ margin: 0, padding: '14px 18px' }}>
            <h2 className="card-title">Nhật ký Thay đổi Hồ sơ (Audit Log · {(emp.auditLogs || []).length})</h2>
            <Link to="/reports" className="btn xs ghost">Nhật ký toàn hệ thống →</Link>
          </div>
          <div className="table-wrap">
            <table data-no-row-detail="true">
              <thead>
                <tr><th>Thời gian</th><th>Tác nhân</th><th>Hành động</th><th>Đối tượng</th><th>Nội dung thay đổi</th></tr>
              </thead>
              <tbody>
                {(emp.auditLogs || []).map(a => (
                  <tr key={a.id}>
                    <td className="mono muted">{fmtDateTime(a.createdAt)}</td>
                    <td><b>{a.actor}</b></td>
                    <td><Badge text={a.action} css="primary" /></td>
                    <td className="mono">{a.entityName} #{a.entityId}</td>
                    <td>{a.summary}</td>
                  </tr>
                ))}
                {(emp.auditLogs || []).length === 0 && (
                  <tr><td colSpan={5} className="muted center" style={{ padding: 24 }}>Chưa ghi nhận thay đổi nào cho hồ sơ này.</td></tr>
                )}
              </tbody>
            </table>
          </div>
        </div>
      )}
    </div>
  )
}
