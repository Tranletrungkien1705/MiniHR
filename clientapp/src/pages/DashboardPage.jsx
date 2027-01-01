// Overview of people and pay: the office building (scene/office.js) stays on the left, today's work scrolls on the right.
import React, { useCallback, useEffect, useMemo, useState } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { api, downloadExport, fmtDate, fmtMoney, vnPeriodIso } from '../api'
import { Flash } from '../components/EnterprisePrimitives'
import { HrPending } from '../components/hrMotion.jsx'
import { useSuiteMotionPolicy } from '../components/suiteMotion.jsx'
import { LeaveDrawer } from './TimeAndLeave'
import { VinaWorkflowMap, useVinaPageExport } from '../vinacore-ui/index.js'
import { VinaScene } from '../scene/VinaScene.jsx'

const num = (n) => Number(n || 0).toLocaleString('vi-VN')
const month = (p) => { const [y, m] = String(p).split('-'); return `Tháng ${Number(m)}/${y}` }
const list = (r) => (Array.isArray(r?.data) ? r.data : r?.data?.items || [])

/** One block loads by itself: undefined = loading, null = failed. */
function useBlock(get) {
  const [data, setData] = useState()
  const load = useCallback(() => get().then((r) => setData(r)).catch(() => setData((old) => old ?? null)), []) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { load() }, [load])
  return [data, load]
}
const Wait = ({ label, scene }) => <HrPending compact label={label} scene={scene} />
const Fail = ({ again }) => <p className="of-fail" role="alert">Không tải được. <button type="button" className="of-link" style={{ border: 0, background: 'none', padding: 0, cursor: 'pointer' }} onClick={again}>Thử lại</button></p>

export default function DashboardPage() {
  const navigate = useNavigate()
  const officeMotion = Boolean(useSuiteMotionPolicy() & 2)
  const period = vnPeriodIso()
  const [d, loadDash] = useBlock(() => api.dashboard().then((r) => r.data))
  const [depts, loadDepts] = useBlock(() => api.departments().then(list))
  const [leaves, loadLeaves] = useBlock(() => api.leaves(0).then(list))
  const [att, loadAtt] = useBlock(() => api.attSummary(period).then((r) => r.data))
  const [pays, loadPays] = useBlock(() => api.payrolls().then(list))
  const [cands] = useBlock(() => api.candidates().then(list))
  const [open, setOpen] = useState(null)
  const [msg, setMsg] = useState(null)

  useVinaPageExport(useMemo(() => ({
    screenKey: 'hr-dashboard',
    title: 'Tổng quan nhân sự',
    onExportExcel: () => downloadExport(api.exportExcelUrl(), 'MiniHR-TongQuan.xlsx'),
    onExportPdf: () => downloadExport(api.exportPdfUrl(), 'MiniHR-TongQuan.pdf')
  }), []), [])

  const floors = useMemo(() => {
    const all = (d?.byDept || []).map((x) => ({ label: x.dept, value: x.count, id: depts?.find((p) => p.code === x.code)?.id }))
    if (all.length <= 6) return all
    return [...all.slice(0, 5), { label: `${all.length - 5} phòng khác`, value: all.slice(5).reduce((s, x) => s + x.value, 0) }]
  }, [d, depts])
  const items = useMemo(() => floors.map((x) => ({ label: x.label, note: `${num(x.value)} người` })), [floors])
  const pickFloor = (i) => floors[i] && navigate(floors[i].id ? `/employees?dept=${floors[i].id}` : '/employees')

  const approve = async (id, ok, level = null) => {
    try {
      const r = await api.approve(id, { approve: ok, level })
      setMsg({ ok: true, text: r.data.msg }); setOpen(null); loadLeaves(); loadDash()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const day = att && [
    { label: 'Đúng giờ', n: att.present, c: '#2971c6' },
    { label: 'Đi muộn', n: att.late, c: '#e0a13a' },
    { label: 'Vắng', n: att.absent, c: '#c9443c' }
  ]
  const months = (pays || []).slice().sort((a, b) => a.period.localeCompare(b.period)).slice(-6)
  const top = Math.max(1, ...months.map((p) => Number(p.total)))
  const waiting = (d?.pendingLeaves || 0) + (d?.pendingOvertimes || 0)
  const n = (v) => (v === undefined || v === null ? undefined : v)
  const steps = [
    { id: 'b1', stepNo: 1, phase: 'input', title: 'Tuyển dụng và hồ sơ', role: 'HR', count: n(cands?.length), countLabel: 'ứng viên', status: 'ok', to: '/recruitment' },
    { id: 'b2', stepNo: 2, phase: 'input', title: 'Phân ca, chấm công', role: 'HR', count: n(att?.present), countLabel: 'lượt đúng giờ', status: 'ok', to: '/attendance' },
    { id: 'b3', stepNo: 3, phase: 'process', title: 'Đăng ký làm thêm', role: 'Nhân viên', count: n(d?.pendingOvertimes), countLabel: 'chờ duyệt', status: d?.pendingOvertimes ? 'warn' : 'ok', to: '/overtimes' },
    { id: 'b4', stepNo: 4, phase: 'approve', title: 'Duyệt nghỉ phép', role: 'Trưởng bộ phận', count: n(d?.pendingLeaves), countLabel: 'chờ duyệt', status: d?.pendingLeaves ? 'warn' : 'ok', to: '/leaves' },
    { id: 'b5', stepNo: 5, phase: 'finance', title: 'Tính lương', role: 'C&B', count: n(pays?.length), countLabel: 'kỳ lương', status: 'ok', to: '/payrolls' },
    { id: 'b6', stepNo: 6, phase: 'approve', title: 'Khóa bảng lương', role: 'Giám đốc', count: n(pays?.filter((p) => !p.closed).length), countLabel: 'kỳ chưa chốt', status: pays?.some((p) => !p.closed) ? 'warn' : 'ok', to: '/hr-compliance' },
    { id: 'b7', stepNo: 7, phase: 'done', title: 'Báo cáo bảo hiểm, thuế', role: 'Kế toán', count: n(d?.headcount), countLabel: 'lao động', status: 'ok', to: '/reports/bhxh-pit' }
  ]

  return (
    <div className="of" data-dash="cot-dung">
      <div className="of-main">
        <Flash msg={msg} onClose={() => setMsg(null)} />
        <section className="of-hero">
          {d ? <><h1><strong>{num(d.headcount)}</strong>người đang làm việc</h1><p>{d.onLeave ? `${num(d.onLeave)} người nghỉ phép.` : 'Không ai nghỉ phép.'} {waiting ? <Link to={d.pendingLeaves ? '/leaves' : '/overtimes'}>{num(waiting)} đơn đang chờ duyệt</Link> : 'Không còn đơn nào chờ duyệt.'}</p></>
            : d === null ? <><h1>Người đang làm việc</h1><Fail again={loadDash} /></>  : <Wait label="Đang tải tổng quan nhân sự…" scene="roster" />}
        </section>

        <section>
          <div className="of-top"><h2>Đơn nghỉ chờ bạn</h2><Link className="of-link" data-suite-action to="/leaves">Tất cả đơn</Link></div>
          {leaves === undefined ? <Wait label="Đang tải đơn nghỉ chờ duyệt…" scene="roster" /> : leaves === null ? <Fail again={loadLeaves} /> : leaves.length === 0 ? <p className="of-note">Không có đơn nào chờ duyệt.</p> : (
            <ul className="of-ask">
              {leaves.slice(0, 5).map((l) => (
                <li key={l.id}><button type="button" onClick={() => setOpen(l)}><strong>{l.employee}</strong><span>{num(l.days)} ngày</span><span>{l.type}</span><span>{fmtDate(l.fromDate)} – {fmtDate(l.toDate)}</span></button></li>
              ))}
            </ul>
          )}
        </section>

        <section>
          <div className="of-top"><h2>Chấm công {month(period).toLowerCase()}</h2><Link className="of-link" data-suite-action to="/attendance">Bảng công</Link></div>
          {day === undefined ? <Wait label="Đang tải bảng chấm công…" scene="ledger" /> : day === null ? <Fail again={loadAtt} /> : !day.some((x) => x.n) ? <p className="of-note">Chưa có lượt chấm công nào.</p> : (
            <>
              <div className="of-day" aria-hidden="true">{day.map((x) => x.n > 0 && <i key={x.label} style={{ flexGrow: x.n, flexBasis: 0, background: x.c }} title={`${x.label}: ${num(x.n)}`} />)}</div>
              <dl className="of-keys">{day.map((x) => <div key={x.label} style={{ '--c': x.c }}><dt>{x.label}</dt><dd>{num(x.n)}</dd></div>)}</dl>
            </>
          )}
        </section>

        <section>
          <div className="of-top"><h2>Lương thực nhận</h2><Link className="of-link" data-suite-action to="/payrolls">Bảng lương</Link></div>
          {pays === undefined ? <Wait label="Đang tải kỳ bảng lương…" scene="ledger" /> : pays === null ? <Fail again={loadPays} /> : months.length === 0 ? <p className="of-note">Chưa tính kỳ lương nào.</p> : (
            <ul className="of-pay">
              {months.map((p) => (
                <li key={p.id}><Link to={`/payrolls/${p.id}`} title={fmtMoney(p.total)}><b>{(Number(p.total) / 1e6).toLocaleString('vi-VN', { maximumFractionDigits: 1 })} triệu</b><span><i style={{ height: `${Math.round((Number(p.total) / top) * 100)}%` }} /></span><small>{month(p.period).replace('Tháng ', 'T')}</small></Link></li>
              ))}
            </ul>
          )}
        </section>
      </div>

      <div className={'of-tower' + (officeMotion ? '' : ' is-static')}>
        {officeMotion ? (
          <VinaScene load={() => import('../scene/office.js')} data={floors} items={items} onPick={pickFloor} label="Tòa nhà, mỗi tầng một phòng ban" />
        ) : (
          <section className="of-office-static" aria-label="Cơ cấu phòng ban">
            <div className="of-office-heading">
              <svg viewBox="0 0 48 48" aria-hidden="true" focusable="false"><path d="M8 41V14l16-7 16 7v27M16 41V19M24 41V16M32 41V19M3 41h42" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round"/></svg>
              <div><h2>Cơ cấu phòng ban</h2><p>Danh sách phòng ban</p></div>
            </div>
            {d === undefined ? <p className="of-office-note">Đang tải cơ cấu phòng ban…</p> : d === null ? <p className="of-office-note">Không tải được cơ cấu phòng ban.</p> : floors.length > 0 && (
              <ul className="of-roster">
                {floors.map((floor, i) => <li key={floor.label + ':' + i}><button type="button" data-suite-action onClick={() => pickFloor(i)}><span>{floor.label}</span><strong>{items[i].note}</strong></button></li>)}
              </ul>
            )}
          </section>
        )}
        {d && !floors.length && <p className="of-none">Tòa nhà chưa có ai</p>}
      </div>

      <div className="of-flow"><VinaWorkflowMap title="Quy trình nhân sự" steps={steps} activeStepId={waiting ? 'b4' : 'b5'} onSelectStep={(s) => s?.to && navigate(s.to)} defaultCollapsed /></div>
      <LeaveDrawer item={open} onClose={() => setOpen(null)} onApprove={approve} />
    </div>
  )
}
