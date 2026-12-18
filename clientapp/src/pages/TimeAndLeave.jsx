import React, { useEffect, useState } from 'react'
import { api, exportCurrentTable, fmtDate, fmtMoney, LEAVETYPES, LEAVESESSIONS, LSTATUS, OTTYPES, OTSTATUS, vnPeriodIso, vnTodayIso } from '../api'
import { Badge, DataTablePager, DetailDrawer, Field, Flash, Icon, Modal, ShiftConflictAlert, WorkflowStepper } from '../components/EnterprisePrimitives'
import { VinaFloatingBulkBar, useVinaPageExport } from '../vinacore-ui/index.js'

function buildVnUtcWindow(fromIso, toIso, startTime = '08:00', endTime = '17:30') {
  const f = fromIso || vnTodayIso()
  const t = toIso || f
  const startUtc = new Date(`${f}T${startTime}:00+07:00`).toISOString()
  const endDateObj = new Date(`${t}T${endTime}:00+07:00`)
  if (endTime <= startTime) endDateObj.setDate(endDateObj.getDate() + 1)
  return { startUtc, endUtc: endDateObj.toISOString() }
}

export function Attendance() {
  const [emps, setEmps] = useState([])
  const [empTotal, setEmpTotal] = useState(0)
  const [empPage, setEmpPage] = useState(1)
  const [empPageSize, setEmpPageSize] = useState(15)
  const [attAll, setAttAll] = useState([])
  const [attLog, setAttLog] = useState([])
  const [attTotal, setAttTotal] = useState(0)
  const [attPage, setAttPage] = useState(1)
  const [attPageSize, setAttPageSize] = useState(15)
  const [shifts, setShifts] = useState([])
  const [schedules, setSchedules] = useState([])
  const [schTotal, setSchTotal] = useState(0)
  const [schPage, setSchPage] = useState(1)
  const [schPageSize, setSchPageSize] = useState(15)
  const [allEmps, setAllEmps] = useState([])
  const [showShiftModal, setShowShiftModal] = useState(false)
  const [showAssignModal, setShowAssignModal] = useState(false)
  const [sum, setSum] = useState(null)
  const [tab, setTab] = useState('today')
  const [msg, setMsg] = useState(null)
  const [openEmp, setOpenEmp] = useState(null)
  const period = vnPeriodIso()
  const today = vnTodayIso()

  const loadToday = (p = empPage, ps = empPageSize) => {
    api.employees({ page: p, pageSize: ps }).then(r => {
      const d = r.data
      if (d?.items) { setEmps(d.items); setEmpTotal(d.totalCount); setEmpPage(d.page) }
      else { setEmps(d || []); setEmpTotal((d || []).length) }
    }).catch(e => setMsg({ ok: false, text: e.message }))
  }

  const loadLog = (p = attPage, ps = attPageSize) => {
    api.attendances({ period, page: p, pageSize: ps }).then(r => {
      const d = r.data
      if (d?.items) { setAttLog(d.items); setAttTotal(d.totalCount); setAttPage(d.page) }
      else { setAttLog(d || []); setAttTotal((d || []).length) }
    }).catch(e => setMsg({ ok: false, text: e.message }))
  }

  const loadShifts = () => {
    api.shifts().then(r => setShifts(r.data || [])).catch(e => setMsg({ ok: false, text: e.message }))
    api.employees().then(r => setAllEmps(r.data || [])).catch(() => {})
  }

  const loadSchedules = (p = schPage, ps = schPageSize) => {
    api.shiftSchedules({ period, page: p, pageSize: ps }).then(r => {
      const d = r.data
      if (d?.items) { setSchedules(d.items); setSchTotal(d.totalCount); setSchPage(d.page) }
      else { setSchedules(d || []); setSchTotal((d || []).length) }
    }).catch(e => setMsg({ ok: false, text: e.message }))
  }

  const loadSummary = () => {
    api.attendances({ period }).then(r => setAttAll(r.data || [])).catch(e => setMsg({ ok: false, text: e.message }))
    api.attSummary(period).then(r => setSum(r.data)).catch(e => setMsg({ ok: false, text: e.message }))
  }

  useEffect(() => { loadToday(empPage, empPageSize) }, [empPage, empPageSize])
  useEffect(() => { loadLog(attPage, attPageSize) }, [attPage, attPageSize])
  useEffect(() => { loadSchedules(schPage, schPageSize) }, [schPage, schPageSize])
  useEffect(() => { loadSummary(); loadShifts() }, [])

  const todayOf = (id) => attAll.find(a => a.employeeId === id && a.workDate === today)
  const refreshAll = () => { loadToday(empPage, empPageSize); loadLog(attPage, attPageSize); loadSummary(); loadShifts(); loadSchedules(schPage, schPageSize) }
  const ci = async (id) => { try { const r = await api.checkIn(id); setMsg({ ok: true, text: r.data.msg }); refreshAll() } catch (e) { setMsg({ ok: false, text: e.message }) } }
  const co = async (id) => { try { const r = await api.checkOut(id); setMsg({ ok: true, text: r.data.msg }); refreshAll() } catch (e) { setMsg({ ok: false, text: e.message }) } }
  const delShift = async (id) => {
    if (!window.confirm('Ngừng/xóa ca làm việc này?')) return
    try { const r = await api.deleteShift(id); setMsg({ ok: true, text: r.data.msg }); loadShifts() } catch (e) { setMsg({ ok: false, text: e.message }) }
  }
  const ST = ['Đúng giờ', 'Đi muộn', 'Vắng', 'Nghỉ phép']
  const STCSS = ['success', 'warning', 'danger', 'info']
  const hm = (s) => s ? new Date(s).toLocaleTimeString('vi-VN', { hour: '2-digit', minute: '2-digit' }) : '—'

  useVinaPageExport({
    screenKey: `hr-attendance-${tab}`,
    title: tab === 'log'
      ? `Nhật ký Chấm công Tháng ${period}`
      : tab === 'shifts'
        ? `Ca làm việc & Lịch Phân ca Kỳ ${period}`
        : `Chấm công Hôm nay (${today})`,
    onExportExcel: () => {
      if (tab === 'log') {
        return exportCurrentTable(
          'xlsx',
          `Nhật ký Chấm công Tháng ${period}`,
          ['Ngày công', 'Nhân viên', 'Giờ vào', 'Giờ ra', 'Giờ công', 'Đi trễ (phút)', 'Trạng thái', 'Ghi chú'],
          (attLog || []).map(a => [a.workDate || '', a.employeeName || '', hm(a.checkIn), hm(a.checkOut), a.workHours || 0, a.lateMinutes || 0, ST[a.status] || '', a.note || '']),
          'NhatKyCong'
        )
      }
      if (tab === 'shifts') {
        return exportCurrentTable(
          'xlsx',
          `Lịch Phân ca Nhân viên Kỳ ${period}`,
          ['Ngày', 'Mã NV', 'Nhân viên', 'Phòng ban', 'Ca áp dụng', 'Khung giờ', 'Loại ngày'],
          (schedules || []).map(sc => [sc.workDate || '', sc.employeeCode || '', sc.employeeName || '', sc.dept || '', `${sc.shiftCode} · ${sc.shiftName}`, sc.shiftTime || '', sc.isDayOff ? 'Nghỉ tuần' : 'Làm việc']),
          'LichPhanCa'
        )
      }
      return exportCurrentTable(
        'xlsx',
        `Chấm công Hôm nay (${today})`,
        ['Mã NV', 'Nhân viên', 'Phòng ban', 'Giờ vào', 'Giờ ra', 'Giờ công', 'Đi trễ (phút)', 'Trạng thái'],
        (emps || []).map(e => {
          const a = todayOf(e.id)
          return [e.code || '', e.fullName || '', e.dept || '', hm(a?.checkIn), hm(a?.checkOut), a?.workHours || 0, a?.lateMinutes || 0, a ? ST[a.status] : 'Chưa chấm']
        }),
        'ChamCongHomNay'
      )
    },
    onExportPdf: () => {
      if (tab === 'log') {
        return exportCurrentTable(
          'pdf',
          `NHẬT KÝ CHẤM CÔNG THÁNG ${period}`,
          ['Ngày công', 'Nhân viên', 'Giờ vào', 'Giờ ra', 'Giờ công', 'Đi trễ', 'Trạng thái'],
          (attLog || []).map(a => [a.workDate || '', a.employeeName || '', hm(a.checkIn), hm(a.checkOut), String(a.workHours || 0), `${a.lateMinutes || 0}p`, ST[a.status] || ''])
        )
      }
      if (tab === 'shifts') {
        return exportCurrentTable(
          'pdf',
          `LỊCH PHÂN CA NHÂN VIÊN KỲ ${period}`,
          ['Ngày', 'Mã NV', 'Nhân viên', 'Phòng ban', 'Ca áp dụng', 'Khung giờ', 'Trạng thái'],
          (schedules || []).map(sc => [sc.workDate || '', sc.employeeCode || '', sc.employeeName || '', sc.dept || '', `${sc.shiftCode} · ${sc.shiftName}`, sc.shiftTime || '', sc.isDayOff ? 'Nghỉ tuần' : 'Làm việc'])
        )
      }
      return exportCurrentTable(
        'pdf',
        `CHẤM CÔNG HÔM NAY (${today})`,
        ['Mã NV', 'Nhân viên', 'Phòng ban', 'Giờ vào', 'Giờ ra', 'Giờ công', 'Trạng thái'],
        (emps || []).map(e => {
          const a = todayOf(e.id)
          return [e.code || '', e.fullName || '', e.dept || '', hm(a?.checkIn), hm(a?.checkOut), String(a?.workHours || '—'), a ? ST[a.status] : 'Chưa chấm']
        })
      )
    }
  }, [tab, emps, attAll, attLog, schedules, period, today])

  return (
    <>
      <div className="toolbar">
        <div>
          <h1>Chấm công &amp; Ca làm việc (UTC+7) — Kỳ {period}</h1>
          <div className="muted">Chấm công vào/ra theo ca phân lịch, tính phút đi muộn/về sớm theo WorkShift &amp; phân ca hàng loạt.</div>
        </div>
        <div className="sp" />
        <button type="button" className="btn ghost sm" onClick={() => setShowShiftModal(true)}>+ Thêm Ca</button>
        <button type="button" className="btn sm" onClick={() => setShowAssignModal(true)}>+ Phân ca</button>
      </div>
      {sum && (
        <div className="kpi-grid">
          <div className="kpi"><div className="kpi-label">Đúng giờ</div><div className="kpi-val" style={{ color: 'var(--ok)' }}>{sum.present}</div></div>
          <div className="kpi"><div className="kpi-label">Đi muộn</div><div className="kpi-val" style={{ color: 'var(--warn)' }}>{sum.late}</div></div>
          <div className="kpi"><div className="kpi-label">Vắng mặt</div><div className="kpi-val" style={{ color: 'var(--err)' }}>{sum.absent}</div></div>
          <div className="kpi"><div className="kpi-label">Số ca đang áp dụng</div><div className="kpi-val">{shifts.length}</div><div className="kpi-sub"><span>Lịch phân ca kỳ {period}: {schTotal}</span></div></div>
        </div>
      )}
      <Flash msg={msg} onClose={() => setMsg(null)} />

      <div className="hr-tabs">
        <button type="button" className={`hr-tab ${tab === 'today' ? 'active' : ''}`} onClick={() => setTab('today')}>Chấm công hôm nay ({today})</button>
        <button type="button" className={`hr-tab ${tab === 'log' ? 'active' : ''}`} onClick={() => setTab('log')}>Nhật ký công tháng ({attTotal})</button>
        <button type="button" className={`hr-tab ${tab === 'shifts' ? 'active' : ''}`} onClick={() => setTab('shifts')}>Ca làm việc &amp; Phân ca ({shifts.length})</button>
      </div>

      {tab === 'today' ? (
        <div className="card" style={{ padding: 0 }}>
          <div className="table-wrap">
            <table>
              <thead><tr><th>Mã</th><th>Nhân viên</th><th>Phòng ban</th><th>Giờ vào</th><th>Giờ ra</th><th className="right">Giờ công</th><th>Trạng thái</th><th className="right">Thao tác</th></tr></thead>
              <tbody>
                {emps.map(e => {
                  const a = todayOf(e.id)
                  return (
                    <tr key={e.id} className="clickable" onClick={() => setOpenEmp(e)}>
                      <td className="mono">{e.code}</td><td><b>{e.fullName}</b></td><td>{e.dept || '—'}</td>
                      <td className="mono">{hm(a?.checkIn)}</td><td className="mono">{hm(a?.checkOut)}</td>
                      <td className="right tnum">{a?.workHours || '—'}</td>
                      <td>
                        {a ? (
                          <div style={{ display: 'inline-flex', gap: 6, alignItems: 'center', flexWrap: 'wrap' }}>
                            <Badge text={ST[a.status]} css={STCSS[a.status]} />
                            {a.lateMinutes > 0 && <span className="muted mono" style={{ fontSize: 11 }}>+{a.lateMinutes}p trễ</span>}
                          </div>
                        ) : <span className="muted">Chưa chấm</span>}
                      </td>
                      <td className="right" onClick={ev => ev.stopPropagation()}>
                        {!a?.checkIn ? <button type="button" className="btn xs" onClick={() => ci(e.id)}>Chấm vào</button>
                          : !a?.checkOut ? <button type="button" className="btn xs gray" onClick={() => co(e.id)}>Chấm ra</button>
                          : <Badge text="Hoàn tất" css="success" />}
                      </td>
                    </tr>
                  )
                })}
              </tbody>
            </table>
          </div>
          <DataTablePager page={empPage} pageSize={empPageSize} totalCount={empTotal} onPageChange={setEmpPage}
            onPageSizeChange={ps => { setEmpPageSize(ps); setEmpPage(1) }} />
        </div>
      ) : tab === 'log' ? (
        <div className="card" style={{ padding: 0 }}>
          <div className="table-wrap">
            <table>
              <thead><tr><th>Ngày công</th><th>Nhân viên</th><th>Giờ vào</th><th>Giờ ra</th><th className="right">Giờ công</th><th className="right">Đi trễ</th><th>Trạng thái</th><th>Ghi chú</th></tr></thead>
              <tbody>
                {attLog.map(a => (
                  <tr key={a.id}>
                    <td className="mono">{a.workDate}</td><td><b>{a.employeeName}</b></td>
                    <td className="mono">{hm(a.checkIn)}</td><td className="mono">{hm(a.checkOut)}</td>
                    <td className="right tnum">{a.workHours}</td>
                    <td className="right tnum muted">{a.lateMinutes > 0 ? `${a.lateMinutes}p` : '0p'}</td>
                    <td><Badge text={ST[a.status]} css={STCSS[a.status]} /></td>
                    <td className="muted">{a.note || '—'}</td>
                  </tr>
                ))}
                {attLog.length === 0 && <tr><td colSpan={8} className="muted center" style={{ padding: 24 }}>Chưa có dữ liệu công.</td></tr>}
              </tbody>
            </table>
          </div>
          <DataTablePager page={attPage} pageSize={attPageSize} totalCount={attTotal} onPageChange={setAttPage}
            onPageSizeChange={ps => { setAttPageSize(ps); setAttPage(1) }} />
        </div>
      ) : (
        <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
          <div className="card" style={{ padding: 0 }}>
            <div className="card-header" style={{ padding: '12px 16px', marginBottom: 0 }}>
              <h2 className="card-title">Danh mục Ca làm việc chuẩn</h2>
              <button type="button" className="btn xs" onClick={() => setShowShiftModal(true)}>+ Tạo ca mới</button>
            </div>
            <div className="table-wrap">
              <table>
                <thead><tr><th>Mã ca</th><th>Tên ca</th><th>Khung giờ</th><th className="right">Nghỉ trưa</th><th className="right">Giờ chuẩn</th><th className="right">Ân hạn trễ</th><th>Ca đêm</th><th className="right">Thao tác</th></tr></thead>
                <tbody>
                  {shifts.map(s => (
                    <tr key={s.id}>
                      <td className="mono"><b>{s.code}</b></td><td><b>{s.name}</b></td>
                      <td className="mono">{s.startTime} – {s.endTime}</td>
                      <td className="right tnum">{s.breakMinutes} phút</td>
                      <td className="right tnum">{s.standardHours}h</td>
                      <td className="right tnum">{s.graceLateMinutes} phút</td>
                      <td>{s.isOvernight ? <Badge text="Ca đêm +30%" css="info" /> : <span className="muted">Ngày</span>}</td>
                      <td className="right"><button type="button" className="btn xs ghost" onClick={() => delShift(s.id)}>Xóa</button></td>
                    </tr>
                  ))}
                  {shifts.length === 0 && <tr><td colSpan={8} className="muted center" style={{ padding: 20 }}>Chưa có ca làm việc.</td></tr>}
                </tbody>
              </table>
            </div>
          </div>

          <div className="card" style={{ padding: 0 }}>
            <div className="card-header" style={{ padding: '12px 16px', marginBottom: 0 }}>
              <h2 className="card-title">Lịch phân ca nhân viên — Kỳ {period} ({schTotal})</h2>
              <button type="button" className="btn xs" onClick={() => setShowAssignModal(true)}>+ Phân ca hàng loạt</button>
            </div>
            <div className="table-wrap">
              <table>
                <thead><tr><th>Ngày</th><th>Mã NV</th><th>Nhân viên</th><th>Phòng ban</th><th>Ca áp dụng</th><th>Khung giờ</th><th>Trạng thái</th></tr></thead>
                <tbody>
                  {schedules.map(sc => (
                    <tr key={sc.id}>
                      <td className="mono">{sc.workDate}</td><td className="mono">{sc.employeeCode}</td>
                      <td><b>{sc.employeeName}</b></td><td>{sc.dept}</td>
                      <td><b>{sc.shiftCode}</b> · {sc.shiftName}</td>
                      <td className="mono">{sc.shiftTime}</td>
                      <td>{sc.isDayOff ? <Badge text="Nghỉ tuần" css="secondary" /> : <Badge text="Làm việc" css="success" />}</td>
                    </tr>
                  ))}
                  {schedules.length === 0 && <tr><td colSpan={7} className="muted center" style={{ padding: 20 }}>Chưa có lịch phân ca trong kỳ này.</td></tr>}
                </tbody>
              </table>
            </div>
            <DataTablePager page={schPage} pageSize={schPageSize} totalCount={schTotal} onPageChange={setSchPage}
              onPageSizeChange={ps => { setSchPageSize(ps); setSchPage(1) }} />
          </div>
        </div>
      )}

      {showShiftModal && <WorkShiftModal onClose={() => setShowShiftModal(false)} onSaved={() => { setShowShiftModal(false); setMsg({ ok: true, text: 'Đã lưu ca làm việc mới.' }); loadShifts() }} />}
      {showAssignModal && <BulkAssignShiftModal shifts={shifts} emps={allEmps} onClose={() => setShowAssignModal(false)} onSaved={txt => { setShowAssignModal(false); setMsg({ ok: true, text: txt }); loadSchedules(1, schPageSize) }} />}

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
                <tbody>
                  {attAll.filter(x => x.employeeId === openEmp.id).map(x => (
                    <tr key={x.id}><td className="mono">{x.workDate}</td><td className="mono">{hm(x.checkIn)}</td><td className="mono">{hm(x.checkOut)}</td><td className="right tnum">{x.workHours}</td><td><Badge text={ST[x.status]} css={STCSS[x.status]} /></td></tr>
                  ))}
                  {attAll.filter(x => x.employeeId === openEmp.id).length === 0 && <tr><td colSpan={5} className="muted center" style={{ padding: 16 }}>Chưa có dữ liệu công tháng này.</td></tr>}
                </tbody>
              </table>
            </div>
          </div>
        )}
      </DetailDrawer>
    </>
  )
}

export function LeaveDrawer({ item, onClose, onApprove, onAdvanceApproval, onCancel }) {
  const [comment, setComment] = useState('')
  const [busyDecision, setBusyDecision] = useState('')
  useEffect(() => { setComment(''); setBusyDecision('') }, [item?.id])
  if (!item) return null
  const stepIdx = item.status === 0 ? 1 : item.status === 3 ? 2 : 3
  const step3Label = item.status === 2 ? 'Đã từ chối' : item.status === 4 ? 'Đã hủy/Thu hồi' : 'Đã duyệt'
  const runDecision = async (decision, fallbackOk, fallbackLevel) => {
    setBusyDecision(decision)
    try {
      if (typeof onAdvanceApproval === 'function') {
        await onAdvanceApproval(item.id, decision, comment)
      } else if (typeof onApprove === 'function') {
        await onApprove(item.id, fallbackOk, fallbackLevel)
      }
    } finally {
      setBusyDecision('')
    }
  }
  const history = Array.isArray(item.approvalHistory) ? item.approvalHistory : []
  return (
    <DetailDrawer open={Boolean(item)} onClose={onClose}
      badge={<span className="detail-code-pill">LEAVE #{item.id}</span>}
      title={`${item.employee} — ${item.type}`}
      subtitle={`${fmtDate(item.fromDate)} → ${fmtDate(item.toDate)} (${item.days} ngày công · ${item.sessionText || 'Cả ngày'})`}
      footer={
        <>
          <div style={{ display: 'flex', gap: 8 }}>
            <button type="button" className="btn gray sm" onClick={onClose}>Đóng</button>
            {(item.status === 0 || item.status === 1 || item.status === 3) && onCancel && (
              <button type="button" className="btn warn sm" onClick={() => onCancel(item.id)}>Hủy / Thu hồi phép</button>
            )}
          </div>
          {(item.status === 0 || item.status === 3) && (
            <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap' }}>
              <button type="button" className="btn danger sm" disabled={!!busyDecision} onClick={() => runDecision('Reject', false, item.status === 0 ? 1 : 2)}>Từ chối</button>
              {typeof onAdvanceApproval === 'function' && (
                <>
                  <button type="button" className="btn ghost sm" disabled={!!busyDecision} onClick={() => runDecision('Return', false, 1)}>Trả lại</button>
                  {item.status === 0 && (
                    <button type="button" className="btn ghost sm" disabled={!!busyDecision} onClick={() => runDecision('Escalate', true, 1)}>Chuyển cấp</button>
                  )}
                </>
              )}
              <button type="button" className="btn success sm" disabled={!!busyDecision} onClick={() => runDecision('Approve', true, item.status === 0 ? 1 : 2)}>
                {item.status === 0 ? 'Duyệt C1 / Tiếp' : 'Duyệt C2 (HR/GĐ)'}
              </button>
            </div>
          )}
        </>
      }>
      <div className="detail-section" style={{ padding: '12px 14px' }}>
        <WorkflowStepper steps={['Gửi đơn', 'Quản lý C1', 'HR/GĐ C2', step3Label]} currentIdx={stepIdx} />
      </div>
      <div className="detail-section">
        <div className="detail-section-head"><span>Chi tiết đơn nghỉ phép</span><Badge text={item.statusText} css={item.statusCss} /></div>
        <div className="detail-kv-grid">
          <div className="detail-kv"><div className="detail-kv-label">Nhân viên</div><div className="detail-kv-val">{item.employee} ({item.employeeCode || '—'})</div></div>
          <div className="detail-kv"><div className="detail-kv-label">Phép năm còn</div><div className="detail-kv-val tnum">{item.annualLeaveDays ?? '—'} ngày</div></div>
          <div className="detail-kv"><div className="detail-kv-label">Ca nghỉ & Ngày công</div><div className="detail-kv-val">{item.sessionText} · <b>{item.days} ngày</b></div></div>
          <div className="detail-kv"><div className="detail-kv-label">Thời gian</div><div className="detail-kv-val">{fmtDate(item.fromDate)} – {fmtDate(item.toDate)}</div></div>
          <div className="detail-kv"><div className="detail-kv-label">Duyệt Cấp 1</div><div className="detail-kv-val">{item.approverL1 || 'Chưa duyệt'}</div></div>
          <div className="detail-kv"><div className="detail-kv-label">Duyệt Cấp 2 (HR)</div><div className="detail-kv-val">{item.approverL2 || 'Chưa duyệt'}</div></div>
          <div className="detail-kv full"><div className="detail-kv-label">Lý do</div><div className="detail-kv-val">{item.reason || 'Không ghi chú'}</div></div>
          {item.rejectReason && (
            <div className="detail-kv full"><div className="detail-kv-label">Ghi chú xử lý / Trả lại</div><div className="detail-kv-val">{item.rejectReason}</div></div>
          )}
        </div>
      </div>
      {(item.status === 0 || item.status === 3) && typeof onAdvanceApproval === 'function' && (
        <div className="detail-section" style={{ padding: '12px 14px' }}>
          <Field label="Nhận xét phê duyệt / Lý do trả lại / Chuyển cấp">
            <input value={comment} onChange={e => setComment(e.target.value)} placeholder="VD: Đồng ý nghỉ phép, đã bàn giao công việc..." />
          </Field>
        </div>
      )}
      {history.length > 0 && (
        <div className="detail-section">
          <div className="detail-section-head"><span>Nhật ký Phê duyệt Đa cấp ({history.length})</span></div>
          <div style={{ padding: '10px 14px', display: 'grid', gap: 8 }}>
            {history.map(h => (
              <div key={h.id} style={{ display: 'flex', justifyContent: 'space-between', gap: 8, paddingBottom: 6, borderBottom: '1px solid #f1f5f9', fontSize: 12.5 }}>
                <div>
                  <b>#{h.stepOrder} · {h.stepName}</b>
                  <div className="muted">{h.actor} ({h.actorRole}){h.comment ? ` — "${h.comment}"` : ''}</div>
                </div>
                <Badge text={h.decision} css={h.decision === 'Reject' ? 'danger' : h.decision === 'Return' ? 'warning' : 'success'} />
              </div>
            ))}
          </div>
        </div>
      )}
    </DetailDrawer>
  )
}

export function Leaves() {
  const [rows, setRows] = useState([])
  const [status, setStatus] = useState('')
  const [q, setQ] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [totalCount, setTotalCount] = useState(0)
  const [msg, setMsg] = useState(null)
  const [show, setShow] = useState(false)
  const [openItem, setOpenItem] = useState(null)
  const [selectedIds, setSelectedIds] = useState([])
  const [bulkBusy, setBulkBusy] = useState(false)

  const load = (p = page, ps = pageSize) => {
    api.leaves({ status: status === '' ? null : Number(status), q, page: p, pageSize: ps }).then(r => {
      const d = r.data
      if (d?.items) { setRows(d.items); setTotalCount(d.totalCount); setPage(d.page) }
      else { setRows(d || []); setTotalCount((d || []).length) }
      setSelectedIds([])
    }).catch(e => setMsg({ ok: false, text: e.message }))
  }

  useEffect(() => { load(page, pageSize) }, [status, page, pageSize])

  const approve = async (id, ok, level = null) => {
    try {
      const r = await api.approve(id, { approve: ok, level })
      setMsg({ ok: true, text: r.data.msg })
      setOpenItem(null)
      load(page, pageSize)
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const advanceApproval = async (id, decision, comment) => {
    try {
      const r = await api.advanceLeaveApproval(id, { decision, comment })
      setMsg({ ok: true, text: r.data.msg })
      setOpenItem(null)
      load(page, pageSize)
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const handleBulkDecision = async (decision) => {
    if (selectedIds.length === 0) return
    setBulkBusy(true)
    try {
      const r = await api.bulkLeaveAction({ ids: selectedIds, decision })
      setMsg({ ok: true, text: r.data.message })
      setSelectedIds([])
      load(page, pageSize)
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setBulkBusy(false)
    }
  }

  const toggleSelect = (id) => setSelectedIds(prev => prev.includes(id) ? prev.filter(x => x !== id) : [...prev, id])

  const cancelLeave = async (id) => {
    try {
      const r = await api.cancelLeave(id, 'Thu hồi theo yêu cầu')
      setMsg({ ok: true, text: r.data.msg })
      setOpenItem(null)
      load(page, pageSize)
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  useVinaPageExport({
    screenKey: 'hr-leaves',
    title: 'Quản lý Đơn xin Nghỉ phép',
    onExportExcel: () => exportCurrentTable(
      'xlsx',
      'Quản lý Đơn xin Nghỉ phép',
      ['Mã NV', 'Nhân viên', 'Loại phép', 'Ca nghỉ', 'Từ ngày', 'Đến ngày', 'Số ngày công', 'Lý do', 'Trạng thái'],
      (rows || []).map(l => [l.employeeCode || '', l.employee || '', l.type || '', l.sessionText || 'Cả ngày', fmtDate(l.fromDate), fmtDate(l.toDate), Number(l.days || 0), l.reason || '', l.statusText || '']),
      'NghiPhep'
    ),
    onExportPdf: () => exportCurrentTable(
      'pdf',
      'DANH SÁCH ĐƠN XIN NGHỈ PHÉP',
      ['Mã NV', 'Nhân viên', 'Loại phép', 'Thời gian', 'Ngày công', 'Lý do', 'Trạng thái'],
      (rows || []).map(l => [l.employeeCode || '', l.employee || '', l.type || '', `${fmtDate(l.fromDate)} - ${fmtDate(l.toDate)}`, String(l.days || 0), l.reason || '—', l.statusText || ''])
    )
  }, [rows])

  return (
    <>
      <div className="toolbar">
        <div>
          <h1>Hàng đợi Phê duyệt Nghỉ phép Đa cấp (C1 → C2)</h1>
          <div className="muted">Tự động trừ cuối tuần, cảnh báo xung đột ca, hỗ trợ duyệt / chuyển cấp / trả lại &amp; duyệt hàng loạt.</div>
        </div>
        <div className="sp" />
        <input style={{ maxWidth: 185 }} placeholder="Tìm NV / lý do…" value={q} onChange={e => setQ(e.target.value)}
          onKeyDown={e => e.key === 'Enter' && load(1, pageSize)} />
        <select style={{ maxWidth: 165 }} value={status} onChange={e => { setStatus(e.target.value); setPage(1) }}>
          <option value="">— Trạng thái —</option>
          {LSTATUS.map((s, i) => <option key={i} value={i}>{s}</option>)}
        </select>
        <button type="button" className="btn sm" onClick={() => setShow(true)}>+ Tạo đơn</button>
      </div>
      <Flash msg={msg} onClose={() => setMsg(null)} />
      <div className="card" style={{ padding: 0 }}>
        <div className="table-wrap">
          <table>
            <thead>
              <tr>
                <th style={{ width: 34 }}>
                  <input
                    type="checkbox"
                    aria-label="Chọn tất cả đơn nghỉ phép"
                    style={{ width: 15, height: 15 }}
                    checked={rows.length > 0 && rows.every(l => selectedIds.includes(l.id))}
                    onChange={e => setSelectedIds(e.target.checked ? rows.map(l => l.id) : [])}
                  />
                </th>
                <th>Nhân viên</th><th>Loại phép</th><th>Ca</th><th>Thời gian</th><th className="right">Ngày công</th><th>Lý do</th><th>Trạng thái</th><th className="right">Thao tác</th>
              </tr>
            </thead>
            <tbody>
              {rows.map(l => (
                <tr key={l.id} className="clickable" onClick={() => setOpenItem(l)}>
                  <td onClick={e => e.stopPropagation()}>
                    <input
                      type="checkbox"
                      aria-label={`Chọn đơn #${l.id}`}
                      style={{ width: 15, height: 15 }}
                      checked={selectedIds.includes(l.id)}
                      onChange={() => toggleSelect(l.id)}
                    />
                  </td>
                  <td><b>{l.employee}</b><div className="muted mono">{l.employeeCode || ''}</div></td>
                  <td>{l.type}</td>
                  <td className="muted">{l.sessionText || 'Cả ngày'}</td>
                  <td>{fmtDate(l.fromDate)} – {fmtDate(l.toDate)}</td>
                  <td className="right tnum"><b>{l.days}</b></td>
                  <td className="muted">{l.reason || '—'}</td>
                  <td><Badge text={l.statusText} css={l.statusCss} /></td>
                  <td className="right" onClick={e => e.stopPropagation()}>
                    {(l.status === 0 || l.status === 3) ? (
                      <div style={{ display: 'inline-flex', gap: 5 }}>
                        <button type="button" className="btn xs success" onClick={() => advanceApproval(l.id, 'Approve', '')}>
                          {l.status === 0 ? 'Duyệt C1' : 'Duyệt C2'}
                        </button>
                        <button type="button" className="btn xs ghost" onClick={() => advanceApproval(l.id, 'Return', 'Trả lại bổ sung')}>Trả lại</button>
                        <button type="button" className="btn xs gray" onClick={() => advanceApproval(l.id, 'Reject', '')}>Từ chối</button>
                      </div>
                    ) : l.status === 1 ? (
                      <button type="button" className="btn xs warn" onClick={() => cancelLeave(l.id)}>Thu hồi</button>
                    ) : <span className="muted">Chi tiết →</span>}
                  </td>
                </tr>
              ))}
              {rows.length === 0 && <tr><td colSpan={9} className="muted center" style={{ padding: 24 }}>Chưa có đơn nghỉ phép.</td></tr>}
            </tbody>
          </table>
        </div>
        <DataTablePager page={page} pageSize={pageSize} totalCount={totalCount} onPageChange={setPage}
          onPageSizeChange={ps => { setPageSize(ps); setPage(1) }} />
      </div>
      <VinaFloatingBulkBar
        selectedCount={selectedIds.length}
        totalCount={rows.length}
        unitLabel="đơn nghỉ phép"
        onSelectAll={() => setSelectedIds(rows.map(l => l.id))}
        onClearSelection={() => setSelectedIds([])}
        actions={[
          { key: 'approve', label: 'Duyệt hàng loạt', variant: 'primary', loading: bulkBusy, onClick: () => handleBulkDecision('Approve') },
          { key: 'reject', label: 'Từ chối hàng loạt', variant: 'danger', loading: bulkBusy, onClick: () => handleBulkDecision('Reject') }
        ]}
      />
      <LeaveDrawer item={openItem} onClose={() => setOpenItem(null)} onApprove={approve} onAdvanceApproval={advanceApproval} onCancel={cancelLeave} />
      {show && <LeaveForm onClose={() => setShow(false)} onSaved={() => { setShow(false); setMsg({ ok: true, text: 'Đã gửi đơn nghỉ phép.' }); load(1, pageSize) }} />}
    </>
  )
}

function LeaveForm({ onClose, onSaved }) {
  const [emps, setEmps] = useState([])
  const today = vnTodayIso()
  const [f, setF] = useState({ employeeId: '', type: 0, session: 0, fromDate: today, toDate: today, reason: '' })
  const [err, setErr] = useState('')
  const [conflict, setConflict] = useState(null)
  const [checkingConflict, setCheckingConflict] = useState(false)

  useEffect(() => {
    api.employees().then(r => {
      setEmps(r.data || [])
      if (r.data?.[0]) setF(s => ({ ...s, employeeId: r.data[0].id }))
    }).catch(e => setErr(e.message))
  }, [])

  useEffect(() => {
    if (!f.employeeId || !f.fromDate) return
    let alive = true
    const sess = Number(f.session)
    const st = sess === 2 ? '13:30' : '08:00'
    const en = sess === 1 ? '12:00' : '17:30'
    const toD = sess !== 0 ? f.fromDate : (f.toDate || f.fromDate)
    const { startUtc, endUtc } = buildVnUtcWindow(f.fromDate, toD, st, en)
    setCheckingConflict(true)
    api.validateShiftConflicts({ employeeId: Number(f.employeeId), startUtc, endUtc })
      .then(r => { if (alive) setConflict(r.data) })
      .catch(() => { if (alive) setConflict(null) })
      .finally(() => { if (alive) setCheckingConflict(false) })
    return () => { alive = false }
  }, [f.employeeId, f.fromDate, f.toDate, f.session])

  const save = async () => {
    try {
      if (!f.employeeId) { setErr('Chọn nhân viên'); return }
      await api.fileLeave({
        employeeId: Number(f.employeeId), type: Number(f.type), session: Number(f.session),
        fromDate: f.fromDate || null, toDate: Number(f.session) !== 0 ? f.fromDate : (f.toDate || null), reason: f.reason
      })
      onSaved()
    } catch (e) { setErr(e.message) }
  }

  return (
    <Modal title="Tạo đơn nghỉ phép" onClose={onClose} footer={<><button type="button" className="btn gray sm" onClick={onClose}>Hủy</button><button type="button" className="btn sm" onClick={save}>Gửi đơn</button></>}>
      {err && <Flash msg={{ ok: false, text: err }} />}
      <ShiftConflictAlert result={conflict} loading={checkingConflict} />
      <div className="form-grid">
        <Field label="Nhân viên"><select value={f.employeeId} onChange={e => setF({ ...f, employeeId: e.target.value })}>{emps.length === 0 ? <option value="">— Chưa có nhân viên —</option> : emps.map(e => <option key={e.id} value={e.id}>{e.fullName} ({e.code}) — còn {e.leaveBalanceDays ?? e.annualLeaveDays}d</option>)}</select></Field>
        <Field label="Loại phép"><select value={f.type} onChange={e => setF({ ...f, type: e.target.value })}>{LEAVETYPES.map((t, i) => <option key={i} value={i}>{t}</option>)}</select></Field>
        <Field label="Ca nghỉ"><select value={f.session} onChange={e => setF({ ...f, session: e.target.value })}>{LEAVESESSIONS.map((s, i) => <option key={i} value={i}>{s}</option>)}</select></Field>
        <Field label="Từ ngày"><input type="date" value={f.fromDate} onChange={e => setF({ ...f, fromDate: e.target.value })} /></Field>
        {Number(f.session) === 0 && <Field label="Đến ngày"><input type="date" value={f.toDate} onChange={e => setF({ ...f, toDate: e.target.value })} /></Field>}
      </div>
      <div style={{ marginTop: 12 }}><Field label="Lý do"><input value={f.reason} onChange={e => setF({ ...f, reason: e.target.value })} placeholder="VD: Việc gia đình…" /></Field></div>
    </Modal>
  )
}

export function Overtimes() {
  const [rows, setRows] = useState([])
  const [status, setStatus] = useState('')
  const [period, setPeriod] = useState('')
  const [q, setQ] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [totalCount, setTotalCount] = useState(0)
  const [msg, setMsg] = useState(null)
  const [otTab, setOtTab] = useState('list')
  const [showNew, setShowNew] = useState(false)
  const [openOt, setOpenOt] = useState(null)
  const [calcIn, setCalcIn] = useState({ baseSalary: 20800000, standardDays: 26, ot150: 8, ot200: 6, ot300: 0, nightHours: 4 })
  const [calcOut, setCalcOut] = useState(null)

  const runOtCalc = (input = calcIn) => {
    api.calculateOvertime({
      baseSalary: Number(input.baseSalary), standardDays: Number(input.standardDays),
      ot150: Number(input.ot150), ot200: Number(input.ot200), ot300: Number(input.ot300), nightHours: Number(input.nightHours)
    }).then(r => setCalcOut(r.data)).catch(e => setMsg({ ok: false, text: e.message }))
  }

  useEffect(() => { if (otTab === 'calc' && !calcOut) runOtCalc() }, [otTab])

  const load = (p = page, ps = pageSize) => {
    api.overtimes({ status: status === '' ? null : Number(status), period, q, page: p, pageSize: ps }).then(r => {
      const d = r.data
      if (d?.items) { setRows(d.items); setTotalCount(d.totalCount); setPage(d.page) }
      else { setRows(d || []); setTotalCount((d || []).length) }
    }).catch(e => setMsg({ ok: false, text: e.message }))
  }

  useEffect(() => { load(page, pageSize) }, [status, period, page, pageSize])

  const approve = async (id, ok, level = null) => {
    try {
      const r = await api.approveOvertime(id, { approve: ok, level })
      setMsg({ ok: true, text: r.data.msg })
      setOpenOt(null)
      load(page, pageSize)
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const submitOt = async (id) => {
    try { const r = await api.submitOvertime(id); setMsg({ ok: true, text: r.data.msg }); load(page, pageSize) }
    catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const cancelOt = async (id) => {
    try { const r = await api.cancelOvertime(id, 'Hủy đơn OT'); setMsg({ ok: true, text: r.data.msg }); setOpenOt(null); load(page, pageSize) }
    catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const totalHours = rows.reduce((a, b) => a + Number(b.hours || 0), 0)
  const approvedValue = rows.filter(x => x.status === 3).reduce((a, b) => a + Number(b.estPay || 0), 0)
  const nearCapCount = rows.filter(x => x.exceedsMonthlyCap || x.exceedsYtdCap || x.monthHours >= 32).length

  useVinaPageExport({
    screenKey: `hr-overtimes-${otTab}`,
    title: otTab === 'calc' ? 'Bảng tính Tiền Làm thêm giờ & Miễn thuế TNCN' : 'Quản lý Đơn Làm thêm giờ (OT)',
    onExportExcel: () => {
      if (otTab === 'calc' && calcOut) {
        return exportCurrentTable(
          'xlsx',
          'Bảng tính Tiền Làm thêm giờ (BLLĐ 2019)',
          ['Khoản mục', 'Số tiền / Giá trị'],
          [
            ['Đơn giá 1 giờ công', Number(calcOut.hourlyRate || 0)],
            ['Tổng giờ tăng ca', Number(calcOut.totalHours || 0)],
            ['OT 150% (Ngày thường)', Number(calcOut.ot150Pay || 0)],
            ['OT 200% (Cuối tuần)', Number(calcOut.ot200Pay || 0)],
            ['OT 300% (Lễ / Tết)', Number(calcOut.ot300Pay || 0)],
            ['Phụ cấp ca đêm (+30%)', Number(calcOut.nightShiftBonus || 0)],
            ['Tổng thu nhập OT', Number(calcOut.totalOtPay || 0)],
            ['Phần miễn thuế TNCN', Number(calcOut.exemptOtAmount || 0)],
            ['Phần tính thuế TNCN', Number(calcOut.taxableOtAmount || 0)]
          ],
          'MayTinhOT'
        )
      }
      return exportCurrentTable(
        'xlsx',
        'Danh sách Đơn Làm thêm giờ (OT)',
        ['Ngày OT', 'Mã NV', 'Nhân viên', 'Loại OT', 'Số giờ', 'Hệ số', 'Ước tính', 'Tháng (h)', 'Năm (h)', 'Trạng thái'],
        (rows || []).map(o => [o.workDate || '', o.employeeCode || '', o.employee || '', o.otTypeName || '', Number(o.hours || 0), Number(o.multiplier || 1), Number(o.estPay || 0), Number(o.monthHours || 0), Number(o.ytdHours || 0), o.statusText || '']),
        'LamThemGio'
      )
    },
    onExportPdf: () => {
      if (otTab === 'calc' && calcOut) {
        return exportCurrentTable(
          'pdf',
          'BẢNG TÍNH TIỀN LÀM THÊM GIỜ & MIỄN THUẾ TNCN',
          ['Khoản mục', 'Giá trị'],
          [
            ['Đơn giá 1 giờ công', fmtMoney(calcOut.hourlyRate)],
            ['Tổng giờ tăng ca', `${calcOut.totalHours} giờ`],
            ['OT 150% / 200% / 300%', `${fmtMoney(calcOut.ot150Pay)} / ${fmtMoney(calcOut.ot200Pay)} / ${fmtMoney(calcOut.ot300Pay)}`],
            ['Phụ cấp ca đêm (+30%)', fmtMoney(calcOut.nightShiftBonus)],
            ['Tổng thu nhập OT', fmtMoney(calcOut.totalOtPay)],
            ['Phần miễn thuế TNCN', fmtMoney(calcOut.exemptOtAmount)],
            ['Phần tính thuế TNCN', fmtMoney(calcOut.taxableOtAmount)]
          ]
        )
      }
      return exportCurrentTable(
        'pdf',
        'DANH SÁCH ĐƠN LÀM THÊM GIỜ (OT)',
        ['Ngày OT', 'Nhân viên', 'Loại OT', 'Giờ', 'Ước tính', 'Lũy kế Tháng/Năm', 'Trạng thái'],
        (rows || []).map(o => [o.workDate || '', `${o.employee || ''} (${o.employeeCode || ''})`, o.otTypeName || '', `${o.hours}h (x${o.multiplier})`, fmtMoney(o.estPay || 0), `${o.monthHours}/40h · ${o.ytdHours}/200h`, o.statusText || ''])
      )
    }
  }, [otTab, rows, calcOut])

  return (
    <>
      <div className="toolbar">
        <div>
          <h1>Quản lý Làm thêm giờ (OT 150% / 200% / 300%)</h1>
          <div className="muted">Phê duyệt 2 cấp C1 → C2, giám sát trần 40h/tháng &amp; 200h/năm theo BLLĐ 2019, tự động cộng vào Bảng lương.</div>
        </div>
        <div className="sp" />
        <input style={{ maxWidth: 165 }} placeholder="Tìm NV / lý do…" value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && load(1, pageSize)} />
        <input type="month" style={{ maxWidth: 150 }} value={period} onChange={e => { setPeriod(e.target.value); setPage(1) }} />
        <select style={{ maxWidth: 155 }} value={status} onChange={e => { setStatus(e.target.value); setPage(1) }}>
          <option value="">— Trạng thái —</option>
          {OTSTATUS.map((s, i) => <option key={i} value={i}>{s}</option>)}
        </select>
        <button type="button" className="btn sm" onClick={() => setShowNew(true)}>+ Đăng ký OT</button>
      </div>

      <div className="kpi-grid">
        <div className="kpi"><div className="kpi-top"><span className="kpi-label">Tổng đơn OT (trang)</span><span className="kpi-icon"><Icon name="clock" /></span></div><div className="kpi-val">{totalHours.toFixed(1)}h</div><div className="kpi-sub"><span>Tổng {totalCount} đơn</span></div></div>
        <div className="kpi"><div className="kpi-top"><span className="kpi-label">Giá trị OT đã duyệt</span><span className="kpi-icon"><Icon name="finance" /></span></div><div className="kpi-val" style={{ color: 'var(--brand)', fontSize: 20 }}>{fmtMoney(approvedValue)}</div><div className="kpi-sub"><span>Đủ ĐK tính lương &amp; miễn thuế vượt</span></div></div>
        <div className="kpi"><div className="kpi-top"><span className="kpi-label">Cảnh báo trần 40h/200h</span><span className="kpi-icon"><Icon name="chart" /></span></div><div className="kpi-val" style={{ color: nearCapCount > 0 ? 'var(--warn)' : 'var(--ok)' }}>{nearCapCount}</div><div className="kpi-sub"><span>Lượt chạm ngưỡng ≥32h/tháng</span></div></div>
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      <div className="hr-tabs">
        <button type="button" className={`hr-tab ${otTab === 'list' ? 'active' : ''}`} onClick={() => setOtTab('list')}>Danh sách đơn OT ({totalCount})</button>
        <button type="button" className={`hr-tab ${otTab === 'calc' ? 'active' : ''}`} onClick={() => setOtTab('calc')}>Máy tính OT 150/200/300% + Ca đêm</button>
      </div>

      {otTab === 'calc' ? (
        <div className="hr-sim-grid">
          <div className="card">
            <h2>Thông số tính tiền làm thêm giờ (BLLĐ 2019)</h2>
            <div className="form-grid">
              <Field label="Lương cơ bản (VNĐ)"><input type="number" value={calcIn.baseSalary} onChange={e => setCalcIn({ ...calcIn, baseSalary: e.target.value })} /></Field>
              <Field label="Ngày công chuẩn"><input type="number" value={calcIn.standardDays} onChange={e => setCalcIn({ ...calcIn, standardDays: e.target.value })} /></Field>
              <Field label="Giờ OT ngày thường (150%)"><input type="number" step="0.5" value={calcIn.ot150} onChange={e => setCalcIn({ ...calcIn, ot150: e.target.value })} /></Field>
              <Field label="Giờ OT cuối tuần (200%)"><input type="number" step="0.5" value={calcIn.ot200} onChange={e => setCalcIn({ ...calcIn, ot200: e.target.value })} /></Field>
              <Field label="Giờ OT Lễ/Tết (300%)"><input type="number" step="0.5" value={calcIn.ot300} onChange={e => setCalcIn({ ...calcIn, ot300: e.target.value })} /></Field>
              <Field label="Phụ cấp làm đêm 22h–06h (+30%)"><input type="number" step="0.5" value={calcIn.nightHours} onChange={e => setCalcIn({ ...calcIn, nightHours: e.target.value })} /></Field>
            </div>
            <div style={{ marginTop: 14, display: 'flex', gap: 8 }}>
              <button type="button" className="btn sm" onClick={() => runOtCalc()}>Tính tiền OT &amp; Phần miễn thuế</button>
            </div>
          </div>
          <div className="card">
            <h2>Kết quả tách phần chịu thuế &amp; miễn thuế TNCN</h2>
            {!calcOut ? <p className="muted">Nhấn Tính tiền OT để xem chi tiết.</p> : (
              <div className="detail-kv-grid" style={{ border: '1px solid var(--border)', borderRadius: 10 }}>
                <div className="detail-kv"><div className="detail-kv-label">Đơn giá 1 giờ công</div><div className="detail-kv-val tnum">{fmtMoney(calcOut.hourlyRate)}</div></div>
                <div className="detail-kv"><div className="detail-kv-label">Tổng giờ tăng ca</div><div className="detail-kv-val tnum">{calcOut.totalHours} giờ</div></div>
                <div className="detail-kv"><div className="detail-kv-label">OT 150% (Ngày thường)</div><div className="detail-kv-val tnum">{fmtMoney(calcOut.ot150Pay)}</div></div>
                <div className="detail-kv"><div className="detail-kv-label">OT 200% (Cuối tuần)</div><div className="detail-kv-val tnum">{fmtMoney(calcOut.ot200Pay)}</div></div>
                <div className="detail-kv"><div className="detail-kv-label">OT 300% (Lễ / Tết)</div><div className="detail-kv-val tnum">{fmtMoney(calcOut.ot300Pay)}</div></div>
                <div className="detail-kv"><div className="detail-kv-label">Phụ cấp ca đêm (+30%)</div><div className="detail-kv-val tnum">{fmtMoney(calcOut.nightShiftBonus)}</div></div>
                <div className="detail-kv"><div className="detail-kv-label">Tổng thu nhập OT</div><div className="detail-kv-val tnum" style={{ color: 'var(--brand)', fontSize: 16 }}>{fmtMoney(calcOut.totalOtPay)}</div></div>
                <div className="detail-kv"><div className="detail-kv-label">Phần miễn thuế TNCN (vượt 100%)</div><div className="detail-kv-val tnum" style={{ color: 'var(--ok)' }}>{fmtMoney(calcOut.exemptOtAmount)}</div></div>
                <div className="detail-kv full"><div className="detail-kv-label">Phần tính thuế TNCN (quy đổi giờ chuẩn 100%)</div><div className="detail-kv-val tnum">{fmtMoney(calcOut.taxableOtAmount)}</div></div>
              </div>
            )}
          </div>
        </div>
      ) : (
      <div className="card" style={{ padding: 0 }}>
        <div className="table-wrap">
          <table>
            <thead>
              <tr>
                <th>Ngày OT</th><th>Nhân viên</th><th>Loại OT</th><th className="right">Số giờ</th>
                <th className="right">Ước tính</th><th>Lũy kế Tháng / Năm</th><th>Trạng thái</th><th className="right">Thao tác</th>
              </tr>
            </thead>
            <tbody>
              {rows.map(o => (
                <tr key={o.id} className="clickable" onClick={() => setOpenOt(o)}>
                  <td className="mono">{o.workDate}</td>
                  <td><b>{o.employee}</b><div className="muted mono">{o.employeeCode}</div></td>
                  <td>{o.otTypeName}</td>
                  <td className="right tnum"><b>{o.hours}h</b> (×{o.multiplier})</td>
                  <td className="right tnum">{fmtMoney(o.estPay)}</td>
                  <td className="tnum">
                    <span className={o.exceedsMonthlyCap ? 'delta-err' : o.monthHours >= 32 ? 'delta-warn' : 'muted'}>
                      {o.monthHours}/40h tháng · {o.ytdHours}/200h năm
                    </span>
                  </td>
                  <td><Badge text={o.statusText} css={o.statusCss} /></td>
                  <td className="right" onClick={e => e.stopPropagation()}>
                    {o.status === 0 && <button type="button" className="btn xs" onClick={() => submitOt(o.id)}>Gửi C1</button>}
                    {(o.status === 1 || o.status === 2) && (
                      <div style={{ display: 'inline-flex', gap: 5 }}>
                        <button type="button" className="btn xs success" onClick={() => approve(o.id, true, o.status === 1 ? 1 : 2)}>
                          {o.status === 1 ? 'Duyệt C1' : 'Duyệt C2'}
                        </button>
                        <button type="button" className="btn xs gray" onClick={() => approve(o.id, false)}>Từ chối</button>
                      </div>
                    )}
                    {o.status > 2 && <span className="muted">Chi tiết →</span>}
                  </td>
                </tr>
              ))}
              {rows.length === 0 && <tr><td colSpan={8} className="muted center" style={{ padding: 24 }}>Chưa có đơn làm thêm giờ.</td></tr>}
            </tbody>
          </table>
        </div>
        <DataTablePager page={page} pageSize={pageSize} totalCount={totalCount} onPageChange={setPage}
          onPageSizeChange={ps => { setPageSize(ps); setPage(1) }} />
      </div>
      )}

      <DetailDrawer open={Boolean(openOt)} onClose={() => setOpenOt(null)}
        badge={openOt && <span className="detail-code-pill">OT #{openOt.id}</span>}
        title={openOt ? `${openOt.employee} — ${openOt.hours}h OT` : ''}
        subtitle={openOt ? `${openOt.workDate} · ${openOt.otTypeName}` : ''}
        footer={openOt && (
          <>
            <div style={{ display: 'flex', gap: 8 }}>
              <button type="button" className="btn gray sm" onClick={() => setOpenOt(null)}>Đóng</button>
              {openOt.status <= 3 && <button type="button" className="btn warn sm" onClick={() => cancelOt(openOt.id)}>Hủy đơn OT</button>}
            </div>
            {(openOt.status === 1 || openOt.status === 2) && (
              <div style={{ display: 'flex', gap: 8 }}>
                <button type="button" className="btn danger sm" onClick={() => approve(openOt.id, false)}>Từ chối</button>
                <button type="button" className="btn success sm" onClick={() => approve(openOt.id, true, openOt.status === 1 ? 1 : 2)}>
                  {openOt.status === 1 ? 'Duyệt Cấp 1' : 'Duyệt Cấp 2 (HR)'}
                </button>
              </div>
            )}
          </>
        )}>
        {openOt && (
          <>
            <div className="detail-section" style={{ padding: '12px 14px' }}>
              <WorkflowStepper steps={['Nháp', 'Quản lý C1', 'HR/GĐ C2', openOt.status === 4 ? 'Từ chối' : openOt.status === 5 ? 'Đã hủy' : 'Đã duyệt']}
                currentIdx={openOt.status === 0 ? 0 : openOt.status === 1 ? 1 : openOt.status === 2 ? 2 : 3} />
            </div>
            <div className="detail-section">
              <div className="detail-section-head"><span>Chi tiết đơn &amp; Kiểm soát Trần OT</span><Badge text={openOt.statusText} css={openOt.statusCss} /></div>
              <div className="detail-kv-grid">
                <div className="detail-kv"><div className="detail-kv-label">Lũy kế tháng</div><div className="detail-kv-val tnum">{openOt.monthHours} / 40 giờ</div></div>
                <div className="detail-kv"><div className="detail-kv-label">Lũy kế năm</div><div className="detail-kv-val tnum">{openOt.ytdHours} / 200 giờ</div></div>
                <div className="detail-kv"><div className="detail-kv-label">Giá trị OT ước tính</div><div className="detail-kv-val tnum">{fmtMoney(openOt.estPay)}</div></div>
                <div className="detail-kv"><div className="detail-kv-label">Duyệt C1 / C2</div><div className="detail-kv-val">{openOt.approverL1 || '—'} / {openOt.approverL2 || '—'}</div></div>
                <div className="detail-kv full"><div className="detail-kv-label">Lý do tăng ca</div><div className="detail-kv-val">{openOt.reason || '—'}</div></div>
              </div>
            </div>
          </>
        )}
      </DetailDrawer>

      {showNew && <OvertimeForm onClose={() => setShowNew(false)} onSaved={(txt) => { setShowNew(false); setMsg({ ok: true, text: txt }); load(1, pageSize) }} />}
    </>
  )
}

function OvertimeForm({ onClose, onSaved }) {
  const [emps, setEmps] = useState([])
  const [caps, setCaps] = useState(null)
  const [f, setF] = useState({ employeeId: '', workDate: vnTodayIso(), hours: 2.5, otType: 0, reason: '', submitImmediately: true })
  const [err, setErr] = useState('')

  useEffect(() => {
    api.employees().then(r => {
      setEmps(r.data || [])
      if (r.data?.[0]) setF(s => ({ ...s, employeeId: r.data[0].id }))
    }).catch(e => setErr(e.message))
  }, [])

  useEffect(() => {
    if (!f.employeeId) return
    api.overtimeCaps(f.employeeId, f.workDate).then(r => setCaps(r.data)).catch(e => setErr(e.message))
  }, [f.employeeId, f.workDate])

  const save = async () => {
    try {
      const r = await api.createOvertime({
        employeeId: Number(f.employeeId), workDate: f.workDate, hours: Number(f.hours),
        otType: Number(f.otType), reason: f.reason, submitImmediately: f.submitImmediately
      })
      onSaved(r.data.msg)
    } catch (e) { setErr(e.message) }
  }

  return (
    <Modal title="Đăng ký Làm thêm giờ (OT)" onClose={onClose}
      footer={<><button type="button" className="btn gray sm" onClick={onClose}>Hủy</button><button type="button" className="btn sm" onClick={save}>Lưu đơn OT</button></>}>
      {err && <Flash msg={{ ok: false, text: err }} />}
      {caps && (
        <div className={`flash ${caps.monthHours + Number(f.hours || 0) > 40 || caps.ytdHours + Number(f.hours || 0) > 200 ? 'err' : 'ok'}`}>
          <span>Lũy kế hiện tại: <b>{caps.monthHours}/40h tháng</b> · <b>{caps.ytdHours}/200h năm</b></span>
        </div>
      )}
      <div className="form-grid">
        <Field label="Nhân viên"><select value={f.employeeId} onChange={e => setF({ ...f, employeeId: e.target.value })}>{emps.length === 0 ? <option value="">— Chưa có nhân viên —</option> : emps.map(e => <option key={e.id} value={e.id}>{e.fullName} ({e.code})</option>)}</select></Field>
        <Field label="Ngày OT"><input type="date" value={f.workDate} onChange={e => setF({ ...f, workDate: e.target.value })} /></Field>
        <Field label="Số giờ OT"><input type="number" step="0.5" min="0.5" max="12" value={f.hours} onChange={e => setF({ ...f, hours: e.target.value })} /></Field>
        <Field label="Hệ số OT"><select value={f.otType} onChange={e => setF({ ...f, otType: e.target.value })}>{OTTYPES.map((t, i) => <option key={i} value={i}>{t}</option>)}</select></Field>
      </div>
      <div style={{ marginTop: 12 }}><Field label="Lý do / Công việc"><input value={f.reason} onChange={e => setF({ ...f, reason: e.target.value })} placeholder="VD: Trực chiến dịch sàn TMĐT…" /></Field></div>
    </Modal>
  )
}

function WorkShiftModal({ onClose, onSaved }) {
  const [f, setF] = useState({ code: '', name: '', startTime: '08:00', endTime: '17:30', breakMinutes: 90, standardHours: 8, graceLateMinutes: 15, isOvernight: false })
  const [err, setErr] = useState('')
  const save = async () => {
    try {
      await api.saveShift({
        ...f,
        breakMinutes: Number(f.breakMinutes),
        standardHours: Number(f.standardHours),
        graceLateMinutes: Number(f.graceLateMinutes)
      })
      onSaved()
    } catch (e) { setErr(e.message) }
  }
  return (
    <Modal title="Thêm Ca làm việc" onClose={onClose} footer={<><button type="button" className="btn gray sm" onClick={onClose}>Hủy</button><button type="button" className="btn sm" onClick={save}>Lưu ca</button></>}>
      {err && <Flash msg={{ ok: false, text: err }} />}
      <div className="form-grid">
        <Field label="Mã ca"><input value={f.code} onChange={e => setF({ ...f, code: e.target.value })} placeholder="CA-SG" /></Field>
        <Field label="Tên ca *"><input value={f.name} onChange={e => setF({ ...f, name: e.target.value })} placeholder="Ca sáng 06:00–14:30" /></Field>
        <Field label="Giờ vào (HH:mm)"><input value={f.startTime} onChange={e => setF({ ...f, startTime: e.target.value })} /></Field>
        <Field label="Giờ ra (HH:mm)"><input value={f.endTime} onChange={e => setF({ ...f, endTime: e.target.value })} /></Field>
        <Field label="Nghỉ giữa ca (phút)"><input type="number" value={f.breakMinutes} onChange={e => setF({ ...f, breakMinutes: e.target.value })} /></Field>
        <Field label="Giờ công chuẩn"><input type="number" step="0.5" value={f.standardHours} onChange={e => setF({ ...f, standardHours: e.target.value })} /></Field>
        <Field label="Ân hạn đi trễ (phút)"><input type="number" value={f.graceLateMinutes} onChange={e => setF({ ...f, graceLateMinutes: e.target.value })} /></Field>
        <Field label="Loại ca"><select value={f.isOvernight ? '1' : '0'} onChange={e => setF({ ...f, isOvernight: e.target.value === '1' })}><option value="0">Ca ban ngày</option><option value="1">Ca đêm (+30%)</option></select></Field>
      </div>
    </Modal>
  )
}

function BulkAssignShiftModal({ shifts, emps, onClose, onSaved }) {
  const today = vnTodayIso()
  const [shiftId, setShiftId] = useState(shifts[0]?.id || '')
  const [empIds, setEmpIds] = useState(emps.slice(0, 3).map(e => e.id))
  const [fromDate, setFromDate] = useState(today)
  const [toDate, setToDate] = useState(today)
  const [err, setErr] = useState('')
  const [conflict, setConflict] = useState(null)
  const [checkingConflict, setCheckingConflict] = useState(false)

  useEffect(() => { if (!shiftId && shifts[0]) setShiftId(shifts[0].id) }, [shifts])
  useEffect(() => { if (empIds.length === 0 && emps.length > 0) setEmpIds(emps.slice(0, 3).map(e => e.id)) }, [emps])

  useEffect(() => {
    const firstEmp = empIds[0]
    const sh = shifts.find(s => String(s.id) === String(shiftId))
    if (!firstEmp || !sh || !fromDate) { setConflict(null); return }
    let alive = true
    const { startUtc, endUtc } = buildVnUtcWindow(fromDate, toDate || fromDate, sh.startTime || '08:00', sh.endTime || '17:30')
    setCheckingConflict(true)
    api.validateShiftConflicts({ employeeId: Number(firstEmp), startUtc, endUtc })
      .then(r => { if (alive) setConflict(r.data) })
      .catch(() => { if (alive) setConflict(null) })
      .finally(() => { if (alive) setCheckingConflict(false) })
    return () => { alive = false }
  }, [shiftId, empIds, fromDate, toDate, shifts])

  const toggleEmp = (id) => setEmpIds(prev => prev.includes(id) ? prev.filter(x => x !== id) : [...prev, id])
  const save = async () => {
    try {
      if (!shiftId) { setErr('Chọn ca làm việc.'); return }
      if (empIds.length === 0) { setErr('Chọn ít nhất 1 nhân viên.'); return }
      const r = await api.bulkAssignShift({ shiftId: Number(shiftId), employeeIds: empIds, fromDate, toDate })
      onSaved(r.data.msg)
    } catch (e) { setErr(e.message) }
  }
  return (
    <Modal title="Phân ca hàng loạt" onClose={onClose} footer={<><button type="button" className="btn gray sm" onClick={onClose}>Hủy</button><button type="button" className="btn sm" onClick={save}>Áp dụng phân ca</button></>}>
      {err && <Flash msg={{ ok: false, text: err }} />}
      <ShiftConflictAlert result={conflict} loading={checkingConflict} />
      <div className="form-grid">
        <Field label="Chọn ca làm việc"><select value={shiftId} onChange={e => setShiftId(e.target.value)}>{shifts.length === 0 ? <option value="">— Chưa có ca làm việc —</option> : shifts.map(s => <option key={s.id} value={s.id}>{s.code} — {s.name} ({s.startTime}–{s.endTime})</option>)}</select></Field>
        <Field label="Chọn nhanh"><button type="button" className="btn ghost sm" onClick={() => setEmpIds(emps.map(e => e.id))}>Chọn tất cả ({emps.length} NV)</button></Field>
        <Field label="Từ ngày"><input type="date" value={fromDate} onChange={e => setFromDate(e.target.value)} /></Field>
        <Field label="Đến ngày"><input type="date" value={toDate} onChange={e => setToDate(e.target.value)} /></Field>
      </div>
      <div style={{ marginTop: 12 }}>
        <div className="muted" style={{ marginBottom: 6 }}>Nhân viên áp dụng ({empIds.length} đã chọn):</div>
        <div style={{ maxHeight: 190, overflowY: 'auto', border: '1px solid var(--border)', borderRadius: 8, padding: 8, display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(180px, 1fr))', gap: 6 }}>
          {emps.map(e => (
            <label key={e.id} style={{ display: 'flex', alignItems: 'center', gap: 6, fontSize: 12.5, cursor: 'pointer' }}>
              <input type="checkbox" checked={empIds.includes(e.id)} onChange={() => toggleEmp(e.id)} style={{ width: 16, height: 16 }} />
              <span>{e.code} · {e.fullName}</span>
            </label>
          ))}
        </div>
      </div>
    </Modal>
  )
}
