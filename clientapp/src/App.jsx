import React, { useEffect, useMemo, useState } from 'react'
import { Routes, Route, NavLink, Outlet, useLocation, useNavigate } from 'react-router-dom'
import { api, fmtMoney, fmtDate, LEAVETYPES, LSTATUS, EMPSTATUS } from './api'
import { CommandPalette, DetailDrawer, EnterpriseBarChart, EnterpriseDonutChart, Icon, WorkflowStepper } from './components/EnterprisePrimitives'

const MODULES = [
  {
    id: 'overview', label: 'Tổng quan', icon: 'dashboard',
    items: [{ to: '/', label: 'Bảng điều khiển HR', tag: 'KPI', icon: 'dashboard', end: true }]
  },
  {
    id: 'org', label: 'Nhân sự & Tổ chức', icon: 'users',
    items: [
      { to: '/employees', label: 'Hồ sơ Nhân viên', tag: 'Staff', icon: 'users' },
      { to: '/departments', label: 'Phòng ban & Bộ phận', tag: 'Depts', icon: 'building' }
    ]
  },
  {
    id: 'time', label: 'Chấm công & Nghỉ phép', icon: 'clock',
    items: [
      { to: '/attendance', label: 'Chấm công hàng ngày', tag: 'Timesheet', icon: 'clock' },
      { to: '/leaves', label: 'Đơn xin nghỉ phép', tag: 'Leave', icon: 'calendar' }
    ]
  },
  {
    id: 'payroll', label: 'Bảng lương & Chi trả', icon: 'finance',
    items: [{ to: '/payrolls', label: 'Kỳ tính lương', tag: 'Payroll', icon: 'finance' }]
  }
]

function matchItem(it, pathname) {
  return it.end ? pathname === it.to : pathname === it.to || pathname.startsWith(it.to + '/')
}

function Badge({ text, css }) { return <span className={`badge ${css || 'secondary'}`}>{text}</span> }
function Flash({ msg, onClose }) {
  if (!msg) return null
  return <div className={`flash ${msg.ok ? 'ok' : 'err'}`}><span>{msg.text}</span>{onClose && <button type="button" className="btn xs gray" onClick={onClose}>×</button>}</div>
}
function Modal({ title, onClose, wide, children, footer }) {
  return (
    <div className="modal-bg" onClick={onClose}>
      <div className="modal" style={wide ? { maxWidth: 740 } : undefined} onClick={e => e.stopPropagation()}>
        <div className="modal-head"><h2>{title}</h2><button type="button" className="btn gray xs" onClick={onClose}>Đóng</button></div>
        <div className="modal-body">{children}</div>
        {footer && <div className="modal-foot">{footer}</div>}
      </div>
    </div>
  )
}
function Field({ label, children }) { return <div><label>{label}</label>{children}</div> }

function ShellLayout() {
  const [navFilter, setNavFilter] = useState('')
  const [collapsed, setCollapsed] = useState(false)
  const [cmdOpen, setCmdOpen] = useState(false)
  const [orgName, setOrgName] = useState('VinaCore HR')
  const loc = useLocation()
  const navigate = useNavigate()

  const flatItems = useMemo(() => MODULES.flatMap(m => m.items.map(it => ({ ...it, group: m.label, path: it.to }))), [])
  const activeMod = useMemo(() => MODULES.find(m => m.items.some(it => matchItem(it, loc.pathname))) || MODULES[0], [loc.pathname])
  const activeItem = useMemo(() => flatItems.find(it => matchItem(it, loc.pathname)) || activeMod.items[0], [flatItems, activeMod, loc.pathname])
  const visibleSubs = useMemo(() => {
    const q = navFilter.trim().toLowerCase()
    return q ? activeMod.items.filter(it => `${it.label} ${it.tag}`.toLowerCase().includes(q)) : activeMod.items
  }, [activeMod, navFilter])

  useEffect(() => {
    api.orgs().then(r => {
      const cur = (r.data?.items || []).find(x => x.current)
      if (cur?.name) setOrgName(cur.name)
    }).catch(() => {})
  }, [])

  useEffect(() => {
    const h = (e) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') { e.preventDefault(); setCmdOpen(v => !v) }
      else if (e.key === 'Escape') setCmdOpen(false)
    }
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [])

  return (
    <div className="ecore-shell">
      <header className="ecore-topbar">
        <NavLink to="/" className="ecore-brand">
          <div className="ecore-brand-mark">MH</div>
          <div>
            <div className="ecore-brand-name">MiniHR</div>
            <div className="ecore-brand-sub">Human Resources & Payroll</div>
          </div>
        </NavLink>
        <nav className="ecore-top-tabs" aria-label="Phân hệ chính">
          {MODULES.map(m => (
            <button key={m.id} type="button" className={`ecore-top-tab ${m.id === activeMod.id ? 'active' : ''}`}
              onClick={() => { setNavFilter(''); if (!m.items.some(i => matchItem(i, loc.pathname))) navigate(m.items[0].to) }}>
              <Icon name={m.icon} size={15} /><span>{m.label}</span>
            </button>
          ))}
        </nav>
        <div className="ecore-top-right">
          <button type="button" className="ecore-top-btn" onClick={() => setCmdOpen(true)}>
            <Icon name="search" size={14} /><span>Tìm nhanh</span><span className="ecore-kbd">Ctrl+K</span>
          </button>
          <a href="https://minisso.onrender.com/portal" target="_blank" rel="noreferrer" className="ecore-top-btn">
            <span>Portal</span><Icon name="external" size={13} />
          </a>
        </div>
      </header>

      <div className="ecore-body">
        <aside className={`ecore-sidebar ${collapsed ? 'collapsed' : ''}`}>
          <div className="ecore-sidebar-head">
            <span className="ecore-sidebar-title">{activeMod.label}</span>
            <button type="button" className="ecore-collapse-btn" onClick={() => setCollapsed(v => !v)} aria-label="Thu gọn menu">
              <Icon name={collapsed ? 'chevron-right' : 'chevron-left'} size={15} />
            </button>
          </div>
          <div className="ecore-sidebar-search">
            <input value={navFilter} onChange={e => setNavFilter(e.target.value)} placeholder={`Lọc trong ${activeMod.label}…`} />
          </div>
          <nav className="ecore-subnav">
            {visibleSubs.map(it => (
              <NavLink key={it.to} to={it.to} end={it.end} className={({ isActive }) => `ecore-sublink ${isActive ? 'active' : ''}`}>
                <Icon name={it.icon} size={15} /><span>{it.label}</span>
                {it.tag && <span className="ecore-sub-badge">{it.tag}</span>}
              </NavLink>
            ))}
          </nav>
          <div className="ecore-sidebar-foot">
            <span>MiniHR v2.0</span><span className="mono" style={{ fontSize: 10.5, color: 'var(--brand)' }}>Enterprise</span>
          </div>
        </aside>

        <div className="ecore-main">
          <div className="ecore-subbar">
            <div className="breadcrumb">
              <span>MiniHR</span><span>›</span><span>{activeMod.label}</span><span>›</span><strong>{activeItem?.label}</strong>
            </div>
            <div className="subbar-right">
              <div className="topbar-pill"><span className="muted">Đơn vị:</span><b>{orgName}</b></div>
              <a href={api.exportExcelUrl()} className="btn xs ghost">Xuất Excel (.xlsx)</a>
              <a href={api.exportPdfUrl()} target="_blank" rel="noreferrer" className="btn xs ghost">In / Tải PDF</a>
              <a href="/swagger" target="_blank" rel="noreferrer" className="btn xs ghost">Swagger</a>
            </div>
          </div>
          <main className="content-body"><Outlet /></main>
        </div>
      </div>

      <CommandPalette open={cmdOpen} onClose={() => setCmdOpen(false)} items={flatItems} onNavigate={p => navigate(p)} />
    </div>
  )
}

function Dashboard() {
  const [d, setD] = useState(null)
  const [leaves, setLeaves] = useState([])
  const [attSum, setAttSum] = useState(null)
  const [openLeave, setOpenLeave] = useState(null)
  const [msg, setMsg] = useState(null)
  const period = new Date().toISOString().slice(0, 7)

  const load = () => {
    api.dashboard().then(r => setD(r.data))
    api.leaves(0).then(r => setLeaves(r.data))
    api.attSummary(period).then(r => setAttSum(r.data))
  }
  useEffect(() => { load() }, [])

  if (!d) return <div className="card"><p className="muted">Đang tải tổng quan nhân sự…</p></div>

  const deptBars = (d.byDept || []).map(x => ({ label: x.dept, value: x.count }))
  const attSlices = [
    { label: 'Đúng giờ', value: attSum?.present || 0, color: '#059669' },
    { label: 'Đi muộn', value: attSum?.late || 0, color: '#d97706' },
    { label: 'Vắng mặt', value: attSum?.absent || 0, color: '#dc2626' },
    { label: 'Nghỉ phép', value: d.onLeave || 0, color: '#0284c7' }
  ]

  const approve = async (id, ok) => {
    try {
      const r = await api.approve(id, ok)
      setMsg({ ok: true, text: r.data.msg })
      setOpenLeave(null)
      load()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  return (
    <>
      <div className="toolbar">
        <div><h1>Tổng quan Nhân sự & Tiền lương</h1><div className="muted">Theo dõi quân số, chuyên cần tháng {period}, đơn nghỉ phép chờ duyệt và quỹ lương.</div></div>
        <div className="sp" />
        <a href={api.exportExcelUrl()} className="btn ghost sm">Xuất Excel (.xlsx)</a>
        <a href={api.exportPdfUrl()} target="_blank" rel="noreferrer" className="btn ghost sm">In / Tải PDF</a>
      </div>
      <Flash msg={msg} onClose={() => setMsg(null)} />
      <div className="kpi-grid">
        <div className="kpi"><div className="kpi-top"><span className="kpi-label">Quân số đang làm</span><span className="kpi-icon"><Icon name="users" /></span></div>
          <div className="kpi-val">{d.headcount}</div><div className="kpi-sub"><span>Nhân sự chính thức</span><span className="delta-up">Active</span></div></div>
        <div className="kpi"><div className="kpi-top"><span className="kpi-label">Đang nghỉ phép</span><span className="kpi-icon"><Icon name="calendar" /></span></div>
          <div className="kpi-val" style={{ color: 'var(--warn)' }}>{d.onLeave}</div><div className="kpi-sub"><span>Theo trạng thái nhân sự</span></div></div>
        <div className="kpi"><div className="kpi-top"><span className="kpi-label">Đơn chờ phê duyệt</span><span className="kpi-icon"><Icon name="clock" /></span></div>
          <div className="kpi-val">{d.pendingLeaves}</div><div className="kpi-sub"><span>Cần xử lý ngay</span>{d.pendingLeaves > 0 && <span className="delta-warn">Pending</span>}</div></div>
        <div className="kpi"><div className="kpi-top"><span className="kpi-label">Quỹ lương gần nhất</span><span className="kpi-icon"><Icon name="finance" /></span></div>
          <div className="kpi-val" style={{ color: 'var(--ok)', fontSize: 20 }}>{fmtMoney(d.payrollMonth)}</div><div className="kpi-sub"><span>Tổng thực nhận</span></div></div>
      </div>

      <div className="charts-grid">
        <div className="card">
          <div className="card-header"><h2 className="card-title">Phân bổ quân số theo Phòng ban</h2><span className="muted">{d.byDept.length} bộ phận</span></div>
          <EnterpriseBarChart data={deptBars} />
        </div>
        <div className="card">
          <div className="card-header"><h2 className="card-title">Chuyên cần tháng {period}</h2><span className="muted">Chấm công & Phép</span></div>
          <EnterpriseDonutChart slices={attSlices} centerLabel="Lượt công" />
        </div>
      </div>

      <div className="card">
        <div className="card-header"><h2 className="card-title">Đơn nghỉ phép chờ duyệt ({leaves.length})</h2><NavLink to="/leaves" className="btn xs ghost">Mở danh sách →</NavLink></div>
        <div className="table-wrap">
          <table><thead><tr><th>Mã NV</th><th>Nhân viên</th><th>Loại phép</th><th>Thời gian</th><th className="right">Số ngày</th><th>Lý do</th><th>Trạng thái</th></tr></thead>
            <tbody>
              {leaves.map(l => (
                <tr key={l.id} className="clickable" onClick={() => setOpenLeave(l)}>
                  <td className="mono">{l.employeeCode || '—'}</td><td><b>{l.employee}</b></td><td>{l.type}</td>
                  <td>{fmtDate(l.fromDate)} – {fmtDate(l.toDate)}</td><td className="right tnum">{l.days}</td>
                  <td className="muted">{l.reason || '—'}</td><td><Badge text={l.statusText} css={l.statusCss} /></td>
                </tr>
              ))}
              {leaves.length === 0 && <tr><td colSpan={7} className="muted center" style={{ padding: 20 }}>Không có đơn chờ duyệt.</td></tr>}
            </tbody>
          </table>
        </div>
      </div>

      <LeaveDrawer item={openLeave} onClose={() => setOpenLeave(null)} onApprove={approve} />
    </>
  )
}

function Employees() {
  const [rows, setRows] = useState([]); const [q, setQ] = useState(''); const [dept, setDept] = useState(''); const [depts, setDepts] = useState([])
  const [openId, setOpenId] = useState(null); const [showNew, setShowNew] = useState(false); const [msg, setMsg] = useState(null)
  const load = () => api.employees(q, dept || null).then(r => setRows(r.data))
  useEffect(() => { load() }, [dept])
  useEffect(() => { api.departments().then(r => setDepts(r.data)) }, [])

  return (
    <>
      <div className="toolbar">
        <div><h1>Hồ sơ Nhân viên</h1><div className="muted">Nhấp vào một nhân viên để mở ngăn kéo chi tiết, sửa thông tin hoặc chấm công / tạo đơn phép.</div></div>
        <div className="sp" />
        <select style={{ maxWidth: 170 }} value={dept} onChange={e => setDept(e.target.value)}><option value="">— Phòng ban —</option>{depts.map(d => <option key={d.id} value={d.id}>{d.name}</option>)}</select>
        <input style={{ maxWidth: 210 }} placeholder="Tìm tên / mã / SĐT…" value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && load()} />
        <button type="button" className="btn ghost sm" onClick={load}>Tìm</button>
        <a href={api.exportExcelUrl()} className="btn ghost sm">Xuất Excel (.xlsx)</a>
        <a href={api.exportPdfUrl()} target="_blank" rel="noreferrer" className="btn ghost sm">In / Tải PDF</a>
        <button type="button" className="btn sm" onClick={() => setShowNew(true)}>+ Thêm NV</button>
      </div>
      <Flash msg={msg} onClose={() => setMsg(null)} />
      <div className="card" style={{ padding: 0 }}>
        <div className="table-wrap">
          <table><thead><tr><th>Mã</th><th>Họ tên</th><th>Chức vụ</th><th>Phòng ban</th><th>SĐT</th><th className="right">Lương CB</th><th>Trạng thái</th><th className="right">Phiếu lương</th></tr></thead>
            <tbody>{rows.map(e => (
              <tr key={e.id} className="clickable" onClick={() => setOpenId(e.id)}>
                <td className="mono"><b>{e.code}</b></td><td><b>{e.fullName}</b></td><td>{e.position || '—'}</td><td>{e.dept || '—'}</td>
                <td className="mono">{e.phone || '—'}</td><td className="right tnum">{fmtMoney(e.baseSalary)}</td><td><Badge text={e.statusText} css={e.statusCss} /></td>
                <td className="right" onClick={ev => ev.stopPropagation()}><a href={api.exportPayslipUrl(e.id)} target="_blank" rel="noreferrer" className="btn xs ghost">In / Tải PDF</a></td>
              </tr>))}
              {rows.length === 0 && <tr><td colSpan={8} className="muted center" style={{ padding: 24 }}>Chưa có nhân viên phù hợp.</td></tr>}
            </tbody>
          </table>
        </div>
      </div>
      <EmpDrawer id={openId} depts={depts} onClose={() => setOpenId(null)} onUpdated={(text) => { setMsg({ ok: true, text }); load() }} />
      {showNew && <EmpForm depts={depts} onClose={() => setShowNew(false)} onSaved={() => { setShowNew(false); setMsg({ ok: true, text: 'Đã thêm nhân viên mới.' }); load() }} />}
    </>
  )
}

function EmpDrawer({ id, depts, onClose, onUpdated }) {
  const [e, setE] = useState(null)
  const [edit, setEdit] = useState(null)
  const [err, setErr] = useState('')
  const load = () => {
    if (!id) return
    api.employee(id).then(r => {
      setE(r.data)
      setEdit({
        fullName: r.data.fullName, position: r.data.position || '', departmentId: r.data.deptId || '',
        phone: r.data.phone || '', email: r.data.email || '', baseSalary: r.data.baseSalary,
        annualLeaveDays: r.data.annualLeaveDays, status: r.data.status
      })
    }).catch(ex => setErr(ex.message))
  }
  useEffect(() => { setE(null); setErr(''); load() }, [id])

  const save = async () => {
    try {
      await api.updateEmployee(id, {
        ...edit,
        departmentId: edit.departmentId ? Number(edit.departmentId) : 0,
        baseSalary: Number(edit.baseSalary),
        annualLeaveDays: Number(edit.annualLeaveDays),
        status: Number(edit.status)
      })
      load()
      onUpdated('Đã cập nhật hồ sơ nhân viên.')
    } catch (ex) { setErr(ex.message) }
  }

  const quickCheckIn = async () => {
    try { const r = await api.checkIn(id); onUpdated(r.data.msg) } catch (ex) { setErr(ex.message) }
  }

  return (
    <DetailDrawer
      open={Boolean(id)}
      onClose={onClose}
      badge={e && <span className="detail-code-pill">{e.code}</span>}
      title={e ? e.fullName : 'Đang tải…'}
      subtitle={e ? `${e.position || 'Nhân viên'} · ${e.dept || 'Chưa phân phòng ban'}` : ''}
      footer={e && <>
        <div style={{ display: 'flex', gap: 8 }}>
          <button type="button" className="btn ghost sm" onClick={quickCheckIn}>Chấm vào hôm nay</button>
          <a href={api.exportPayslipUrl(e.id)} target="_blank" rel="noreferrer" className="btn ghost sm">In / Tải PDF</a>
        </div>
        <div style={{ display: 'flex', gap: 8 }}>
          <button type="button" className="btn gray sm" onClick={onClose}>Đóng</button>
          <button type="button" className="btn sm" onClick={save}>Lưu thay đổi</button>
        </div>
      </>}
    >
      {err && <Flash msg={{ ok: false, text: err }} onClose={() => setErr('')} />}
      {e && edit && (
        <>
          <div className="detail-section">
            <div className="detail-section-head"><span>Thông tin hợp đồng & Phép</span><Badge text={e.statusText} css={e.statusCss} /></div>
            <div className="detail-kv-grid">
              <div className="detail-kv"><div className="detail-kv-label">Ngày vào làm</div><div className="detail-kv-val">{fmtDate(e.joinDate)}</div></div>
              <div className="detail-kv"><div className="detail-kv-label">Phép năm còn</div><div className="detail-kv-val tnum">{e.annualLeaveDays} ngày</div></div>
              <div className="detail-kv"><div className="detail-kv-label">Lương cơ bản</div><div className="detail-kv-val tnum">{fmtMoney(e.baseSalary)}</div></div>
              <div className="detail-kv"><div className="detail-kv-label">Email</div><div className="detail-kv-val mono">{e.email || '—'}</div></div>
            </div>
          </div>

          <div className="detail-section">
            <div className="detail-section-head">Cập nhật hồ sơ & Trạng thái</div>
            <div style={{ padding: 14 }} className="form-grid">
              <Field label="Họ tên"><input value={edit.fullName} onChange={ev => setEdit({ ...edit, fullName: ev.target.value })} /></Field>
              <Field label="Chức vụ"><input value={edit.position} onChange={ev => setEdit({ ...edit, position: ev.target.value })} /></Field>
              <Field label="Phòng ban"><select value={edit.departmentId} onChange={ev => setEdit({ ...edit, departmentId: ev.target.value })}><option value="">—</option>{depts.map(d => <option key={d.id} value={d.id}>{d.name}</option>)}</select></Field>
              <Field label="Trạng thái"><select value={edit.status} onChange={ev => setEdit({ ...edit, status: ev.target.value })}>{EMPSTATUS.map((s, i) => <option key={i} value={i}>{s}</option>)}</select></Field>
              <Field label="Lương cơ bản"><input type="number" value={edit.baseSalary} onChange={ev => setEdit({ ...edit, baseSalary: ev.target.value })} /></Field>
              <Field label="SĐT"><input value={edit.phone} onChange={ev => setEdit({ ...edit, phone: ev.target.value })} /></Field>
            </div>
          </div>

          <div className="detail-section">
            <div className="detail-section-head">Lịch sử nghỉ phép ({e.leaves.length})</div>
            <div className="table-wrap" style={{ border: 'none' }}>
              <table><tbody>
                {e.leaves.map(l => <tr key={l.id}><td><b>{l.type}</b><div className="muted">{l.reason || ''}</div></td><td>{fmtDate(l.fromDate)}–{fmtDate(l.toDate)}</td><td className="right">{l.days}d</td><td className="right"><Badge text={l.status} css={l.statusCss} /></td></tr>)}
                {e.leaves.length === 0 && <tr><td className="muted center" style={{ padding: 14 }}>Chưa có lịch sử nghỉ phép.</td></tr>}
              </tbody></table>
            </div>
          </div>
        </>
      )}
    </DetailDrawer>
  )
}

function EmpForm({ depts, onClose, onSaved }) {
  const [f, setF] = useState({ fullName: '', code: '', position: '', departmentId: '', phone: '', email: '', baseSalary: 15000000, annualLeaveDays: 12 })
  const [err, setErr] = useState('')
  const up = (k, v) => setF({ ...f, [k]: v })
  const save = async () => {
    try {
      if (!f.fullName.trim()) { setErr('Cần nhập họ tên nhân viên.'); return }
      await api.createEmployee({ ...f, departmentId: f.departmentId ? Number(f.departmentId) : null, baseSalary: Number(f.baseSalary), annualLeaveDays: Number(f.annualLeaveDays) })
      onSaved()
    } catch (e) { setErr(e.message) }
  }
  return (
    <Modal title="Thêm nhân viên mới" onClose={onClose} footer={<><button type="button" className="btn gray sm" onClick={onClose}>Hủy</button><button type="button" className="btn sm" onClick={save}>Lưu nhân viên</button></>}>
      {err && <Flash msg={{ ok: false, text: err }} />}
      <div className="form-grid">
        <Field label="Họ tên *"><input value={f.fullName} onChange={e => up('fullName', e.target.value)} placeholder="VD: Nguyễn Minh Anh" /></Field>
        <Field label="Mã NV"><input value={f.code} onChange={e => up('code', e.target.value)} placeholder="Tự sinh nếu trống" /></Field>
        <Field label="Chức vụ"><input value={f.position} onChange={e => up('position', e.target.value)} /></Field>
        <Field label="Phòng ban"><select value={f.departmentId} onChange={e => up('departmentId', e.target.value)}><option value="">—</option>{depts.map(d => <option key={d.id} value={d.id}>{d.name}</option>)}</select></Field>
        <Field label="Lương cơ bản"><input type="number" value={f.baseSalary} onChange={e => up('baseSalary', e.target.value)} /></Field>
        <Field label="Phép năm"><input type="number" value={f.annualLeaveDays} onChange={e => up('annualLeaveDays', e.target.value)} /></Field>
        <Field label="SĐT"><input value={f.phone} onChange={e => up('phone', e.target.value)} /></Field>
        <Field label="Email"><input value={f.email} onChange={e => up('email', e.target.value)} /></Field>
      </div>
    </Modal>
  )
}

function LeaveDrawer({ item, onClose, onApprove }) {
  if (!item) return null
  const stepIdx = item.status === 0 ? 1 : 2
  return (
    <DetailDrawer
      open={Boolean(item)}
      onClose={onClose}
      badge={<span className="detail-code-pill">LEAVE #{item.id}</span>}
      title={`${item.employee} — ${item.type}`}
      subtitle={`${fmtDate(item.fromDate)} → ${fmtDate(item.toDate)} (${item.days} ngày)`}
      footer={
        item.status === 0 ? (
          <>
            <button type="button" className="btn gray sm" onClick={onClose}>Đóng</button>
            <div style={{ display: 'flex', gap: 8 }}>
              <button type="button" className="btn danger sm" onClick={() => onApprove(item.id, false)}>Từ chối</button>
              <button type="button" className="btn success sm" onClick={() => onApprove(item.id, true)}>Phê duyệt đơn</button>
            </div>
          </>
        ) : <button type="button" className="btn gray sm" onClick={onClose}>Đóng</button>
      }
    >
      <div className="detail-section" style={{ padding: '12px 14px' }}>
        <WorkflowStepper steps={['Gửi đơn', 'Chờ quản lý duyệt', item.status === 2 ? 'Đã từ chối' : 'Đã duyệt']} currentIdx={stepIdx} />
      </div>
      <div className="detail-section">
        <div className="detail-section-head"><span>Chi tiết đơn nghỉ phép</span><Badge text={item.statusText} css={item.statusCss} /></div>
        <div className="detail-kv-grid">
          <div className="detail-kv"><div className="detail-kv-label">Nhân viên</div><div className="detail-kv-val">{item.employee} ({item.employeeCode || '—'})</div></div>
          <div className="detail-kv"><div className="detail-kv-label">Phép năm còn</div><div className="detail-kv-val tnum">{item.annualLeaveDays ?? '—'} ngày</div></div>
          <div className="detail-kv"><div className="detail-kv-label">Từ ngày</div><div className="detail-kv-val">{fmtDate(item.fromDate)}</div></div>
          <div className="detail-kv"><div className="detail-kv-label">Đến ngày</div><div className="detail-kv-val">{fmtDate(item.toDate)} ({item.days} ngày)</div></div>
          <div className="detail-kv full"><div className="detail-kv-label">Lý do nghỉ</div><div className="detail-kv-val">{item.reason || 'Không ghi chú'}</div></div>
        </div>
      </div>
    </DetailDrawer>
  )
}

function Leaves() {
  const [rows, setRows] = useState([]); const [status, setStatus] = useState(''); const [msg, setMsg] = useState(null)
  const [show, setShow] = useState(false); const [openItem, setOpenItem] = useState(null)
  const load = () => api.leaves(status === '' ? null : Number(status)).then(r => setRows(r.data))
  useEffect(() => { load() }, [status])
  const approve = async (id, ok) => {
    try { const r = await api.approve(id, ok); setMsg({ ok: true, text: r.data.msg }); setOpenItem(null); load() }
    catch (e) { setMsg({ ok: false, text: e.message }) }
  }
  return (
    <>
      <div className="toolbar">
        <div><h1>Quản lý Đơn nghỉ phép</h1><div className="muted">Nhấp vào một đơn để xem số phép còn lại và duyệt / từ chối.</div></div>
        <div className="sp" />
        <select style={{ maxWidth: 165 }} value={status} onChange={e => setStatus(e.target.value)}><option value="">— Trạng thái —</option>{LSTATUS.map((s, i) => <option key={i} value={i}>{s}</option>)}</select>
        <button type="button" className="btn sm" onClick={() => setShow(true)}>+ Tạo đơn</button>
      </div>
      <Flash msg={msg} onClose={() => setMsg(null)} />
      <div className="card" style={{ padding: 0 }}>
        <div className="table-wrap">
          <table><thead><tr><th>Nhân viên</th><th>Loại</th><th>Thời gian</th><th className="right">Số ngày</th><th>Lý do</th><th>Trạng thái</th><th className="right">Thao tác</th></tr></thead>
            <tbody>{rows.map(l => (
              <tr key={l.id} className="clickable" onClick={() => setOpenItem(l)}>
                <td><b>{l.employee}</b><div className="muted mono">{l.employeeCode || ''}</div></td>
                <td>{l.type}</td><td>{fmtDate(l.fromDate)} – {fmtDate(l.toDate)}</td><td className="right tnum">{l.days}</td>
                <td className="muted">{l.reason || '—'}</td><td><Badge text={l.statusText} css={l.statusCss} /></td>
                <td className="right" onClick={e => e.stopPropagation()}>
                  {l.status === 0 ? (
                    <div style={{ display: 'inline-flex', gap: 6 }}>
                      <button type="button" className="btn xs success" onClick={() => approve(l.id, true)}>Duyệt</button>
                      <button type="button" className="btn xs gray" onClick={() => approve(l.id, false)}>Từ chối</button>
                    </div>
                  ) : <span className="muted">Chi tiết →</span>}
                </td>
              </tr>))}
              {rows.length === 0 && <tr><td colSpan={7} className="muted center" style={{ padding: 24 }}>Chưa có đơn nghỉ phép.</td></tr>}
            </tbody>
          </table>
        </div>
      </div>
      <LeaveDrawer item={openItem} onClose={() => setOpenItem(null)} onApprove={approve} />
      {show && <LeaveForm onClose={() => setShow(false)} onSaved={() => { setShow(false); setMsg({ ok: true, text: 'Đã gửi đơn nghỉ phép.' }); load() }} />}
    </>
  )
}

function LeaveForm({ onClose, onSaved }) {
  const [emps, setEmps] = useState([]); const [f, setF] = useState({ employeeId: '', type: 0, fromDate: new Date().toISOString().slice(0, 10), toDate: new Date().toISOString().slice(0, 10), reason: '' }); const [err, setErr] = useState('')
  useEffect(() => { api.employees().then(r => { setEmps(r.data); if (r.data[0]) setF(s => ({ ...s, employeeId: r.data[0].id })) }) }, [])
  const save = async () => {
    try {
      if (!f.employeeId) { setErr('Chọn nhân viên'); return }
      await api.fileLeave({ ...f, employeeId: Number(f.employeeId), type: Number(f.type), fromDate: f.fromDate || null, toDate: f.toDate || null })
      onSaved()
    } catch (e) { setErr(e.message) }
  }
  return (
    <Modal title="Tạo đơn nghỉ phép" onClose={onClose} footer={<><button type="button" className="btn gray sm" onClick={onClose}>Hủy</button><button type="button" className="btn sm" onClick={save}>Gửi đơn</button></>}>
      {err && <Flash msg={{ ok: false, text: err }} />}
      <div className="form-grid">
        <Field label="Nhân viên"><select value={f.employeeId} onChange={e => setF({ ...f, employeeId: e.target.value })}>{emps.map(e => <option key={e.id} value={e.id}>{e.fullName} ({e.code})</option>)}</select></Field>
        <Field label="Loại phép"><select value={f.type} onChange={e => setF({ ...f, type: e.target.value })}>{LEAVETYPES.map((t, i) => <option key={i} value={i}>{t}</option>)}</select></Field>
        <Field label="Từ ngày"><input type="date" value={f.fromDate} onChange={e => setF({ ...f, fromDate: e.target.value })} /></Field>
        <Field label="Đến ngày"><input type="date" value={f.toDate} onChange={e => setF({ ...f, toDate: e.target.value })} /></Field>
      </div>
      <div style={{ marginTop: 12 }}><Field label="Lý do"><input value={f.reason} onChange={e => setF({ ...f, reason: e.target.value })} placeholder="VD: Việc gia đình…" /></Field></div>
    </Modal>
  )
}

function Payrolls() {
  const [rows, setRows] = useState([]); const [openId, setOpenId] = useState(null); const [period, setPeriod] = useState(new Date().toISOString().slice(0, 7)); const [msg, setMsg] = useState(null)
  const load = () => api.payrolls().then(r => setRows(r.data))
  useEffect(() => { load() }, [])
  const run = async () => {
    try { const r = await api.runPayroll(period); setMsg({ ok: true, text: r.data.msg || ('Đã tính bảng lương ' + period) }); load() }
    catch (e) { setMsg({ ok: false, text: e.message }) }
  }
  return (
    <>
      <div className="toolbar">
        <div><h1>Kỳ tính lương & Thực nhận</h1><div className="muted">Nhấp vào một kỳ lương để xem chi tiết từng nhân viên, chốt bảng lương hoặc xuất báo cáo.</div></div>
        <div className="sp" />
        <a href={api.exportExcelUrl()} className="btn ghost sm">Xuất Excel (.xlsx)</a>
        <a href={api.exportPdfUrl()} target="_blank" rel="noreferrer" className="btn ghost sm">In / Tải PDF</a>
        <input type="month" value={period} onChange={e => setPeriod(e.target.value)} style={{ maxWidth: 165 }} />
        <button type="button" className="btn sm" onClick={run}>Tính lương kỳ này</button>
      </div>
      <Flash msg={msg} onClose={() => setMsg(null)} />
      <div className="card" style={{ padding: 0 }}>
        <div className="table-wrap">
          <table><thead><tr><th>Kỳ lương</th><th className="right">Số NV</th><th className="right">Tổng chi thực nhận</th><th>Ngày tạo</th><th>Trạng thái</th><th></th></tr></thead>
            <tbody>{rows.map(p => (
              <tr key={p.id} className="clickable" onClick={() => setOpenId(p.id)}>
                <td className="mono"><b>{p.period}</b></td><td className="right tnum">{p.lines}</td>
                <td className="right tnum"><b>{fmtMoney(p.total)}</b></td>
                <td>{fmtDate(p.createdAt)}</td>
                <td>{p.closed ? <Badge text="Đã chốt" css="success" /> : <Badge text="Đang mở" css="info" />}</td>
                <td className="right"><span className="muted">Chi tiết →</span></td>
              </tr>))}
              {rows.length === 0 && <tr><td colSpan={6} className="muted center" style={{ padding: 24 }}>Chưa có kỳ bảng lương.</td></tr>}
            </tbody>
          </table>
        </div>
      </div>
      <PayrollDrawer id={openId} onClose={() => setOpenId(null)} onClosed={() => { setMsg({ ok: true, text: 'Đã chốt bảng lương.' }); load() }} />
    </>
  )
}

function PayrollDrawer({ id, onClose, onClosed }) {
  const [p, setP] = useState(null); const [err, setErr] = useState('')
  const load = () => { if (id) api.payroll(id).then(r => setP(r.data)).catch(e => setErr(e.message)) }
  useEffect(() => { setP(null); setErr(''); load() }, [id])

  const closeRun = async () => {
    try { await api.closePayroll(id); load(); onClosed() }
    catch (e) { setErr(e.message) }
  }

  return (
    <DetailDrawer
      open={Boolean(id)}
      onClose={onClose}
      badge={p && <span className="detail-code-pill">PAYROLL {p.period}</span>}
      title={p ? `Bảng lương kỳ ${p.period}` : 'Đang tải…'}
      subtitle={p ? `${p.lines.length} nhân sự · Tổng chi ${fmtMoney(p.total)}` : ''}
      footer={p && <>
        <div style={{ display: 'flex', gap: 8 }}>
          <a href={api.exportExcelUrl()} className="btn ghost sm">Xuất Excel (.xlsx)</a>
          <a href={api.exportPdfUrl()} target="_blank" rel="noreferrer" className="btn ghost sm">In / Tải PDF</a>
          <a href={api.exportPayrollUrl(p.id)} className="btn ghost sm">Xuất CSV</a>
        </div>
        <div style={{ display: 'flex', gap: 8 }}>
          <button type="button" className="btn gray sm" onClick={onClose}>Đóng</button>
          {!p.closed && <button type="button" className="btn success sm" onClick={closeRun}>Chốt bảng lương</button>}
        </div>
      </>}
    >
      {err && <Flash msg={{ ok: false, text: err }} />}
      {p && (
        <>
          <div className="detail-section" style={{ padding: '12px 14px' }}>
            <WorkflowStepper steps={['Khởi tạo kỳ', 'Tính công & BHXH', 'Đã chốt sổ']} currentIdx={p.closed ? 2 : 1} />
          </div>
          <div className="detail-section">
            <div className="detail-section-head"><span>Chi tiết phiếu lương ({p.lines.length})</span><Badge text={p.closed ? 'Đã chốt' : 'Đang mở'} css={p.closed ? 'success' : 'info'} /></div>
            <div className="table-wrap" style={{ border: 'none' }}>
              <table>
                <thead><tr><th>Nhân viên</th><th className="right">Lương CB</th><th className="right">Phụ cấp</th><th className="right">Khấu trừ</th><th className="right">Thực nhận</th></tr></thead>
                <tbody>{p.lines.map((l, i) => <tr key={i}><td><b>{l.employeeName}</b></td><td className="right tnum">{fmtMoney(l.baseSalary)}</td><td className="right tnum">{fmtMoney(l.allowance)}</td><td className="right tnum">{fmtMoney(l.deduction)}</td><td className="right tnum"><b>{fmtMoney(l.net)}</b></td></tr>)}</tbody>
                <tfoot><tr><td colSpan={4} className="right" style={{ fontWeight: 700 }}>TỔNG CHI</td><td className="right tnum" style={{ fontWeight: 800, color: 'var(--brand)' }}>{fmtMoney(p.total)}</td></tr></tfoot>
              </table>
            </div>
          </div>
        </>
      )}
    </DetailDrawer>
  )
}

function Departments() {
  const [rows, setRows] = useState([]); const [f, setF] = useState({ name: '', code: '' }); const [err, setErr] = useState('')
  const [openDept, setOpenDept] = useState(null); const [deptEmps, setDeptEmps] = useState([])
  const load = () => api.departments().then(r => setRows(r.data))
  useEffect(() => { load() }, [])
  const add = async () => { try { if (!f.name.trim()) { setErr('Cần nhập tên phòng ban'); return } await api.createDept(f); setF({ name: '', code: '' }); setErr(''); load() } catch (e) { setErr(e.message) } }
  const openDrawer = async (d) => {
    setOpenDept(d)
    const r = await api.employees('', d.id)
    setDeptEmps(r.data || [])
  }
  return (
    <>
      <div className="toolbar"><div><h1>Cơ cấu Phòng ban</h1><div className="muted">Nhấp vào một phòng ban để xem danh sách nhân sự trực thuộc.</div></div></div>
      {err && <Flash msg={{ ok: false, text: err }} onClose={() => setErr('')} />}
      <div className="card">
        <div className="form-grid" style={{ alignItems: 'end' }}>
          <Field label="Mã bộ phận"><input value={f.code} onChange={e => setF({ ...f, code: e.target.value })} placeholder="VD: MKT" /></Field>
          <Field label="Tên phòng ban *"><input value={f.name} onChange={e => setF({ ...f, name: e.target.value })} placeholder="VD: Truyền thông" /></Field>
          <div><button type="button" className="btn" onClick={add} style={{ width: '100%' }}>+ Thêm phòng ban</button></div>
        </div>
      </div>
      <div className="card" style={{ padding: 0 }}>
        <div className="table-wrap">
          <table><thead><tr><th>Mã</th><th>Tên phòng ban</th><th className="right">Quân số hiện tại</th><th></th></tr></thead>
            <tbody>{rows.map(d => (
              <tr key={d.id} className="clickable" onClick={() => openDrawer(d)}>
                <td className="mono"><b>{d.code}</b></td><td><b>{d.name}</b></td><td className="right tnum">{d.headcount}</td>
                <td className="right"><span className="muted">Chi tiết →</span></td>
              </tr>))}
            </tbody>
          </table>
        </div>
      </div>
      <DetailDrawer open={Boolean(openDept)} onClose={() => setOpenDept(null)} badge={openDept && <span className="detail-code-pill">{openDept.code}</span>}
        title={openDept?.name || ''} subtitle={openDept ? `${openDept.headcount} nhân sự đang hoạt động` : ''}
        footer={<button type="button" className="btn gray sm" onClick={() => setOpenDept(null)}>Đóng</button>}>
        <div className="detail-section">
          <div className="detail-section-head">Danh sách nhân sự thuộc phòng ban</div>
          <div className="table-wrap" style={{ border: 'none' }}>
            <table><tbody>
              {deptEmps.map(e => <tr key={e.id}><td className="mono">{e.code}</td><td><b>{e.fullName}</b><div className="muted">{e.position || '—'}</div></td><td className="right"><Badge text={e.statusText} css={e.statusCss} /></td></tr>)}
              {deptEmps.length === 0 && <tr><td className="muted center" style={{ padding: 16 }}>Chưa có nhân viên trong phòng ban này.</td></tr>}
            </tbody></table>
          </div>
        </div>
      </DetailDrawer>
    </>
  )
}

function Attendance() {
  const [emps, setEmps] = useState([]); const [att, setAtt] = useState([]); const [sum, setSum] = useState(null)
  const [msg, setMsg] = useState(null); const [openEmp, setOpenEmp] = useState(null)
  const period = new Date().toISOString().slice(0, 7)
  const load = () => {
    api.employees().then(r => setEmps(r.data))
    api.attendances(period).then(r => setAtt(r.data))
    api.attSummary(period).then(r => setSum(r.data))
  }
  useEffect(() => { load() }, [])
  const today = new Date().toISOString().slice(0, 10)
  const todayOf = (id) => att.find(a => a.employeeId === id && a.workDate === today)
  const ci = async (id) => { try { const r = await api.checkIn(id); setMsg({ ok: true, text: r.data.msg }); load() } catch (e) { setMsg({ ok: false, text: e.message }) } }
  const co = async (id) => { try { const r = await api.checkOut(id); setMsg({ ok: true, text: r.data.msg }); load() } catch (e) { setMsg({ ok: false, text: e.message }) } }
  const ST = ['Đúng giờ', 'Đi muộn', 'Vắng', 'Nghỉ phép']
  const STCSS = ['success', 'warning', 'danger', 'info']
  const hm = (s) => s ? new Date(s).toLocaleTimeString('vi-VN', { hour: '2-digit', minute: '2-digit' }) : '—'

  return (
    <>
      <div className="toolbar"><div><h1>Chấm công — Kỳ {period}</h1><div className="muted">Nhấp vào nhân viên để xem lịch sử chấm công trong tháng và thực hiện chấm vào/ra.</div></div></div>
      {sum && <div className="kpi-grid">
        <div className="kpi"><div className="kpi-label">Đúng giờ</div><div className="kpi-val" style={{ color: 'var(--ok)' }}>{sum.present}</div></div>
        <div className="kpi"><div className="kpi-label">Đi muộn</div><div className="kpi-val" style={{ color: 'var(--warn)' }}>{sum.late}</div></div>
        <div className="kpi"><div className="kpi-label">Vắng</div><div className="kpi-val" style={{ color: 'var(--err)' }}>{sum.absent}</div></div>
      </div>}
      <Flash msg={msg} onClose={() => setMsg(null)} />
      <div className="card" style={{ padding: 0 }}>
        <div className="table-wrap">
          <table><thead><tr><th>Mã</th><th>Nhân viên</th><th>Phòng ban</th><th>Giờ vào</th><th>Giờ ra</th><th className="right">Giờ công</th><th>Trạng thái</th><th className="right">Thao tác</th></tr></thead>
            <tbody>{emps.map(e => {
              const a = todayOf(e.id)
              return (
                <tr key={e.id} className="clickable" onClick={() => setOpenEmp(e)}>
                  <td className="mono">{e.code}</td><td><b>{e.fullName}</b></td><td>{e.dept || '—'}</td>
                  <td className="mono">{hm(a?.checkIn)}</td><td className="mono">{hm(a?.checkOut)}</td>
                  <td className="right tnum">{a?.workHours || '—'}</td>
                  <td>{a ? <Badge text={ST[a.status]} css={STCSS[a.status]} /> : <span className="muted">Chưa chấm</span>}</td>
                  <td className="right" onClick={ev => ev.stopPropagation()}>
                    {!a?.checkIn ? <button type="button" className="btn xs" onClick={() => ci(e.id)}>Chấm vào</button>
                      : !a?.checkOut ? <button type="button" className="btn xs gray" onClick={() => co(e.id)}>Chấm ra</button>
                      : <Badge text="Hoàn tất" css="success" />}
                  </td>
                </tr>
              )
            })}</tbody>
          </table>
        </div>
      </div>
      <DetailDrawer open={Boolean(openEmp)} onClose={() => setOpenEmp(null)} badge={openEmp && <span className="detail-code-pill">{openEmp.code}</span>}
        title={openEmp?.fullName || ''} subtitle={openEmp ? `Bảng công tháng ${period}` : ''}
        footer={openEmp && <>
          <div style={{ display: 'flex', gap: 8 }}>
            <button type="button" className="btn sm" onClick={() => ci(openEmp.id)}>Chấm vào</button>
            <button type="button" className="btn ghost sm" onClick={() => co(openEmp.id)}>Chấm ra</button>
          </div>
          <button type="button" className="btn gray sm" onClick={() => setOpenEmp(null)}>Đóng</button>
        </>}>
        {openEmp && (
          <div className="detail-section">
            <div className="detail-section-head">Nhật ký công tháng {period}</div>
            <div className="table-wrap" style={{ border: 'none' }}>
              <table><thead><tr><th>Ngày</th><th>Vào</th><th>Ra</th><th className="right">Giờ</th><th>Trạng thái</th></tr></thead>
                <tbody>{att.filter(x => x.employeeId === openEmp.id).map(x => (
                  <tr key={x.id}><td className="mono">{x.workDate}</td><td className="mono">{hm(x.checkIn)}</td><td className="mono">{hm(x.checkOut)}</td><td className="right tnum">{x.workHours}</td><td><Badge text={ST[x.status]} css={STCSS[x.status]} /></td></tr>
                ))}
                {att.filter(x => x.employeeId === openEmp.id).length === 0 && <tr><td colSpan={5} className="muted center" style={{ padding: 16 }}>Chưa có dữ liệu công tháng này.</td></tr>}
              </tbody></table>
            </div>
          </div>
        )}
      </DetailDrawer>
    </>
  )
}

export default function App() {
  return (
    <Routes>
      <Route path="/" element={<ShellLayout />}>
        <Route index element={<Dashboard />} />
        <Route path="employees" element={<Employees />} />
        <Route path="attendance" element={<Attendance />} />
        <Route path="leaves" element={<Leaves />} />
        <Route path="payrolls" element={<Payrolls />} />
        <Route path="departments" element={<Departments />} />
      </Route>
    </Routes>
  )
}
