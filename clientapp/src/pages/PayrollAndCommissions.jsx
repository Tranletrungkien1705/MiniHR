import React, { useEffect, useState } from 'react'
import { api, COMMMODES, COMMSTATUS, exportCurrentTable, fmtDate, fmtMoney, vnPeriodIso, WAGEREGIONS } from '../api'
import { Badge, DataTablePager, DetailDrawer, Field, Flash, Icon, Modal, WorkflowStepper } from '../components/EnterprisePrimitives'
import { useVinaPageExport } from '../vinacore-ui/index.js'

export function Payrolls() {
  const [tab, setTab] = useState('runs')
  const [rows, setRows] = useState([])
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [totalCount, setTotalCount] = useState(0)
  const [openId, setOpenId] = useState(null)
  const [period, setPeriod] = useState(vnPeriodIso())
  const [msg, setMsg] = useState(null)

  const load = (p = page, ps = pageSize) => {
    api.payrolls({ page: p, pageSize: ps }).then(r => {
      const d = r.data
      if (d?.items) { setRows(d.items); setTotalCount(d.totalCount); setPage(d.page) }
      else { setRows(d || []); setTotalCount((d || []).length) }
    }).catch(e => setMsg({ ok: false, text: e.message }))
  }

  useEffect(() => { load(page, pageSize) }, [page, pageSize])

  const run = async () => {
    try {
      const r = await api.runPayroll(period)
      setMsg({ ok: true, text: r.data.msg || ('Đã tính bảng lương ' + period) })
      load(1, pageSize)
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  useVinaPageExport({
    screenKey: `hr-payrolls-${tab}`,
    title: tab === 'sim' ? 'Giả lập Lương Gross sang Net VN 2026' : 'Danh sách Kỳ Bảng lương & Chi phí CTC',
    onExportExcel: () => exportCurrentTable(
      'xlsx',
      'Danh sách Kỳ Bảng lương & Chi phí CTC',
      ['Kỳ lương', 'Số NV', 'Tổng Gross', 'Tổng thực nhận (Net)', 'Tổng chi DN (CTC)', 'Ngày tạo', 'Trạng thái'],
      (rows || []).map(p => [p.period || '', p.lines || 0, Number(p.totalGross || 0), Number(p.total || 0), Number(p.totalEmployerCost || 0), fmtDate(p.createdAt), p.closed ? 'Đã chốt' : 'Đang mở']),
      'BangLuong'
    ),
    onExportPdf: () => exportCurrentTable(
      'pdf',
      'DANH SÁCH KỲ BẢNG LƯƠNG & TỔNG CHI CTC',
      ['Kỳ lương', 'Số NV', 'Tổng Gross', 'Thực nhận (Net)', 'Tổng chi CTC', 'Trạng thái'],
      (rows || []).map(p => [p.period || '', String(p.lines || 0), fmtMoney(p.totalGross || 0), fmtMoney(p.total || 0), fmtMoney(p.totalEmployerCost || 0), p.closed ? 'Đã chốt' : 'Đang mở'])
    )
  }, [tab, rows])

  return (
    <>
      <div className="toolbar">
        <div>
          <h1>Kỳ tính lương &amp; Giả lập Gross → Net VN 2024–2026</h1>
          <div className="muted">Tính pro-rata công chuẩn 26, OT miễn thuế vượt, hoa hồng, trần BHXH 46.8M, BHTN theo vùng I–IV, TNCN 7 bậc &amp; NSDLĐ 23.5%.</div>
        </div>
        <div className="sp" />
        {tab === 'runs' && (
          <>
            <input type="month" value={period} onChange={e => setPeriod(e.target.value)} style={{ maxWidth: 165 }} />
            <button type="button" className="btn sm" onClick={run}>Tính lương kỳ này</button>
          </>
        )}
      </div>

      <div className="hr-tabs">
        <button type="button" className={`hr-tab ${tab === 'runs' ? 'active' : ''}`} onClick={() => setTab('runs')}>Danh sách Kỳ bảng lương ({totalCount})</button>
        <button type="button" className={`hr-tab ${tab === 'sim' ? 'active' : ''}`} onClick={() => setTab('sim')}>Giả lập Gross → Net VN 2024–2026</button>
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      {tab === 'sim' ? (
        <PayrollSimulator onError={t => setMsg({ ok: false, text: t })} />
      ) : (
        <div className="card" style={{ padding: 0 }}>
          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>Kỳ lương</th><th className="right">Số NV</th><th className="right">Tổng Gross</th>
                  <th className="right">Tổng thực nhận (Net)</th><th className="right">Tổng chi DN (CTC)</th>
                  <th>Ngày tạo</th><th>Trạng thái</th><th></th>
                </tr>
              </thead>
              <tbody>
                {rows.map(p => (
                  <tr key={p.id} className="clickable" onClick={() => setOpenId(p.id)}>
                    <td className="mono"><b>{p.period}</b></td>
                    <td className="right tnum">{p.lines}</td>
                    <td className="right tnum">{fmtMoney(p.totalGross)}</td>
                    <td className="right tnum"><b>{fmtMoney(p.total)}</b></td>
                    <td className="right tnum" style={{ color: 'var(--brand)' }}><b>{fmtMoney(p.totalEmployerCost)}</b></td>
                    <td>{fmtDate(p.createdAt)}</td>
                    <td>{p.closed ? <Badge text="Đã chốt" css="success" /> : <Badge text="Đang mở" css="info" />}</td>
                    <td className="right"><span className="muted">Chi tiết →</span></td>
                  </tr>
                ))}
                {rows.length === 0 && <tr><td colSpan={8} className="muted center" style={{ padding: 24 }}>Chưa có kỳ bảng lương.</td></tr>}
              </tbody>
            </table>
          </div>
          <DataTablePager page={page} pageSize={pageSize} totalCount={totalCount} onPageChange={setPage}
            onPageSizeChange={ps => { setPageSize(ps); setPage(1) }} />
        </div>
      )}

      <PayrollDrawer id={openId} onClose={() => setOpenId(null)} onUpdated={(txt) => { setMsg({ ok: true, text: txt }); load(page, pageSize) }} />
    </>
  )
}

function PayrollDrawer({ id, onClose, onUpdated }) {
  const [p, setP] = useState(null)
  const [err, setErr] = useState('')
  const [reopenMode, setReopenMode] = useState(false)
  const [reason, setReason] = useState('')

  const load = () => { if (id) api.payroll(id).then(r => setP(r.data)).catch(e => setErr(e.message)) }
  useEffect(() => { setP(null); setErr(''); setReopenMode(false); setReason(''); load() }, [id])

  const closeRun = async () => {
    try { await api.closePayroll(id); load(); onUpdated('Đã chốt bảng lương.') }
    catch (e) { setErr(e.message) }
  }

  const reopenRun = async () => {
    try {
      const r = await api.reopenPayroll(id, reason)
      setReopenMode(false)
      setReason('')
      load()
      onUpdated(r.data.msg)
    } catch (e) { setErr(e.message) }
  }

  return (
    <DetailDrawer open={Boolean(id)} onClose={onClose}
      badge={p && <span className="detail-code-pill">PAYROLL {p.period}</span>}
      title={p ? `Bảng lương kỳ ${p.period}` : 'Đang tải…'}
      subtitle={p ? `${p.lines.length} NV · Net ${fmtMoney(p.total)} · CTC ${fmtMoney(p.totalEmployerCost)}` : ''}
      footer={p && (
        <>
          <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
            <button
              type="button"
              className="btn ghost sm"
              onClick={() => exportCurrentTable(
                'xlsx',
                `Bảng lương chi tiết kỳ ${p.period}`,
                ['Nhân viên', 'Công', 'Lương PR', 'OT', 'Hoa hồng', 'Phụ cấp', 'BH 10.5%', 'TNCN', 'Thực nhận', 'CTC (DN)'],
                (p.lines || []).map(l => [l.employeeName, `${l.paidDays}/${l.standardDays}`, Number(l.baseSalary || 0), Number(l.overtimePay || 0), Number(l.commissionAmount || 0), Number((l.mealAllowance || 0) + (l.taxableAllowances || 0)), Number(l.totalEmpIns || 0), Number(l.pitTax || 0), Number(l.net || 0), Number(l.totalEmployerCost || 0)]),
                `Luong_${p.period}`
              ).catch(e => setErr(e.message))}
            >
              Xuất Excel (.xlsx)
            </button>
            <button
              type="button"
              className="btn ghost sm"
              onClick={() => exportCurrentTable(
                'pdf',
                `CHI TIẾT BẢNG LƯƠNG KỲ ${p.period}`,
                ['Nhân viên', 'Công', 'Lương PR', 'OT', 'Hoa hồng', 'BH 10.5%', 'TNCN', 'Thực nhận', 'CTC'],
                (p.lines || []).map(l => [l.employeeName, `${l.paidDays}/${l.standardDays}`, fmtMoney(l.baseSalary), fmtMoney(l.overtimePay), fmtMoney(l.commissionAmount), fmtMoney(l.totalEmpIns), fmtMoney(l.pitTax), fmtMoney(l.net), fmtMoney(l.totalEmployerCost)])
              ).catch(e => setErr(e.message))}
            >
              In / Tải PDF
            </button>
            <a href={api.exportPayrollUrl(p.id)} className="btn ghost sm">Xuất CSV</a>
          </div>
          <div style={{ display: 'flex', gap: 8 }}>
            <button type="button" className="btn gray sm" onClick={onClose}>Đóng</button>
            {!p.closed ? (
              <button type="button" className="btn success sm" onClick={closeRun}>Chốt bảng lương</button>
            ) : (
              <button type="button" className="btn warn sm" onClick={() => setReopenMode(v => !v)}>Mở lại kỳ lương</button>
            )}
          </div>
        </>
      )}>
      {err && <Flash msg={{ ok: false, text: err }} onClose={() => setErr('')} />}
      {p && (
        <>
          <div className="detail-section" style={{ padding: '12px 14px' }}>
            <WorkflowStepper steps={['Khởi tạo kỳ', 'Tính VN 2024–2026', 'Đã chốt sổ']} currentIdx={p.closed ? 2 : 1} />
          </div>

          {reopenMode && (
            <div className="detail-section" style={{ padding: 14 }}>
              <Field label="Lý do mở lại kỳ bảng lương (>= 5 ký tự) *">
                <div style={{ display: 'flex', gap: 8 }}>
                  <input value={reason} onChange={e => setReason(e.target.value)} placeholder="VD: Bổ sung hoa hồng TMĐT hoặc điều chỉnh công..." />
                  <button type="button" className="btn warn sm" onClick={reopenRun}>Xác nhận mở</button>
                </div>
              </Field>
            </div>
          )}

          <div className="detail-section">
            <div className="detail-section-head"><span>Chi tiết phiếu lương ({p.lines.length})</span><Badge text={p.closed ? 'Đã chốt' : 'Đang mở'} css={p.closed ? 'success' : 'info'} /></div>
            <div className="table-wrap" style={{ border: 'none' }}>
              <table>
                <thead>
                  <tr>
                    <th>Nhân viên</th><th className="right">Công</th><th className="right">Lương PR</th>
                    <th className="right">OT</th><th className="right">Hoa hồng</th><th className="right">Phụ cấp</th>
                    <th className="right">BH 10.5%</th><th className="right">TNCN</th><th className="right">Thực nhận</th><th className="right">CTC (DN)</th>
                  </tr>
                </thead>
                <tbody>
                  {p.lines.map((l, i) => (
                    <tr key={i}>
                      <td><b>{l.employeeName}</b></td>
                      <td className="right tnum">{l.paidDays}/{l.standardDays}</td>
                      <td className="right tnum">{fmtMoney(l.baseSalary)}</td>
                      <td className="right tnum">{fmtMoney(l.overtimePay)}</td>
                      <td className="right tnum">{fmtMoney(l.commissionAmount)}</td>
                      <td className="right tnum">{fmtMoney((l.mealAllowance || 0) + (l.taxableAllowances || 0))}</td>
                      <td className="right tnum">{fmtMoney(l.totalEmpIns)}</td>
                      <td className="right tnum">{fmtMoney(l.pitTax)}</td>
                      <td className="right tnum"><b>{fmtMoney(l.net)}</b></td>
                      <td className="right tnum muted">{fmtMoney(l.totalEmployerCost)}</td>
                    </tr>
                  ))}
                </tbody>
                <tfoot>
                  <tr>
                    <td colSpan={8} className="right" style={{ fontWeight: 700 }}>TỔNG CHI THỰC NHẬN / TOTAL CTC</td>
                    <td className="right tnum" style={{ fontWeight: 800, color: 'var(--brand)' }}>{fmtMoney(p.total)}</td>
                    <td className="right tnum" style={{ fontWeight: 700 }}>{fmtMoney(p.totalEmployerCost)}</td>
                  </tr>
                </tfoot>
              </table>
            </div>
          </div>
        </>
      )}
    </DetailDrawer>
  )
}

function PayrollSimulator({ onError }) {
  const [f, setF] = useState({
    baseSalary: 28000000, insuranceSalary: 28000000, wageRegion: 1, dependentsCount: 1,
    standardDays: 26, unpaidDays: 0, otHours150: 4, otHours200: 0, otHours300: 0,
    commissionAmount: 3000000, mealAllowance: 730000, taxableAllowances: 1200000, otherDeduction: 0
  })
  const [res, setRes] = useState(null)

  const runSim = (payload) => {
    api.simulatePayroll({
      baseSalary: Number(payload.baseSalary || 0),
      insuranceSalary: Number(payload.insuranceSalary || 0),
      wageRegion: Number(payload.wageRegion || 1),
      dependentsCount: Number(payload.dependentsCount || 0),
      standardDays: Number(payload.standardDays || 26),
      unpaidDays: Number(payload.unpaidDays || 0),
      otHours150: Number(payload.otHours150 || 0),
      otHours200: Number(payload.otHours200 || 0),
      otHours300: Number(payload.otHours300 || 0),
      commissionAmount: Number(payload.commissionAmount || 0),
      mealAllowance: Number(payload.mealAllowance || 0),
      TaxableAllowances: Number(payload.taxableAllowances || 0),
      otherDeduction: Number(payload.otherDeduction || 0)
    }).then(r => setRes(r.data)).catch(e => onError(e.message))
  }

  useEffect(() => { runSim(f) }, [])

  const upd = (k, v) => {
    const next = { ...f, [k]: v }
    setF(next)
    runSim(next)
  }

  return (
    <div className="hr-sim-grid">
      <div className="card">
        <div className="card-header"><h2 className="card-title">Tham số Thu nhập &amp; Bảo hiểm</h2><span className="badge primary">Luật BHXH &amp; TNCN VN</span></div>
        <div className="form-grid">
          <Field label="Lương hợp đồng (VNĐ)"><input type="number" step="500000" value={f.baseSalary} onChange={e => upd('baseSalary', e.target.value)} /></Field>
          <Field label="Lương đóng BH (0 = theo HĐ)"><input type="number" step="500000" value={f.insuranceSalary} onChange={e => upd('insuranceSalary', e.target.value)} /></Field>
          <Field label="Vùng lương tối thiểu (BHTN)">
            <select value={f.wageRegion} onChange={e => upd('wageRegion', e.target.value)}>
              {WAGEREGIONS.map(r => <option key={r.value} value={r.value}>{r.label}</option>)}
            </select>
          </Field>
          <Field label="Số người phụ thuộc (4.4M/người)"><input type="number" min="0" max="15" value={f.dependentsCount} onChange={e => upd('dependentsCount', e.target.value)} /></Field>
          <Field label="Công chuẩn tháng"><input type="number" min="1" max="31" value={f.standardDays} onChange={e => upd('standardDays', e.target.value)} /></Field>
          <Field label="Ngày nghỉ KL / vắng (≥14d miễn BH)"><input type="number" min="0" max="31" step="0.5" value={f.unpaidDays} onChange={e => upd('unpaidDays', e.target.value)} /></Field>
          <Field label="Giờ OT ngày thường (150%)"><input type="number" min="0" step="0.5" value={f.otHours150} onChange={e => upd('otHours150', e.target.value)} /></Field>
          <Field label="Giờ OT cuối tuần (200%)"><input type="number" min="0" step="0.5" value={f.otHours200} onChange={e => upd('otHours200', e.target.value)} /></Field>
          <Field label="Giờ OT ngày lễ (300%)"><input type="number" min="0" step="0.5" value={f.otHours300} onChange={e => upd('otHours300', e.target.value)} /></Field>
          <Field label="Hoa hồng Sales / KTV"><input type="number" step="100000" value={f.commissionAmount} onChange={e => upd('commissionAmount', e.target.value)} /></Field>
          <Field label="Phụ cấp ăn ca (miễn thuế ≤730k)"><input type="number" step="50000" value={f.mealAllowance} onChange={e => upd('mealAllowance', e.target.value)} /></Field>
          <Field label="Phụ cấp chịu thuế (xăng, ĐT, TN)"><input type="number" step="100000" value={f.taxableAllowances} onChange={e => upd('taxableAllowances', e.target.value)} /></Field>
        </div>
      </div>

      {res && (
        <div className="card">
          <div className="card-header">
            <h2 className="card-title">Kết quả Giải trình Lương Chuẩn VN</h2>
            <Badge text={res.insEligible ? 'Đủ ĐK đóng BHXH' : 'Miễn đóng BH (≥14d KL)'} css={res.insEligible ? 'success' : 'warning'} />
          </div>
          <div className="detail-kv-grid" style={{ border: '1px solid var(--border)', borderRadius: 10, overflow: 'hidden', marginBottom: 14 }}>
            <div className="detail-kv"><div className="detail-kv-label">Tổng Gross Pay</div><div className="detail-kv-val tnum">{fmtMoney(res.grossPay)}</div></div>
            <div className="detail-kv"><div className="detail-kv-label">Thực nhận (Net Pay)</div><div className="detail-kv-val tnum" style={{ color: 'var(--brand)', fontSize: 17 }}>{fmtMoney(res.net)}</div></div>
            <div className="detail-kv"><div className="detail-kv-label">Lương Pro-rata ({res.paidDays}/{res.standardDays})</div><div className="detail-kv-val tnum">{fmtMoney(res.baseSalaryProRata)}</div></div>
            <div className="detail-kv"><div className="detail-kv-label">OT Pay (Miễn thuế {fmtMoney(res.exemptOtAmount)})</div><div className="detail-kv-val tnum">{fmtMoney(res.overtimePay)}</div></div>
            <div className="detail-kv"><div className="detail-kv-label">BHXH (8%) · trần 46.8M</div><div className="detail-kv-val tnum">-{fmtMoney(res.bhxhEmp)}</div></div>
            <div className="detail-kv"><div className="detail-kv-label">BHYT (1.5%) + BHTN (1%)</div><div className="detail-kv-val tnum">-{fmtMoney(res.bhytEmp + res.bhtnEmp)}</div></div>
            <div className="detail-kv"><div className="detail-kv-label">Giảm trừ gia cảnh</div><div className="detail-kv-val tnum">{fmtMoney(res.personalDeduction + res.dependentDeduction)}</div></div>
            <div className="detail-kv"><div className="detail-kv-label">Thu nhập tính thuế / TNCN</div><div className="detail-kv-val tnum">{fmtMoney(res.assessableIncome)} → <b style={{ color: 'var(--err)' }}>-{fmtMoney(res.pitTax)}</b></div></div>
            <div className="detail-kv full" style={{ background: 'var(--brand-soft)' }}>
              <div className="detail-kv-label">Chi phí Doanh nghiệp 23.5% (BHXH 17.5% + YT 3% + TN 1% + KPCĐ 2%)</div>
              <div className="detail-kv-val tnum">{fmtMoney(res.totalEmployerIns)} → <b>Total CTC: {fmtMoney(res.totalEmployerCost)}</b></div>
            </div>
          </div>

          <h3>Chi tiết Thuế TNCN Lũy tiến 7 bậc</h3>
          <div className="table-wrap">
            <table>
              <thead><tr><th>Bậc thuế</th><th className="right">Thuế suất</th><th className="right">Phần thu nhập</th><th className="right">Tiền thuế</th></tr></thead>
              <tbody>
                {(res.pitBrackets || []).map(b => (
                  <tr key={b.bracket} style={{ opacity: b.taxableSlice > 0 ? 1 : 0.48 }}>
                    <td>Bậc {b.bracket}: {b.rangeLabel}</td>
                    <td className="right tnum">{b.ratePct}%</td>
                    <td className="right tnum">{fmtMoney(b.taxableSlice)}</td>
                    <td className="right tnum"><b>{fmtMoney(b.taxAmount)}</b></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}
    </div>
  )
}

export function Commissions() {
  const [tab, setTab] = useState('records')
  const [rows, setRows] = useState([])
  const [policies, setPolicies] = useState([])
  const [emps, setEmps] = useState([])
  const [period, setPeriod] = useState('')
  const [modeFilter, setModeFilter] = useState('')
  const [statusFilter, setStatusFilter] = useState('')
  const [q, setQ] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [totalCount, setTotalCount] = useState(0)
  const [msg, setMsg] = useState(null)

  // Interactive Calculator State
  const [calc, setCalc] = useState({
    employeeId: '', period: vnPeriodIso(), mode: 0,
    grossOrHours: 380000000, returnsOrRate: 15000000, targetOrQuality: 300000000,
    comebacks: 0, adjustment: 0, note: ''
  })
  const [sim, setSim] = useState(null)

  const load = (p = page, ps = pageSize) => {
    api.commissions({ period, mode: modeFilter === '' ? null : modeFilter, status: statusFilter === '' ? null : statusFilter, q, page: p, pageSize: ps })
      .then(r => {
        const d = r.data
        if (d?.items) { setRows(d.items); setTotalCount(d.totalCount); setPage(d.page) }
        else { setRows(d || []); setTotalCount((d || []).length) }
      }).catch(e => setMsg({ ok: false, text: e.message }))
  }

  const runSim = (c) => {
    api.simulateCommission({
      mode: Number(c.mode),
      grossOrHours: Number(c.grossOrHours || 0),
      returnsOrRate: Number(c.returnsOrRate || 0),
      targetOrQuality: Number(c.targetOrQuality || 0),
      comebacks: Number(c.comebacks || 0),
      adjustment: Number(c.adjustment || 0)
    }).then(r => setSim(r.data)).catch(e => setMsg({ ok: false, text: e.message }))
  }

  useEffect(() => { load(page, pageSize) }, [period, modeFilter, statusFilter, page, pageSize])
  useEffect(() => {
    api.commissionPolicies().then(r => setPolicies(r.data || [])).catch(e => setMsg({ ok: false, text: e.message }))
    api.employees().then(r => {
      setEmps(r.data || [])
      if (r.data?.[0]) setCalc(c => ({ ...c, employeeId: r.data[0].id }))
    }).catch(e => setMsg({ ok: false, text: e.message }))
    runSim(calc)
  }, [])

  const updCalc = (k, v) => {
    const next = { ...calc, [k]: v }
    if (k === 'mode') {
      if (Number(v) === 0) {
        next.grossOrHours = 380000000; next.returnsOrRate = 15000000; next.targetOrQuality = 300000000; next.comebacks = 0
      } else {
        next.grossOrHours = 160; next.returnsOrRate = 120000; next.targetOrQuality = 1.10; next.comebacks = 0
      }
    }
    setCalc(next)
    runSim(next)
  }

  const saveRecord = async () => {
    try {
      const r = await api.createCommission({
        employeeId: Number(calc.employeeId), period: calc.period, mode: Number(calc.mode),
        grossOrHours: Number(calc.grossOrHours || 0), returnsOrRate: Number(calc.returnsOrRate || 0),
        targetOrQuality: Number(calc.targetOrQuality || 0), comebacks: Number(calc.comebacks || 0),
        adjustment: Number(calc.adjustment || 0), note: calc.note
      })
      setMsg({ ok: true, text: `${r.data.msg} (${fmtMoney(r.data.finalAmount)})` })
      setTab('records')
      load(1, pageSize)
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const approveComm = async (id, ok) => {
    try { const r = await api.approveCommission(id, { approve: ok }); setMsg({ ok: true, text: r.data.msg }); load(page, pageSize) }
    catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const deleteComm = async (id) => {
    try { const r = await api.deleteCommission(id); setMsg({ ok: true, text: r.data.msg }); load(page, pageSize) }
    catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  useVinaPageExport({
    screenKey: `hr-commissions-${tab}`,
    title: tab === 'policies'
      ? 'Chính sách Hoa hồng Bậc thang Sales & KTV'
      : 'Bảng kê Hoa hồng Sales & Kỹ thuật viên',
    onExportExcel: () => {
      if (tab === 'policies') {
        return exportCurrentTable(
          'xlsx',
          'Chính sách Hoa hồng Bậc thang Sales & KTV',
          ['Mã CS', 'Tên chính sách', 'Mô hình', 'Ngưỡng B1 / Giá giờ', 'Ngưỡng B2 / HS CL', 'Ngưỡng B3 / Phạt'],
          (policies || []).map(p => [p.code || '', p.name || '', p.mode === 0 ? 'Sales / TMĐT' : 'KTV Xưởng', p.mode === 0 ? `>=${p.tier1ThresholdPct}% -> ${p.tier1RatePct}%` : `${fmtMoney(p.defaultSkillHourlyRate)}/h`, p.mode === 0 ? `>=${p.tier2ThresholdPct}% -> ${p.tier2RatePct}%` : `x${p.qualityBonusMultiplier}`, p.mode === 0 ? `>=${p.tier3ThresholdPct}% -> ${p.tier3RatePct}%` : `-${fmtMoney(p.comebackPenaltyPerRo)}/ca`]),
          'ChinhSachHoaHong'
        )
      }
      return exportCurrentTable(
        'xlsx',
        'Bảng kê Hoa hồng Sales & KTV',
        ['Kỳ', 'Mã NV', 'Nhân viên', 'Phòng ban', 'Mô hình', 'Doanh số thuần / Giờ', 'Đạt Target / HS', 'Hoa hồng thực chi', 'Trạng thái'],
        (rows || []).map(c => [c.period || '', c.employeeCode || '', c.employee || '', c.dept || '', c.modeName || '', c.mode === 0 ? Number(c.netRevenue || 0) : `${c.standardBillableHours}h`, c.mode === 0 ? `${c.attainmentPct}% (${c.appliedRatePct}%)` : `x${c.qualityMultiplier}`, Number(c.finalAmount || 0), c.statusText || '']),
        'HoaHong'
      )
    },
    onExportPdf: () => {
      if (tab === 'policies') {
        return exportCurrentTable(
          'pdf',
          'CHÍNH SÁCH HOA HỒNG BẬC THANG SALES & KTV',
          ['Mã CS', 'Tên chính sách', 'Mô hình', 'Bậc 1 / Đơn giá', 'Bậc 2 / HS CL', 'Bậc 3 / Phạt'],
          (policies || []).map(p => [p.code || '', p.name || '', p.mode === 0 ? 'Sales' : 'KTV', p.mode === 0 ? `>=${p.tier1ThresholdPct}% -> ${p.tier1RatePct}%` : `${fmtMoney(p.defaultSkillHourlyRate)}/h`, p.mode === 0 ? `>=${p.tier2ThresholdPct}% -> ${p.tier2RatePct}%` : `x${p.qualityBonusMultiplier}`, p.mode === 0 ? `>=${p.tier3ThresholdPct}% -> ${p.tier3RatePct}%` : `-${fmtMoney(p.comebackPenaltyPerRo)}/ca`])
        )
      }
      return exportCurrentTable(
        'pdf',
        'BẢNG KÊ HOA HỒNG SALES & KỸ THUẬT VIÊN',
        ['Kỳ', 'Nhân viên', 'Mô hình', 'Cơ sở tính', 'Target / HS', 'Hoa hồng', 'Trạng thái'],
        (rows || []).map(c => [c.period || '', `${c.employee || ''} (${c.employeeCode || ''})`, c.modeName || '', c.mode === 0 ? fmtMoney(c.netRevenue) : `${c.standardBillableHours}h`, c.mode === 0 ? `${c.attainmentPct}% (${c.appliedRatePct}%)` : `x${c.qualityMultiplier}`, fmtMoney(c.finalAmount), c.statusText || ''])
      )
    }
  }, [tab, rows, policies])

  return (
    <>
      <div className="toolbar">
        <div>
          <h1>Hoa hồng Kinh doanh (Sales) &amp; Hiệu suất Kỹ thuật viên (KTV)</h1>
          <div className="muted">Tính doanh số thuần sau hoàn COD theo bậc thang lũy tiến &amp; lương sản phẩm giờ công KTV; duyệt để đưa vào Bảng lương.</div>
        </div>
        <div className="sp" />
      </div>

      <div className="hr-tabs">
        <button type="button" className={`hr-tab ${tab === 'records' ? 'active' : ''}`} onClick={() => setTab('records')}>Bảng kê Hoa hồng ({totalCount})</button>
        <button type="button" className={`hr-tab ${tab === 'calc' ? 'active' : ''}`} onClick={() => setTab('calc')}>Máy tính Hoa hồng Sales &amp; KTV</button>
        <button type="button" className={`hr-tab ${tab === 'policies' ? 'active' : ''}`} onClick={() => setTab('policies')}>Chính sách Bậc thang ({policies.length})</button>
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      {tab === 'calc' && (
        <div className="hr-sim-grid">
          <div className="card">
            <div className="card-header"><h2 className="card-title">Công cụ Tính Hoa hồng Tương tác</h2><span className="badge primary">{Number(calc.mode) === 0 ? 'Sales / TMĐT' : 'KTV Xưởng DV'}</span></div>
            <div className="form-grid">
              <Field label="Mô hình tính">
                <select value={calc.mode} onChange={e => updCalc('mode', e.target.value)}>
                  {COMMMODES.map((m, i) => <option key={i} value={i}>{m}</option>)}
                </select>
              </Field>
              <Field label="Nhân viên">
                <select value={calc.employeeId} onChange={e => updCalc('employeeId', e.target.value)}>
                  {emps.map(e => <option key={e.id} value={e.id}>{e.code} · {e.fullName}</option>)}
                </select>
              </Field>
              <Field label="Kỳ lương áp dụng"><input type="month" value={calc.period} onChange={e => updCalc('period', e.target.value)} /></Field>
              {Number(calc.mode) === 0 ? (
                <>
                  <Field label="Tổng doanh số giao (Gross)"><input type="number" step="1000000" value={calc.grossOrHours} onChange={e => updCalc('grossOrHours', e.target.value)} /></Field>
                  <Field label="Hoàn COD / Hủy đơn"><input type="number" step="500000" value={calc.returnsOrRate} onChange={e => updCalc('returnsOrRate', e.target.value)} /></Field>
                  <Field label="Chỉ tiêu Target tháng"><input type="number" step="1000000" value={calc.targetOrQuality} onChange={e => updCalc('targetOrQuality', e.target.value)} /></Field>
                </>
              ) : (
                <>
                  <Field label="Giờ công định mức (Billable Hours)"><input type="number" step="1" value={calc.grossOrHours} onChange={e => updCalc('grossOrHours', e.target.value)} /></Field>
                  <Field label="Đơn giá giờ bậc thợ (VNĐ/h)"><input type="number" step="5000" value={calc.returnsOrRate} onChange={e => updCalc('returnsOrRate', e.target.value)} /></Field>
                  <Field label="Hệ số chất lượng (VD 1.10)"><input type="number" step="0.05" value={calc.targetOrQuality} onChange={e => updCalc('targetOrQuality', e.target.value)} /></Field>
                  <Field label="Số ca lỗi quay lại (Comeback)"><input type="number" min="0" value={calc.comebacks} onChange={e => updCalc('comebacks', e.target.value)} /></Field>
                </>
              )}
              <Field label="Điều chỉnh cộng/trừ"><input type="number" step="100000" value={calc.adjustment} onChange={e => updCalc('adjustment', e.target.value)} /></Field>
              <Field label="Ghi chú"><input value={calc.note} onChange={e => setCalc({ ...calc, note: e.target.value })} placeholder="VD: Doanh số sàn Q4..." /></Field>
            </div>
            <div style={{ marginTop: 14, display: 'flex', justifyContent: 'flex-end' }}>
              <button type="button" className="btn" onClick={saveRecord}>Lưu phiếu hoa hồng vào kỳ {calc.period}</button>
            </div>
          </div>

          {sim && (
            <div className="card">
              <div className="card-header"><h2 className="card-title">Diễn giải Kết quả Hoa hồng</h2><span className="tnum" style={{ fontSize: 18, fontWeight: 800, color: 'var(--brand)' }}>{fmtMoney(sim.finalAmount)}</span></div>
              <div className="detail-kv-grid" style={{ border: '1px solid var(--border)', borderRadius: 10, overflow: 'hidden', marginBottom: 14 }}>
                <div className="detail-kv"><div className="detail-kv-label">{Number(calc.mode) === 0 ? 'Doanh số thuần (Net Revenue)' : 'Doanh thu giờ công'}</div><div className="detail-kv-val tnum">{fmtMoney(sim.netRevenue)}</div></div>
                <div className="detail-kv"><div className="detail-kv-label">{Number(calc.mode) === 0 ? '% Đạt Target / Tỷ lệ HH hiệu dụng' : 'Hệ số chất lượng / Phạt quay lại'}</div><div className="detail-kv-val tnum">{sim.attainmentPct}% · {sim.appliedRatePct}{Number(calc.mode) === 0 ? '%' : 'x'}</div></div>
              </div>
              <div className="table-wrap">
                <table>
                  <thead><tr><th>Bậc / Thành phần</th><th className="right">Cơ sở</th><th className="right">Mức áp</th><th className="right">Thành tiền</th></tr></thead>
                  <tbody>
                    {(sim.slabs || []).map((s, idx) => (
                      <tr key={idx}>
                        <td>{s.label}</td>
                        <td className="right tnum">{fmtMoney(s.revenueSlice)}</td>
                        <td className="right tnum">{s.ratePct}%</td>
                        <td className="right tnum"><b>{fmtMoney(s.amount)}</b></td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>
          )}
        </div>
      )}

      {tab === 'policies' && (
        <div className="card" style={{ padding: 0 }}>
          <div className="table-wrap">
            <table>
              <thead><tr><th>Mã</th><th>Tên chính sách</th><th>Mô hình</th><th>Bậc 1 / Đơn giá KTV</th><th>Bậc 2 / Hệ số CL</th><th>Bậc 3 / Phạt BH</th></tr></thead>
              <tbody>
                {policies.map(p => (
                  <tr key={p.id}>
                    <td className="mono"><b>{p.code}</b></td><td><b>{p.name}</b></td>
                    <td><Badge text={p.mode === 0 ? 'Sales / TMĐT' : 'KTV Xưởng'} css={p.mode === 0 ? 'primary' : 'info'} /></td>
                    <td className="tnum">{p.mode === 0 ? `≥${p.tier1ThresholdPct}% → ${p.tier1RatePct}%` : `${fmtMoney(p.defaultSkillHourlyRate)}/h`}</td>
                    <td className="tnum">{p.mode === 0 ? `≥${p.tier2ThresholdPct}% → ${p.tier2RatePct}%` : `×${p.qualityBonusMultiplier}`}</td>
                    <td className="tnum">{p.mode === 0 ? `≥${p.tier3ThresholdPct}% → ${p.tier3RatePct}%` : `-${fmtMoney(p.comebackPenaltyPerRo)}/ca`}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {tab === 'records' && (
        <>
          <div className="toolbar">
            <input style={{ maxWidth: 180 }} placeholder="Tìm NV / mã…" value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && load(1, pageSize)} />
            <input type="month" style={{ maxWidth: 150 }} value={period} onChange={e => { setPeriod(e.target.value); setPage(1) }} />
            <select style={{ maxWidth: 150 }} value={modeFilter} onChange={e => { setModeFilter(e.target.value); setPage(1) }}>
              <option value="">— Mô hình —</option>
              {COMMMODES.map((m, i) => <option key={i} value={i}>{m}</option>)}
            </select>
            <select style={{ maxWidth: 150 }} value={statusFilter} onChange={e => { setStatusFilter(e.target.value); setPage(1) }}>
              <option value="">— Trạng thái —</option>
              {COMMSTATUS.map((s, i) => <option key={i} value={i}>{s}</option>)}
            </select>
            <div className="sp" />
            <button type="button" className="btn sm" onClick={() => setTab('calc')}>+ Tính hoa hồng mới</button>
          </div>
          <div className="card" style={{ padding: 0 }}>
            <div className="table-wrap">
              <table>
                <thead>
                  <tr>
                    <th>Kỳ</th><th>Nhân viên</th><th>Mô hình</th><th className="right">Doanh số thuần / Giờ chuẩn</th>
                    <th className="right">Target / HS</th><th className="right">Hoa hồng thực chi</th><th>Trạng thái</th><th className="right">Thao tác</th>
                  </tr>
                </thead>
                <tbody>
                  {rows.map(c => (
                    <tr key={c.id}>
                      <td className="mono">{c.period}</td>
                      <td><b>{c.employee}</b><div className="muted mono">{c.employeeCode} · {c.dept}</div></td>
                      <td><Badge text={c.modeName} css={c.mode === 0 ? 'primary' : 'info'} /></td>
                      <td className="right tnum">
                        {c.mode === 0 ? `${fmtMoney(c.netRevenue)}` : `${c.standardBillableHours}h × ${fmtMoney(c.skillHourlyRate)}`}
                        {c.mode === 0 && c.codReturns > 0 && <div className="muted">Hoàn: {fmtMoney(c.codReturns)}</div>}
                      </td>
                      <td className="right tnum">
                        {c.mode === 0 ? `${c.attainmentPct}% (${c.appliedRatePct}%)` : `×${c.qualityMultiplier}${c.comebackCount > 0 ? ` (-${c.comebackCount} ca)` : ''}`}
                      </td>
                      <td className="right tnum"><b style={{ color: 'var(--brand)' }}>{fmtMoney(c.finalAmount)}</b></td>
                      <td><Badge text={c.statusText} css={c.statusCss} /></td>
                      <td className="right">
                        {c.status <= 1 ? (
                          <div style={{ display: 'inline-flex', gap: 5 }}>
                            <button type="button" className="btn xs success" onClick={() => approveComm(c.id, true)}>Duyệt</button>
                            <button type="button" className="btn xs gray" onClick={() => approveComm(c.id, false)}>Từ chối</button>
                            <button type="button" className="btn xs danger" onClick={() => deleteComm(c.id)}>Xóa</button>
                          </div>
                        ) : <span className="muted">{c.approvedBy || 'Đã khóa'}</span>}
                      </td>
                    </tr>
                  ))}
                  {rows.length === 0 && <tr><td colSpan={8} className="muted center" style={{ padding: 24 }}>Chưa có dữ liệu hoa hồng.</td></tr>}
                </tbody>
              </table>
            </div>
            <DataTablePager page={page} pageSize={pageSize} totalCount={totalCount} onPageChange={setPage}
              onPageSizeChange={ps => { setPageSize(ps); setPage(1) }} />
          </div>
        </>
      )}
    </>
  )
}
