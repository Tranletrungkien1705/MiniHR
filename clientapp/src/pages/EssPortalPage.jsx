import React, { useCallback, useEffect, useMemo, useState } from 'react'
import { HrPending } from '../components/hrMotion.jsx'
import { api, exportCurrentTable, fetchExportBlob, fmtDate, fmtMoney, LEAVESESSIONS, LEAVETYPES, vnTodayIso } from '../api'
import { Badge, Field, Flash, Icon, Modal, ShiftConflictAlert } from '../components/EnterprisePrimitives'
import { openVinaPdfPreview, useVinaPageExport } from '../vinacore-ui/index.js'

function buildVnUtcWindow(fromIso, toIso, startTime = '08:00', endTime = '17:30') {
  const f = fromIso || vnTodayIso()
  const t = toIso || f
  const startUtc = new Date(`${f}T${startTime}:00+07:00`).toISOString()
  const endDateObj = new Date(`${t}T${endTime}:00+07:00`)
  return { startUtc, endUtc: endDateObj.toISOString() }
}

export function EssPortalPage() {
  const [balance, setBalance] = useState(null)
  const [payslipData, setPayslipData] = useState(null)
  const [loading, setLoading] = useState(true)
  const [msg, setMsg] = useState(null)
  const [tab, setTab] = useState('leave')
  const [printSlip, setPrintSlip] = useState(null)

  const today = vnTodayIso()
  const [leaveForm, setLeaveForm] = useState({
    type: 0,
    session: 0,
    fromDate: today,
    toDate: today,
    reason: ''
  })
  const [submitting, setSubmitting] = useState(false)
  const [conflict, setConflict] = useState(null)
  const [checkingConflict, setCheckingConflict] = useState(false)

  const loadAll = useCallback(async () => {
    setLoading(true)
    try {
      const [balRes, payRes] = await Promise.all([
        api.essMyLeaveBalance(),
        api.essMyPayslips()
      ])
      setBalance(balRes.data)
      setPayslipData(payRes.data)
    } catch (e) {
      setMsg({ ok: false, text: e.message || 'Không tải được dữ liệu Cổng Nhân viên ESS.' })
    } finally {
      setLoading(false)
    }
  }, [])

  useEffect(() => { loadAll() }, [loadAll])

  useEffect(() => {
    if (!balance?.employeeId || !leaveForm.fromDate) return
    let alive = true
    const sess = Number(leaveForm.session)
    const st = sess === 2 ? '13:30' : '08:00'
    const en = sess === 1 ? '12:00' : '17:30'
    const toD = sess !== 0 ? leaveForm.fromDate : (leaveForm.toDate || leaveForm.fromDate)
    const { startUtc, endUtc } = buildVnUtcWindow(leaveForm.fromDate, toD, st, en)
    setCheckingConflict(true)
    api.validateShiftConflicts({ employeeId: Number(balance.employeeId), startUtc, endUtc })
      .then(r => { if (alive) setConflict(r.data) })
      .catch(() => { if (alive) setConflict(null) })
      .finally(() => { if (alive) setCheckingConflict(false) })
    return () => { alive = false }
  }, [balance?.employeeId, leaveForm.fromDate, leaveForm.toDate, leaveForm.session])

  const submitQuickLeave = async (e) => {
    e.preventDefault()
    setSubmitting(true)
    try {
      const r = await api.essFileMyLeave({
        employeeId: balance?.employeeId,
        type: Number(leaveForm.type),
        session: Number(leaveForm.session),
        fromDate: leaveForm.fromDate,
        toDate: Number(leaveForm.session) !== 0 ? leaveForm.fromDate : leaveForm.toDate,
        reason: leaveForm.reason || 'Xin nghỉ phép qua Cổng Nhân viên ESS'
      })
      setMsg({ ok: true, text: r.data?.msg || 'Đã gửi đơn nghỉ phép thành công.' })
      setLeaveForm(prev => ({ ...prev, reason: '' }))
      loadAll()
    } catch (err) {
      setMsg({ ok: false, text: err.message })
    } finally {
      setSubmitting(false)
    }
  }

  const previewPdf = async (period) => {
    const empId = payslipData?.employee?.id || balance?.employeeId
    if (!empId) return
    try {
      const blob = await fetchExportBlob(api.exportPayslipUrl(empId, period))
      openVinaPdfPreview(blob, `Phiếu lương ${period} — ${payslipData?.employee?.code || ''}`, `PhieuLuong-${period}.pdf`)
    } catch (ex) {
      setMsg({ ok: false, text: ex.message })
    }
  }

  const payslips = payslipData?.payslips || []
  const leaves = balance?.leaves || []

  const exportConfig = useMemo(() => {
    if (tab === 'payslips') {
      const cols = ['Kỳ lương', 'Công', 'Lương PR', 'OT', 'Hoa hồng', 'Gross', 'BH 10.5%', 'TNCN', 'Thực nhận (Net)']
      const rows = payslips.map(p => [
        p.period, `${p.paidDays}/${p.standardDays}`, Number(p.baseSalary), Number(p.overtimePay),
        Number(p.commissionAmount), Number(p.grossPay), Number(p.totalEmpIns), Number(p.pitTax), Number(p.net)
      ])
      return {
        screenKey: 'hr-ess-payslips',
        title: `Phiếu lương Cá nhân — ${payslipData?.employee?.fullName || 'ESS'}`,
        onExportExcel: () => exportCurrentTable('xlsx', 'Phieu-Luong-Ca-Nhan-ESS', cols, rows, 'PhieuLuongESS'),
        onExportPdf: () => exportCurrentTable('pdf', 'PHIẾU LƯƠNG CÁ NHÂN ESS', cols, rows)
      }
    }
    const cols = ['Loại phép', 'Ca', 'Từ ngày', 'Đến ngày', 'Số ngày', 'Lý do', 'Trạng thái']
    const rows = leaves.map(l => [l.type, l.sessionText, fmtDate(l.fromDate), fmtDate(l.toDate), Number(l.days), l.reason || '', l.statusText])
    return {
      screenKey: 'hr-ess-leaves',
      title: `Quỹ phép & Đơn nghỉ của tôi — ${balance?.fullName || 'ESS'}`,
      onExportExcel: () => exportCurrentTable('xlsx', 'Don-Nghi-Phep-Ca-Nhan', cols, rows, 'NghiPhepESS'),
      onExportPdf: () => exportCurrentTable('pdf', 'QUỸ PHÉP & ĐƠN NGHỈ CÁ NHÂN', cols, rows)
    }
  }, [tab, payslips, leaves, payslipData, balance])
  useVinaPageExport(exportConfig, [exportConfig])

  if (loading && !balance) {
    return <HrPending scene="roster" label="Đang tải Cổng Nhân viên Tự phục vụ (ESS)…" />
  }

  const emp = payslipData?.employee

  return (
    <>
      <div className="toolbar">
        <div>
          <h1>Cổng Nhân viên Tự phục vụ (ESS)</h1>
          <div className="muted">
            {balance ? `${balance.employeeCode} · ${balance.fullName} (${balance.department})` : 'Hồ sơ cá nhân'} · Tra cứu quỹ phép năm, nộp đơn 1 chạm &amp; in phiếu lương bảo mật.
          </div>
        </div>
        <div className="sp" />
        <button type="button" className="btn ghost sm" onClick={loadAll} disabled={loading}>
          {loading ? 'Đang tải…' : 'Làm mới'}
        </button>
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      {balance && (
        <div className="kpi-grid">
          <div className="kpi">
            <div className="kpi-top"><span className="kpi-label">Phép năm được cấp</span><span className="kpi-icon"><Icon name="calendar" /></span></div>
            <div className="kpi-val">{balance.annualLeaveDays} ngày</div>
            <div className="kpi-sub"><span>Tiêu chuẩn năm</span><span className="delta-up">Còn {balance.remainingDays} ngày</span></div>
          </div>
          <div className="kpi">
            <div className="kpi-top"><span className="kpi-label">Đã nghỉ phép năm</span><span className="kpi-icon"><Icon name="clock" /></span></div>
            <div className="kpi-val">{balance.usedDays} ngày</div>
            <div className="kpi-sub"><span>Đơn đã duyệt</span></div>
          </div>
          <div className="kpi">
            <div className="kpi-top"><span className="kpi-label">Đang chờ duyệt</span><span className="kpi-icon"><Icon name="layers" /></span></div>
            <div className="kpi-val" style={{ color: 'var(--warn)' }}>{balance.pendingDays} ngày</div>
            <div className="kpi-sub"><span>Chờ C1 / C2</span></div>
          </div>
          <div className="kpi">
            <div className="kpi-top"><span className="kpi-label">Phiếu lương của tôi</span><span className="kpi-icon"><Icon name="finance" /></span></div>
            <div className="kpi-val" style={{ color: 'var(--brand)' }}>{payslips.length} kỳ</div>
            <div className="kpi-sub"><span>{emp?.bankName || 'Ngân hàng'}: {emp?.maskedBankAccount || '—'}</span></div>
          </div>
        </div>
      )}

      <div className="hr-tabs">
        <button type="button" className={`hr-tab ${tab === 'leave' ? 'active' : ''}`} onClick={() => setTab('leave')}>
          1. Quỹ phép &amp; Xin nghỉ 1 chạm ({leaves.length})
        </button>
        <button type="button" className={`hr-tab ${tab === 'payslips' ? 'active' : ''}`} onClick={() => setTab('payslips')}>
          2. Phiếu lương Cá nhân ({payslips.length})
        </button>
      </div>

      {tab === 'leave' && (
        <div className="hr-sim-grid">
          <div className="card">
            <div className="card-header">
              <h2 className="card-title">Nộp đơn Nghỉ phép Nhanh (1-Click)</h2>
              <Badge text={`Còn ${balance?.remainingDays ?? 0} ngày`} css="success" />
            </div>
            <ShiftConflictAlert result={conflict} loading={checkingConflict} />
            <form onSubmit={submitQuickLeave} style={{ display: 'grid', gap: 12 }}>
              <div className="form-grid">
                <Field label="Loại phép">
                  <select value={leaveForm.type} onChange={e => setLeaveForm({ ...leaveForm, type: e.target.value })}>
                    {LEAVETYPES.map((t, i) => <option key={i} value={i}>{t}</option>)}
                  </select>
                </Field>
                <Field label="Ca nghỉ">
                  <select value={leaveForm.session} onChange={e => setLeaveForm({ ...leaveForm, session: e.target.value })}>
                    {LEAVESESSIONS.map((s, i) => <option key={i} value={i}>{s}</option>)}
                  </select>
                </Field>
                <Field label="Từ ngày">
                  <input type="date" value={leaveForm.fromDate} onChange={e => setLeaveForm({ ...leaveForm, fromDate: e.target.value })} />
                </Field>
                {Number(leaveForm.session) === 0 && (
                  <Field label="Đến ngày">
                    <input type="date" value={leaveForm.toDate} onChange={e => setLeaveForm({ ...leaveForm, toDate: e.target.value })} />
                  </Field>
                )}
              </div>
              <Field label="Lý do xin nghỉ">
                <input value={leaveForm.reason} onChange={e => setLeaveForm({ ...leaveForm, reason: e.target.value })} placeholder="VD: Giải quyết việc gia đình…" />
              </Field>
              <div style={{ display: 'flex', justifyContent: 'flex-end' }}>
                <button type="submit" className="btn sm" disabled={submitting}>
                  {submitting ? 'Đang gửi…' : 'Gửi đơn nghỉ phép ngay'}
                </button>
              </div>
            </form>
          </div>

          <div className="card" style={{ padding: 0 }}>
            <div className="card-header" style={{ margin: 0, padding: '14px 18px' }}>
              <h2 className="card-title">Lịch sử Đơn nghỉ phép của tôi ({leaves.length})</h2>
            </div>
            <div className="table-wrap">
              <table>
                <thead>
                  <tr><th>Loại phép</th><th>Thời gian</th><th className="right">Ngày</th><th>Lý do</th><th>Trạng thái</th></tr>
                </thead>
                <tbody>
                  {leaves.map(l => (
                    <tr key={l.id}>
                      <td><b>{l.type}</b><div className="muted">{l.sessionText}</div></td>
                      <td className="tnum">{fmtDate(l.fromDate)} – {fmtDate(l.toDate)}</td>
                      <td className="right tnum"><b>{l.days}</b></td>
                      <td className="muted">{l.reason || '—'}</td>
                      <td><Badge text={l.statusText} css={l.statusCss} /></td>
                    </tr>
                  ))}
                  {leaves.length === 0 && (
                    <tr><td colSpan={5} className="muted center" style={{ padding: 20 }}>Chưa có đơn nghỉ phép nào.</td></tr>
                  )}
                </tbody>
              </table>
            </div>
          </div>
        </div>
      )}

      {tab === 'payslips' && (
        <div className="card" style={{ padding: 0 }}>
          <div className="card-header" style={{ margin: 0, padding: '14px 18px' }}>
            <div>
              <h2 className="card-title">Bảng kê Phiếu lương Cá nhân ({payslips.length} kỳ)</h2>
              <div className="muted">Phạm vi bảo mật SELF_ONLY · {emp?.code} — {emp?.fullName} ({emp?.maskedBankAccount})</div>
            </div>
          </div>
          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>Kỳ lương</th><th className="right">Công</th><th className="right">Lương PR</th>
                  <th className="right">OT + HH</th><th className="right">Tổng Gross</th>
                  <th className="right">BH 10.5%</th><th className="right">Thuế TNCN</th>
                  <th className="right">Thực nhận (Net)</th><th>Khóa sổ</th><th className="right">Phiếu lương</th>
                </tr>
              </thead>
              <tbody>
                {payslips.map(p => (
                  <tr key={p.id}>
                    <td className="mono"><b>{p.period}</b></td>
                    <td className="right tnum">{p.paidDays}/{p.standardDays}</td>
                    <td className="right tnum">{fmtMoney(p.baseSalary)}</td>
                    <td className="right tnum">{fmtMoney(Number(p.overtimePay || 0) + Number(p.commissionAmount || 0))}</td>
                    <td className="right tnum">{fmtMoney(p.grossPay)}</td>
                    <td className="right tnum">-{fmtMoney(p.totalEmpIns)}</td>
                    <td className="right tnum" style={{ color: p.pitTax > 0 ? 'var(--err)' : undefined }}>-{fmtMoney(p.pitTax)}</td>
                    <td className="right tnum"><b style={{ color: 'var(--brand)' }}>{fmtMoney(p.net)}</b></td>
                    <td><Badge text={p.isImmutableLocked ? 'CFO Khóa cứng' : p.closed ? 'Đã chốt' : 'Đang mở'} css={p.isImmutableLocked || p.closed ? 'success' : 'info'} /></td>
                    <td className="right">
                      <div style={{ display: 'inline-flex', gap: 6 }}>
                        <button type="button" className="btn xs ghost" onClick={() => setPrintSlip(p)}>Xem &amp; In</button>
                        <button type="button" className="btn xs" onClick={() => previewPdf(p.period)}>PDF</button>
                      </div>
                    </td>
                  </tr>
                ))}
                {payslips.length === 0 && (
                  <tr><td colSpan={10} className="muted center" style={{ padding: 24 }}>Chưa có dữ liệu phiếu lương.</td></tr>
                )}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {printSlip && (
        <Modal
          wide
          title={`Phiếu lương Chi tiết Kỳ ${printSlip.period} — ${emp?.fullName || ''}`}
          onClose={() => setPrintSlip(null)}
          footer={
            <>
              <button type="button" className="btn gray sm no-print" onClick={() => setPrintSlip(null)}>Đóng</button>
              <button type="button" className="btn ghost sm no-print" onClick={() => previewPdf(printSlip.period)}>Tải PDF</button>
              <button type="button" className="btn sm no-print" onClick={() => window.print()}>In Phiếu lương</button>
            </>
          }
        >
          <div style={{ display: 'grid', gap: 14 }}>
            <div style={{ display: 'flex', justifyContent: 'space-between', flexWrap: 'wrap', gap: 8, paddingBottom: 10, borderBottom: '1px solid var(--border)' }}>
              <div>
                <div style={{ fontWeight: 800, fontSize: 16 }}>PHIẾU LƯƠNG CÁ NHÂN · KỲ {printSlip.period}</div>
                <div className="muted">{emp?.code} — {emp?.fullName} · {emp?.deptName} · {emp?.position}</div>
              </div>
              <div className="right">
                <div className="muted">Tài khoản nhận lương</div>
                <div className="mono"><b>{emp?.bankName || 'Ngân hàng'} · {emp?.maskedBankAccount}</b></div>
              </div>
            </div>
            <div className="detail-kv-grid" style={{ border: '1px solid var(--border)', borderRadius: 10, overflow: 'hidden' }}>
              <div className="detail-kv"><div className="detail-kv-label">Lương hợp đồng / Pro-rata</div><div className="detail-kv-val tnum">{fmtMoney(printSlip.contractBaseSalary)} → <b>{fmtMoney(printSlip.baseSalary)}</b> ({printSlip.paidDays}/{printSlip.standardDays} công)</div></div>
              <div className="detail-kv"><div className="detail-kv-label">Làm thêm giờ (OT) &amp; Hoa hồng</div><div className="detail-kv-val tnum">OT {printSlip.overtimeHours}h: {fmtMoney(printSlip.overtimePay)} · HH: {fmtMoney(printSlip.commissionAmount)}</div></div>
              <div className="detail-kv"><div className="detail-kv-label">Phụ cấp ăn ca &amp; khác</div><div className="detail-kv-val tnum">{fmtMoney(printSlip.allowances)}</div></div>
              <div className="detail-kv"><div className="detail-kv-label">Tổng thu nhập (Gross)</div><div className="detail-kv-val tnum"><b>{fmtMoney(printSlip.grossPay)}</b></div></div>
              <div className="detail-kv"><div className="detail-kv-label">BHXH 8% + BHYT 1.5% + BHTN 1%</div><div className="detail-kv-val tnum">-{fmtMoney(printSlip.totalEmpIns)}</div></div>
              <div className="detail-kv"><div className="detail-kv-label">Thuế TNCN (Giảm trừ {fmtMoney((printSlip.personalDeduction || 0) + (printSlip.dependentDeduction || 0))})</div><div className="detail-kv-val tnum" style={{ color: 'var(--err)' }}>-{fmtMoney(printSlip.pitTax)}</div></div>
              <div className="detail-kv full" style={{ background: 'var(--brand-soft)' }}>
                <div className="detail-kv-label">THỰC NHẬN CHUYỂN KHOẢN (NET SALARY)</div>
                <div className="detail-kv-val tnum" style={{ fontSize: 20, color: 'var(--brand)', fontWeight: 800 }}>{fmtMoney(printSlip.net)}</div>
              </div>
            </div>
          </div>
        </Modal>
      )}
    </>
  )
}
