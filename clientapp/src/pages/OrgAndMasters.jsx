import React, { useEffect, useMemo, useState } from 'react'
import { api, exportCurrentTable, fmtMoney, fmtDate } from '../api'
import { Badge, DataTablePager, DetailDrawer, Field, Flash, Modal } from '../components/EnterprisePrimitives'
import { useVinaPageExport } from '../vinacore-ui/index.js'
import './hr-department-workspace.css'

function flattenOrgNodes(nodes, acc = []) {
  for (const n of (nodes || [])) {
    acc.push(n)
    if (n.children?.length) flattenOrgNodes(n.children, acc)
  }
  return acc
}

function OrgTreeBranch({ node, onSelect, level = 0 }) {
  const budget = node.budgetHeadcount || node.headcount || 1
  const pct = Math.min(100, Math.round((node.headcount / Math.max(1, budget)) * 100))
  const overBudget = node.budgetHeadcount > 0 && node.headcount > node.budgetHeadcount
  return (
    <div className="hr-org-node">
      <div className="hr-org-card" onClick={() => onSelect(node)}>
        <div style={{ display: 'flex', alignItems: 'center', gap: 10, minWidth: 220 }}>
          <span className="hr-hbar-code">{node.code}</span>
          <div>
            <div style={{ fontWeight: 700, fontSize: 13.5 }}>{node.name}</div>
            <div className="muted" style={{ fontSize: 11.5 }}>
              Trưởng BP: <b>{node.managerName || 'Chưa gán'}</b> · CC: <span className="mono">{node.costCenterCode || 'Chưa gán'}</span>
            </div>
          </div>
        </div>
        <div style={{ display: 'flex', alignItems: 'center', gap: 18, flexWrap: 'wrap' }}>
          <div style={{ minWidth: 140 }}>
            <div style={{ display: 'flex', justifyContent: 'space-between', fontSize: 11.5, marginBottom: 4 }}>
              <span className="muted">Quân số / Định biên</span>
              <b className="tnum" style={{ color: overBudget ? 'var(--err)' : 'var(--brand)' }}>{node.headcount} / {node.budgetHeadcount || 'Chưa gán'}</b>
            </div>
            <div className="hr-progress"><div className="hr-progress-bar" style={{ width: `${pct}%`, background: overBudget ? 'var(--err)' : 'var(--brand)' }} /></div>
          </div>
          <div style={{ textAlign: 'right', minWidth: 120 }}>
            <div className="muted" style={{ fontSize: 11 }}>Quỹ lương / CTC</div>
            <div className="tnum" style={{ fontWeight: 700, color: 'var(--text)' }}>{fmtMoney(node.payrollCost)}</div>
          </div>
        </div>
      </div>
      {node.children?.length > 0 && (
        <div className="hr-org-children">
          {node.children.map(ch => <OrgTreeBranch key={ch.id} node={ch} onSelect={onSelect} level={level + 1} />)}
        </div>
      )}
    </div>
  )
}

export function OrgChartView({ onDeptClick }) {
  const [tree, setTree] = useState([])
  const [sel, setSel] = useState(null)
  const [selEmps, setSelEmps] = useState([])
  const [msg, setMsg] = useState(null)
  const load = () => api.deptTree().then(r => setTree(r.data || [])).catch(e => setMsg({ ok: false, text: e.message }))
  useEffect(() => { load() }, [])

  const flatDepts = useMemo(() => flattenOrgNodes(tree), [tree])
  useVinaPageExport({
    screenKey: 'hr-org-chart',
    title: 'Sơ đồ Tổ chức & Định biên Nhân sự',
    onExportExcel: () => exportCurrentTable(
      'xlsx',
      'Sơ đồ Tổ chức & Định biên Nhân sự',
      ['Mã PB', 'Tên phòng ban', 'Trưởng bộ phận', 'Trung tâm chi phí', 'Quân số', 'Định biên', 'Chi phí lương CTC'],
      flatDepts.map(d => [d.code || '', d.name || '', d.managerName || 'Chưa gán', d.costCenterCode || 'Chưa gán', d.headcount || 0, d.budgetHeadcount || 0, Number(d.payrollCost || 0)]),
      'SoDoToChuc'
    ),
    onExportPdf: () => exportCurrentTable(
      'pdf',
      'SƠ ĐỒ TỔ CHỨC & ĐỊNH BIÊN NHÂN SỰ',
      ['Mã PB', 'Tên phòng ban', 'Trưởng bộ phận', 'Trung tâm chi phí', 'Quân số', 'Định biên', 'Chi phí lương CTC'],
      flatDepts.map(d => [d.code || '', d.name || '', d.managerName || 'Chưa gán', d.costCenterCode || 'Chưa gán', String(d.headcount || 0), String(d.budgetHeadcount || 0), fmtMoney(d.payrollCost || 0)])
    )
  }, [flatDepts])

  const handleClick = (d) => {
    if (onDeptClick) { onDeptClick(d); return }
    setSel(d)
    api.employees({ deptId: d.id }).then(r => setSelEmps(r.data || [])).catch(e => setMsg({ ok: false, text: e.message }))
  }

  return (
    <>
      <div className="toolbar">
        <div>
          <h1>Sơ đồ Tổ chức & Định biên Nhân sự</h1>
          <div className="muted">Cây phân cấp phòng ban, người phụ trách, định biên quân số và chi phí lương theo Trung tâm chi phí.</div>
        </div>
        <div className="sp" />
        <button type="button" className="btn ghost sm" onClick={load}>Làm mới</button>
      </div>
      <Flash msg={msg} onClose={() => setMsg(null)} />
      <div className="card">
        <div className="hr-org-tree">
          {tree.map(root => <OrgTreeBranch key={root.id} node={root} onSelect={handleClick} />)}
          {tree.length === 0 && <div className="muted center" style={{ padding: 24 }}>Chưa có cây phòng ban.</div>}
        </div>
      </div>
      <DetailDrawer open={Boolean(sel)} onClose={() => setSel(null)} badge={sel && <span className="detail-code-pill">{sel.code}</span>}
        title={sel?.name || ''} subtitle={sel ? `Trưởng BP: ${sel.managerName || 'Chưa gán'} · Trung tâm chi phí: ${sel.costCenterCode || 'Chưa gán'}` : ''}
        footer={<button type="button" className="btn gray sm" onClick={() => setSel(null)}>Đóng</button>}>
        {sel && (
          <>
            <div className="detail-section">
              <div className="detail-section-head">Thông số Định biên &amp; Quỹ lương</div>
              <div className="detail-kv-grid">
                <div className="detail-kv"><div className="detail-kv-label">Quân số / Định biên</div><div className="detail-kv-val tnum">{sel.headcount} / {sel.budgetHeadcount || 'Chưa gán'}</div></div>
                <div className="detail-kv"><div className="detail-kv-label">Tổng chi phí CTC</div><div className="detail-kv-val tnum">{fmtMoney(sel.payrollCost)}</div></div>
              </div>
            </div>
            <div className="detail-section">
              <div className="detail-section-head">Nhân sự trực thuộc ({selEmps.length})</div>
              <div className="table-wrap" style={{ border: 'none' }}>
                <table><tbody>
                  {selEmps.map(e => <tr key={e.id}><td className="mono">{e.code}</td><td><b>{e.fullName}</b><div className="muted">{e.position || '—'}</div></td><td className="right"><Badge text={e.statusText} css={e.statusCss} /></td></tr>)}
                  {selEmps.length === 0 && <tr><td className="muted center" style={{ padding: 16 }}>Chưa có nhân viên trực thuộc.</td></tr>}
                </tbody></table>
              </div>
            </div>
          </>
        )}
      </DetailDrawer>
    </>
  )
}

function DeptListExportBridge({ rows }) {
  useVinaPageExport({
    screenKey: 'hr-departments',
    title: 'Danh sách Phòng ban & Trung tâm chi phí',
    onExportExcel: () => exportCurrentTable(
      'xlsx',
      'Danh sách Phòng ban & Trung tâm chi phí',
      ['Mã PB', 'Tên phòng ban', 'Phòng ban cha', 'Trưởng BP', 'Trung tâm chi phí', 'Quân số', 'Định biên'],
      (rows || []).map(d => [d.code || '', d.name || '', d.parentDeptName || 'Chưa gán', d.managerName || 'Chưa gán', d.costCenterCode || 'Chưa gán', d.headcount || 0, d.budgetHeadcount || 0]),
      'PhongBan'
    ),
    onExportPdf: () => exportCurrentTable(
      'pdf',
      'DANH SÁCH PHÒNG BAN & COST CENTER',
      ['Mã PB', 'Tên phòng ban', 'Phòng ban cha', 'Trưởng BP', 'Trung tâm chi phí', 'Quân số / ĐB'],
      (rows || []).map(d => [d.code || '', d.name || '', d.parentDeptName || 'Chưa gán', d.managerName || 'Chưa gán', d.costCenterCode || 'Chưa gán', `${d.headcount || 0} / ${d.budgetHeadcount || 'Chưa gán'}`])
    )
  }, [rows])
  return null
}

export function Departments({ initialTab = 'list' }) {
  const [tab, setTab] = useState(initialTab)
  const [rows, setRows] = useState([])
  const [allDepts, setAllDepts] = useState([])
  const [emps, setEmps] = useState([])
  const [q, setQ] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [totalCount, setTotalCount] = useState(0)
  const [f, setF] = useState({ name: '', code: '', parentDepartmentId: '', managerEmployeeId: '', costCenterCode: '', budgetHeadcount: 4 })
  const [msg, setMsg] = useState(null)
  const [openDept, setOpenDept] = useState(null)
  const [deptEmps, setDeptEmps] = useState([])
  const [editDept, setEditDept] = useState(null)

  const load = (p = page, ps = pageSize) => {
    api.departments({ q, page: p, pageSize: ps }).then(r => {
      const d = r.data
      if (d?.items) { setRows(d.items); setTotalCount(d.totalCount); setPage(d.page) }
      else { setRows(d || []); setTotalCount((d || []).length) }
    }).catch(e => setMsg({ ok: false, text: e.message }))
  }

  const loadRefs = () => {
    api.departments().then(r => setAllDepts(r.data || [])).catch(e => setMsg({ ok: false, text: e.message }))
    api.employees().then(r => setEmps(r.data || [])).catch(e => setMsg({ ok: false, text: e.message }))
  }

  useEffect(() => { load(page, pageSize) }, [page, pageSize])
  useEffect(() => { loadRefs() }, [])

  const add = async () => {
    try {
      if (!f.name.trim()) { setMsg({ ok: false, text: 'Cần nhập tên phòng ban.' }); return }
      await api.createDept({
        name: f.name,
        code: f.code,
        parentDepartmentId: f.parentDepartmentId ? Number(f.parentDepartmentId) : null,
        managerEmployeeId: f.managerEmployeeId ? Number(f.managerEmployeeId) : null,
        costCenterCode: f.costCenterCode || null,
        budgetHeadcount: Number(f.budgetHeadcount || 0)
      })
      setF({ name: '', code: '', parentDepartmentId: '', managerEmployeeId: '', costCenterCode: '', budgetHeadcount: 4 })
      setMsg({ ok: true, text: 'Đã thêm phòng ban mới.' })
      load(1, pageSize)
      loadRefs()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const openDrawer = async (d) => {
    setOpenDept(d)
    setEditDept({
      id: d.id, code: d.code, name: d.name,
      parentDepartmentId: d.parentDepartmentId || '',
      managerEmployeeId: d.managerEmployeeId || '',
      costCenterCode: d.costCenterCode || '',
      budgetHeadcount: d.budgetHeadcount || 0
    })
    try {
      const r = await api.employees({ deptId: d.id })
      setDeptEmps(r.data || [])
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const saveEdit = async () => {
    try {
      await api.updateDept(editDept.id, {
        code: editDept.code, name: editDept.name,
        parentDepartmentId: editDept.parentDepartmentId ? Number(editDept.parentDepartmentId) : null,
        managerEmployeeId: editDept.managerEmployeeId ? Number(editDept.managerEmployeeId) : null,
        costCenterCode: editDept.costCenterCode,
        budgetHeadcount: Number(editDept.budgetHeadcount || 0)
      })
      setMsg({ ok: true, text: 'Đã cập nhật phòng ban.' })
      setOpenDept(null)
      load(page, pageSize)
      loadRefs()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const removeDept = async (d) => {
    if (!window.confirm(`Xóa phòng ban ${d.code} — ${d.name}?`)) return
    try {
      const r = await api.deleteDept(d.id)
      setMsg({ ok: true, text: r.data.msg })
      setOpenDept(null)
      load(1, pageSize)
      loadRefs()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  return (
    <section className="hr-dept-workspace" data-mode={tab}>
      <div className="toolbar hr-dept-toolbar">
        <div>
          <h1>Phòng ban & Sơ đồ Tổ chức</h1>
          <div className="muted">Quản lý cơ cấu phòng ban, người phụ trách, định biên quân số và Trung tâm chi phí kế toán.</div>
        </div>
        <div className="sp" />
        <input style={{ maxWidth: 200 }} placeholder="Tìm mã / tên / CC…" value={q} onChange={e => setQ(e.target.value)}
          onKeyDown={e => e.key === 'Enter' && load(1, pageSize)} />
        <button type="button" className="btn ghost sm" onClick={() => load(1, pageSize)}>Tìm</button>
      </div>

      <div className="hr-tabs hr-dept-tabs">
        <button type="button" className={`hr-tab ${tab === 'list' ? 'active' : ''}`} onClick={() => setTab('list')}>Danh sách Phòng ban</button>
        <button type="button" className={`hr-tab ${tab === 'tree' ? 'active' : ''}`} onClick={() => setTab('tree')}>Sơ đồ Tổ chức (Org Chart)</button>
      </div>

      <div className="hr-dept-status"><Flash msg={msg} onClose={() => setMsg(null)} /></div>

      {tab === 'tree' ? (
        <OrgChartView onDeptClick={openDrawer} />
      ) : (
        <>
          <DeptListExportBridge rows={rows} />
          <div className="card hr-dept-create">
            <div className="form-grid" style={{ alignItems: 'end' }}>
              <Field label="Mã bộ phận"><input value={f.code} onChange={e => setF({ ...f, code: e.target.value })} placeholder="VD: MKT" /></Field>
              <Field label="Tên phòng ban *"><input value={f.name} onChange={e => setF({ ...f, name: e.target.value })} placeholder="VD: Truyền thông" /></Field>
              <Field label="Trực thuộc (Cha)">
                <select value={f.parentDepartmentId} onChange={e => setF({ ...f, parentDepartmentId: e.target.value })}>
                  <option value="">— Cấp gốc —</option>
                  {allDepts.map(d => <option key={d.id} value={d.id}>{d.code} · {d.name}</option>)}
                </select>
              </Field>
              <Field label="Trưởng bộ phận">
                <select value={f.managerEmployeeId} onChange={e => setF({ ...f, managerEmployeeId: e.target.value })}>
                  <option value="">— Chưa gán —</option>
                  {emps.map(e => <option key={e.id} value={e.id}>{e.code} · {e.fullName}</option>)}
                </select>
              </Field>
              <Field label="Trung tâm chi phí"><input value={f.costCenterCode} onChange={e => setF({ ...f, costCenterCode: e.target.value })} placeholder="VD: CC-MKT" /></Field>
              <Field label="Định biên"><input type="number" value={f.budgetHeadcount} onChange={e => setF({ ...f, budgetHeadcount: e.target.value })} /></Field>
              <div><button type="button" className="btn" onClick={add} style={{ width: '100%' }}>+ Thêm phòng ban</button></div>
            </div>
          </div>

          <div className="card hr-dept-list" style={{ padding: 0 }}>
            <div className="table-wrap hr-dept-table">
              <table>
                <thead>
                  <tr>
                    <th>Mã</th><th>Tên phòng ban</th><th>Phòng ban cha</th><th>Trưởng BP</th><th>Trung tâm chi phí</th>
                    <th className="right">Quân số / ĐB</th><th className="right">Thao tác</th>
                  </tr>
                </thead>
                <tbody>
                  {rows.map(d => (
                    <tr key={d.id} className="clickable" onClick={() => openDrawer(d)}>
                      <td className="mono"><b>{d.code}</b></td>
                      <td><b>{d.name}</b></td>
                      <td className="muted">{d.parentDeptName || 'Chưa gán'}</td>
                      <td>{d.managerName || 'Chưa gán'}</td>
                      <td className="mono">{d.costCenterCode || 'Chưa gán'}</td>
                      <td className="right tnum"><b>{d.headcount}</b> / {d.budgetHeadcount || 'Chưa gán'}</td>
                      <td className="right" onClick={ev => ev.stopPropagation()}>
                        <div className="hr-dept-actions" style={{ display: 'inline-flex', gap: 6 }}>
                          <button type="button" className="btn xs ghost" onClick={() => openDrawer(d)}>Sửa</button>
                          <button type="button" className="btn xs danger" onClick={() => removeDept(d)}>Xóa</button>
                        </div>
                      </td>
                    </tr>
                  ))}
                  {rows.length === 0 && <tr><td colSpan={7} className="muted center" style={{ padding: 24 }}>Chưa có phòng ban phù hợp.</td></tr>}
                </tbody>
              </table>
            </div>
            <DataTablePager page={page} pageSize={pageSize} totalCount={totalCount} onPageChange={setPage}
              onPageSizeChange={ps => { setPageSize(ps); setPage(1) }} />
          </div>
        </>
      )}

      <DetailDrawer open={Boolean(openDept)} onClose={() => setOpenDept(null)}
        badge={openDept && <span className="detail-code-pill">{openDept.code}</span>}
        title={openDept?.name || ''} subtitle={openDept ? `${openDept.headcount} nhân sự · Trung tâm chi phí ${openDept.costCenterCode || 'Chưa gán'}` : ''}
        footer={openDept && (
          <>
            <button type="button" className="btn danger sm" onClick={() => removeDept(openDept)}>Xóa phòng ban</button>
            <div style={{ display: 'flex', gap: 8 }}>
              <button type="button" className="btn gray sm" onClick={() => setOpenDept(null)}>Đóng</button>
              <button type="button" className="btn sm" onClick={saveEdit}>Lưu cập nhật</button>
            </div>
          </>
        )}>
        {editDept && (
          <div className="detail-section">
            <div className="detail-section-head">Thông tin & Định biên Phòng ban</div>
            <div style={{ padding: 14 }} className="form-grid">
              <Field label="Mã PB"><input value={editDept.code} onChange={e => setEditDept({ ...editDept, code: e.target.value })} /></Field>
              <Field label="Tên phòng ban"><input value={editDept.name} onChange={e => setEditDept({ ...editDept, name: e.target.value })} /></Field>
              <Field label="Trực thuộc">
                <select value={editDept.parentDepartmentId} onChange={e => setEditDept({ ...editDept, parentDepartmentId: e.target.value })}>
                  <option value="">— Cấp gốc —</option>
                  {allDepts.filter(x => x.id !== editDept.id).map(d => <option key={d.id} value={d.id}>{d.code} · {d.name}</option>)}
                </select>
              </Field>
              <Field label="Trưởng bộ phận">
                <select value={editDept.managerEmployeeId} onChange={e => setEditDept({ ...editDept, managerEmployeeId: e.target.value })}>
                  <option value="">— Chưa gán —</option>
                  {emps.map(e => <option key={e.id} value={e.id}>{e.code} · {e.fullName}</option>)}
                </select>
              </Field>
              <Field label="Trung tâm chi phí"><input value={editDept.costCenterCode} onChange={e => setEditDept({ ...editDept, costCenterCode: e.target.value })} /></Field>
              <Field label="Định biên quân số"><input type="number" value={editDept.budgetHeadcount} onChange={e => setEditDept({ ...editDept, budgetHeadcount: e.target.value })} /></Field>
            </div>
          </div>
        )}
        <div className="detail-section">
          <div className="detail-section-head">Nhân sự trực thuộc ({deptEmps.length})</div>
          <div className="table-wrap" style={{ border: 'none' }}>
            <table><tbody>
              {deptEmps.map(e => <tr key={e.id}><td className="mono">{e.code}</td><td><b>{e.fullName}</b><div className="muted">{e.position || '—'}</div></td><td className="right"><Badge text={e.statusText} css={e.statusCss} /></td></tr>)}
              {deptEmps.length === 0 && <tr><td className="muted center" style={{ padding: 16 }}>Chưa có nhân viên trong phòng ban này.</td></tr>}
            </tbody></table>
          </div>
        </div>
      </DetailDrawer>
    </section>
  )
}

export function OrgsPage({ onOrgSwitched }) {
  const [items, setItems] = useState([])
  const [name, setName] = useState('')
  const [editItem, setEditItem] = useState(null)
  const [msg, setMsg] = useState(null)

  const load = () => api.orgs().then(r => setItems(r.data?.items || [])).catch(e => setMsg({ ok: false, text: e.message }))
  useEffect(() => { load() }, [])

  useVinaPageExport({
    screenKey: 'hr-orgs',
    title: 'Đơn vị & Pháp nhân Multi-Tenant',
    onExportExcel: () => exportCurrentTable(
      'xlsx',
      'Đơn vị & Pháp nhân Multi-Tenant',
      ['Tên đơn vị', 'MST', 'Địa chỉ', 'Mã đơn vị', 'Ngày tạo', 'Trạng thái'],
      (items || []).map(o => [o.name || '', o.taxCode || 'Chưa gán', o.address || 'Chưa gán', o.apiKey || '', fmtDate(o.createdAt), o.current ? 'Đang chọn' : 'Khả dụng']),
      'DonVi'
    ),
    onExportPdf: () => exportCurrentTable(
      'pdf',
      'DANH SÁCH ĐƠN VỊ & PHÁP NHÂN',
      ['Tên đơn vị', 'MST', 'Địa chỉ', 'Mã đơn vị', 'Ngày tạo', 'Trạng thái'],
      (items || []).map(o => [o.name || '', o.taxCode || 'Chưa gán', o.address || 'Chưa gán', o.apiKey || '', fmtDate(o.createdAt), o.current ? 'Đang chọn' : 'Khả dụng'])
    )
  }, [items])

  const create = async (switchTo = true) => {
    if (!name.trim()) { setMsg({ ok: false, text: 'Cần nhập tên đơn vị / pháp nhân.' }); return }
    try {
      const r = await api.createOrg({ name: name.trim(), switchTo })
      setName('')
      setMsg({ ok: true, text: `Đã tạo đơn vị "${r.data.name}"` + (switchTo ? ' và chuyển sang đơn vị mới.' : '.') })
      await load()
      if (switchTo && onOrgSwitched) onOrgSwitched()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const switchOrg = async (org) => {
    try {
      await api.switchOrg({ orgId: org.id })
      setMsg({ ok: true, text: `Đã chuyển sang đơn vị "${org.Name || org.name}".` })
      await load()
      if (onOrgSwitched) onOrgSwitched()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const resetDefault = async () => {
    try {
      await api.resetOrg()
      setMsg({ ok: true, text: 'Đã khôi phục đơn vị mặc định VinaCore HR.' })
      await load()
      if (onOrgSwitched) onOrgSwitched()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const saveEdit = async () => {
    try {
      const { id, ...body } = editItem
      await api.updateOrg(id, { ...body, parentOrgId: body.parentOrgId || null })
      setEditItem(null)
      setMsg({ ok: true, text: 'Đã cập nhật hồ sơ pháp nhân.' })
      await load()
      if (onOrgSwitched) onOrgSwitched()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  return (
    <>
      <div className="toolbar">
        <div>
          <h1>Quản lý Đơn vị & Chuyển đổi Pháp nhân (Multi-Tenant)</h1>
          <div className="muted">Tạo công ty / chi nhánh hạch toán độc lập và chuyển đổi tức thì giữa các đơn vị.</div>
        </div>
        <div className="sp" />
        <button type="button" className="btn ghost sm" onClick={resetDefault}>Về đơn vị mặc định</button>
      </div>
      <Flash msg={msg} onClose={() => setMsg(null)} />

      <div className="card">
        <div className="form-grid" style={{ alignItems: 'end' }}>
          <Field label="Tên đơn vị / pháp nhân mới *">
            <input value={name} onChange={e => setName(e.target.value)} placeholder="VD: Chi nhánh Miền Bắc - Công ty ABC" />
          </Field>
          <div><button type="button" className="btn" onClick={() => create(true)} style={{ width: '100%' }}>+ Tạo & Chuyển sang đơn vị mới</button></div>
        </div>
      </div>

      <div className="card" style={{ padding: 0 }}>
        <div className="table-wrap">
          <table>
            <thead><tr><th>Tên đơn vị</th><th>MST</th><th>Địa chỉ</th><th>Loại / Cha</th><th>Mã đơn vị</th><th>Ngày tạo</th><th>Trạng thái</th><th className="right">Thao tác</th></tr></thead>
            <tbody>
              {items.map(o => (
                <tr key={o.id}>
                  <td><b>{o.name}</b></td>
                  <td className="mono">{o.taxCode || 'Chưa gán'}</td>
                  <td>{o.address || 'Chưa gán'}</td>
                  <td>{({ company: 'Công ty', subsidiary: 'Công ty con', branch: 'Chi nhánh', representative_office: 'VPĐD' })[o.entityType] || '—'}{o.parentOrgId ? ` · thuộc ${(items.find(x => x.id === o.parentOrgId) || {}).name || '?'}` : ''}</td>
                  <td className="mono">{o.apiKey || '••••••••'}</td>
                  <td>{fmtDate(o.createdAt)}</td>
                  <td>{o.current ? <Badge text="Đang chọn" css="success" /> : <Badge text="Khả dụng" css="secondary" />}</td>
                  <td className="right">
                    <div style={{ display: 'inline-flex', gap: 6 }}>
                      {!o.current && <button type="button" className="btn xs" onClick={() => switchOrg(o)}>Chuyển sang</button>}
                      <button type="button" className="btn xs ghost" onClick={() => setEditItem({ id: o.id, name: o.name || '', taxCode: o.taxCode || '', businessRegNo: o.businessRegNo || '', address: o.address || '', legalRepresentative: o.legalRepresentative || '', entityType: o.entityType || '', logoUrl: o.logoUrl || '', parentOrgId: o.parentOrgId || '' })}>Hồ sơ pháp nhân</button>
                    </div>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>

      {editItem && (
        <Modal title="Hồ sơ pháp nhân" onClose={() => setEditItem(null)}
          footer={<><button type="button" className="btn gray sm" onClick={() => setEditItem(null)}>Hủy</button><button type="button" className="btn sm" onClick={saveEdit}>Lưu</button></>}>
          <Field label="Tên đơn vị *"><input value={editItem.name} onChange={e => setEditItem({ ...editItem, name: e.target.value })} /></Field>
          <Field label="Loại pháp nhân">
            <select value={editItem.entityType} onChange={e => setEditItem({ ...editItem, entityType: e.target.value })}>
              <option value="">— Chưa chọn —</option>
              <option value="company">Công ty (pháp nhân độc lập)</option>
              <option value="subsidiary">Công ty con</option>
              <option value="branch">Chi nhánh</option>
              <option value="representative_office">Văn phòng đại diện</option>
            </select>
          </Field>
          <Field label="Pháp nhân cha / công ty mẹ">
            <select value={editItem.parentOrgId} onChange={e => setEditItem({ ...editItem, parentOrgId: e.target.value })}>
              <option value="">— Không có (cấp cao nhất) —</option>
              {items.filter(x => x.id !== editItem.id).map(x => <option key={x.id} value={x.id}>{x.name}</option>)}
            </select>
          </Field>
          <Field label="Mã số thuế (MST)"><input value={editItem.taxCode} onChange={e => setEditItem({ ...editItem, taxCode: e.target.value })} placeholder="0123456789 hoặc 0123456789-001" /></Field>
          <Field label="Mã số ĐKKD"><input value={editItem.businessRegNo} onChange={e => setEditItem({ ...editItem, businessRegNo: e.target.value })} /></Field>
          <Field label="Người đại diện pháp luật"><input value={editItem.legalRepresentative} onChange={e => setEditItem({ ...editItem, legalRepresentative: e.target.value })} /></Field>
          <Field label="Địa chỉ trụ sở"><input value={editItem.address} onChange={e => setEditItem({ ...editItem, address: e.target.value })} /></Field>
          <Field label="Logo (URL https)"><input value={editItem.logoUrl} onChange={e => setEditItem({ ...editItem, logoUrl: e.target.value })} placeholder="https://..." /></Field>
        </Modal>
      )}
    </>
  )
}

export function StatutoryPoliciesPage() {
  const [rows, setRows] = useState([])
  const [editing, setEditing] = useState(null)
  const [msg, setMsg] = useState(null)

  const load = () => api.statutoryPolicies().then(r => setRows(r.data || [])).catch(e => setMsg({ ok: false, text: e.message }))
  useEffect(() => { load() }, [])

  useVinaPageExport({
    screenKey: 'hr-statutory-policies',
    title: 'Tham số Pháp quy BHXH & Thuế TNCN 2026',
    onExportExcel: () => exportCurrentTable(
      'xlsx',
      'Tham số Pháp quy BHXH & Thuế TNCN 2026',
      ['Tên chính sách', 'Hiệu lực từ', 'Mức tham chiếu', 'Trần BHXH', 'LTT Vùng I', 'LTT Vùng IV', 'Giảm trừ BT', 'Giảm trừ NPT', 'Trạng thái'],
      (rows || []).map(r => [r.policyName || '', fmtDate(r.effectiveFrom), Number(r.referenceBaseAmount || 0), Number(r.referenceBaseAmount || 0) * Number(r.bhxhCapMultiplier || 20), Number(r.minWageRegion1 || 0), Number(r.minWageRegion4 || 0), Number(r.personalDeduction || 0), Number(r.dependentDeduction || 0), r.isActive ? 'Đang áp dụng' : 'Lưu trữ']),
      'DinhMuc2026'
    ),
    onExportPdf: () => exportCurrentTable(
      'pdf',
      'THAM SỐ PHÁP QUY BHXH & THUẾ TNCN 2026',
      ['Tên chính sách', 'Hiệu lực', 'Tham chiếu / Trần BH', 'Vùng I / IV', 'Giảm trừ BT / NPT', 'Trạng thái'],
      (rows || []).map(r => [r.policyName || '', fmtDate(r.effectiveFrom), `${fmtMoney(r.referenceBaseAmount)} (${fmtMoney(r.referenceBaseAmount * r.bhxhCapMultiplier)})`, `${fmtMoney(r.minWageRegion1)} / ${fmtMoney(r.minWageRegion4)}`, `${fmtMoney(r.personalDeduction)} / ${fmtMoney(r.dependentDeduction)}`, r.isActive ? 'Đang áp dụng' : 'Lưu trữ'])
    )
  }, [rows])

  const save = async () => {
    try {
      await api.saveStatutoryPolicy({
        ...editing,
        referenceBaseAmount: Number(editing.referenceBaseAmount),
        bhxhCapMultiplier: Number(editing.bhxhCapMultiplier),
        minWageRegion1: Number(editing.minWageRegion1),
        minWageRegion2: Number(editing.minWageRegion2),
        minWageRegion3: Number(editing.minWageRegion3),
        minWageRegion4: Number(editing.minWageRegion4),
        personalDeduction: Number(editing.personalDeduction),
        dependentDeduction: Number(editing.dependentDeduction),
        mealTaxExemptLimit: Number(editing.mealTaxExemptLimit)
      })
      setEditing(null)
      setMsg({ ok: true, text: 'Đã lưu tham số BHXH & Thuế TNCN.' })
      load()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  return (
    <>
      <div className="toolbar">
        <div>
          <h1>Tham số Pháp quy BHXH 41/2024 &amp; Thuế TNCN VN 2026</h1>
          <div className="muted">Cấu hình mức tham chiếu 2.340.000đ, trần BHXH 20×, Lương tối thiểu Vùng I–IV (NĐ 74/2024) và giảm trừ gia cảnh.</div>
        </div>
        <div className="sp" />
        <button type="button" className="btn sm" onClick={() => setEditing({
          id: 0, policyName: 'Chính sách BHXH & TNCN mới', effectiveFrom: '2026-01-01',
          referenceBaseAmount: 2340000, bhxhCapMultiplier: 20,
          minWageRegion1: 4960000, minWageRegion2: 4410000, minWageRegion3: 3860000, minWageRegion4: 3450000,
          personalDeduction: 11000000, dependentDeduction: 4400000, mealTaxExemptLimit: 730000, isActive: true
        })}>+ Thêm phiên bản</button>
      </div>
      <Flash msg={msg} onClose={() => setMsg(null)} />
      <div className="card" style={{ padding: 0 }}>
        <div className="table-wrap">
          <table>
            <thead>
              <tr>
                <th>Tên chính sách</th><th>Hiệu lực từ</th><th className="right">Mức tham chiếu / Trần BHXH</th>
                <th className="right">LTT Vùng I / IV</th><th className="right">Giảm trừ BT / NPT</th><th>Trạng thái</th><th className="right">Thao tác</th>
              </tr>
            </thead>
            <tbody>
              {rows.map(r => (
                <tr key={r.id}>
                  <td><b>{r.policyName}</b></td>
                  <td className="mono">{fmtDate(r.effectiveFrom)}</td>
                  <td className="right tnum">{fmtMoney(r.referenceBaseAmount)} (Trần {fmtMoney(r.referenceBaseAmount * r.bhxhCapMultiplier)})</td>
                  <td className="right tnum">{fmtMoney(r.minWageRegion1)} / {fmtMoney(r.minWageRegion4)}</td>
                  <td className="right tnum">{fmtMoney(r.personalDeduction)} / {fmtMoney(r.dependentDeduction)}</td>
                  <td><Badge text={r.isActive ? 'Đang áp dụng' : 'Lưu trữ'} css={r.isActive ? 'success' : 'secondary'} /></td>
                  <td className="right"><button type="button" className="btn xs ghost" onClick={() => setEditing({ ...r, effectiveFrom: String(r.effectiveFrom).slice(0, 10) })}>Sửa</button></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>
      {editing && (
        <Modal wide title="Cấu hình Tham số Bảo hiểm & Thuế TNCN" onClose={() => setEditing(null)}
          footer={<><button type="button" className="btn gray sm" onClick={() => setEditing(null)}>Hủy</button><button type="button" className="btn sm" onClick={save}>Lưu cấu hình</button></>}>
          <div className="form-grid">
            <Field label="Tên chính sách *"><input value={editing.policyName} onChange={e => setEditing({ ...editing, policyName: e.target.value })} /></Field>
            <Field label="Ngày hiệu lực"><input type="date" value={editing.effectiveFrom} onChange={e => setEditing({ ...editing, effectiveFrom: e.target.value })} /></Field>
            <Field label="Mức tham chiếu (VNĐ)"><input type="number" value={editing.referenceBaseAmount} onChange={e => setEditing({ ...editing, referenceBaseAmount: e.target.value })} /></Field>
            <Field label="Hệ số trần BHXH (×)"><input type="number" value={editing.bhxhCapMultiplier} onChange={e => setEditing({ ...editing, bhxhCapMultiplier: e.target.value })} /></Field>
            <Field label="LTT Vùng I"><input type="number" value={editing.minWageRegion1} onChange={e => setEditing({ ...editing, minWageRegion1: e.target.value })} /></Field>
            <Field label="LTT Vùng II"><input type="number" value={editing.minWageRegion2} onChange={e => setEditing({ ...editing, minWageRegion2: e.target.value })} /></Field>
            <Field label="LTT Vùng III"><input type="number" value={editing.minWageRegion3} onChange={e => setEditing({ ...editing, minWageRegion3: e.target.value })} /></Field>
            <Field label="LTT Vùng IV"><input type="number" value={editing.minWageRegion4} onChange={e => setEditing({ ...editing, minWageRegion4: e.target.value })} /></Field>
            <Field label="Giảm trừ bản thân"><input type="number" value={editing.personalDeduction} onChange={e => setEditing({ ...editing, personalDeduction: e.target.value })} /></Field>
            <Field label="Giảm trừ NPT"><input type="number" value={editing.dependentDeduction} onChange={e => setEditing({ ...editing, dependentDeduction: e.target.value })} /></Field>
          </div>
        </Modal>
      )}
    </>
  )
}
