import React, { useEffect, useState } from 'react'
import { api, CANDSTAGES, CHECKFLOWS, CHECKSTATUS, exportCurrentTable, fmtDate, fmtMoney, PERFSTATUS, RECS, REQSTATUS, vnTodayIso } from '../api'
import { Badge, DataTablePager, DetailDrawer, Field, Flash, Icon, Modal, WorkflowStepper } from '../components/EnterprisePrimitives'
import { useVinaPageExport } from '../vinacore-ui/index.js'

export function RecruitmentATS() {
  const [tab, setTab] = useState('candidates')
  const [reqs, setReqs] = useState([])
  const [reqTotal, setReqTotal] = useState(0)
  const [reqPage, setReqPage] = useState(1)
  const [reqPageSize, setReqPageSize] = useState(15)

  const [cands, setCands] = useState([])
  const [candTotal, setCandTotal] = useState(0)
  const [candPage, setCandPage] = useState(1)
  const [candPageSize, setCandPageSize] = useState(15)
  const [stageFilter, setStageFilter] = useState('')
  const [reqFilter, setReqFilter] = useState('')
  const [q, setQ] = useState('')

  const [depts, setDepts] = useState([])
  const [allReqs, setAllReqs] = useState([])
  const [msg, setMsg] = useState(null)

  const [showNewReq, setShowNewReq] = useState(false)
  const [showNewCand, setShowNewCand] = useState(false)
  const [openCand, setOpenCand] = useState(null)
  const [candScores, setCandScores] = useState([])
  const [newScore, setNewScore] = useState({ roundName: 'Vòng 1: Chuyên môn', interviewerName: 'Trưởng bộ phận', technicalScore: 8.5, cultureScore: 8.5, communicationScore: 8.0, recommendation: 1, notes: '' })
  const [offerForm, setOfferForm] = useState({ stage: 5, offeredSalary: 20000000, offerValidUntil: vnTodayIso(), note: '', convertToEmployee: true })

  const loadReqs = (p = reqPage, ps = reqPageSize) => {
    api.requisitions({ q, page: p, pageSize: ps }).then(r => {
      const d = r.data
      if (d?.items) { setReqs(d.items); setReqTotal(d.totalCount); setReqPage(d.page) }
      else { setReqs(d || []); setReqTotal((d || []).length) }
    }).catch(e => setMsg({ ok: false, text: e.message }))
  }

  const loadCands = (p = candPage, ps = candPageSize) => {
    api.candidates({ requisitionId: reqFilter || null, stage: stageFilter === '' ? null : stageFilter, q, page: p, pageSize: ps }).then(r => {
      const d = r.data
      if (d?.items) { setCands(d.items); setCandTotal(d.totalCount); setCandPage(d.page) }
      else { setCands(d || []); setCandTotal((d || []).length) }
    }).catch(e => setMsg({ ok: false, text: e.message }))
  }

  const loadRefs = () => {
    api.departments().then(r => setDepts(r.data || [])).catch(() => {})
    api.requisitions().then(r => setAllReqs(r.data || [])).catch(() => {})
  }

  useEffect(() => { loadRefs() }, [])
  useEffect(() => { loadReqs(reqPage, reqPageSize) }, [reqPage, reqPageSize])
  useEffect(() => { loadCands(candPage, candPageSize) }, [reqFilter, stageFilter, candPage, candPageSize])

  const openCandidateDrawer = (c) => {
    setOpenCand(c)
    setOfferForm({
      stage: c.stage < 5 ? 5 : 6,
      offeredSalary: c.offeredSalary > 0 ? c.offeredSalary : (c.expectedSalary || 18000000),
      offerValidUntil: c.offerValidUntil || vnTodayIso(),
      note: c.resumeNote || '',
      convertToEmployee: true
    })
    api.scorecards(c.id).then(r => setCandScores(r.data || [])).catch(() => setCandScores([]))
  }

  const submitScorecard = async () => {
    try {
      await api.createScorecard({
        candidateId: openCand.id,
        ...newScore,
        technicalScore: Number(newScore.technicalScore),
        cultureScore: Number(newScore.cultureScore),
        communicationScore: Number(newScore.communicationScore),
        recommendation: Number(newScore.recommendation)
      })
      setMsg({ ok: true, text: 'Đã lưu phiếu chấm điểm phỏng vấn.' })
      api.scorecards(openCand.id).then(r => setCandScores(r.data || []))
      loadCands(candPage, candPageSize)
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const advanceStage = async (targetStage) => {
    try {
      const r = await api.advanceCandidate(openCand.id, {
        stage: Number(targetStage),
        offeredSalary: Number(offerForm.offeredSalary || 0),
        offerValidUntil: offerForm.offerValidUntil || null,
        note: offerForm.note,
        convertToEmployee: Boolean(offerForm.convertToEmployee)
      })
      setMsg({ ok: true, text: r.data.msg + (r.data.createdEmployeeId ? ` Đã tạo hồ sơ NV #${r.data.createdEmployeeId} & Checklist Onboarding.` : '') })
      setOpenCand(null)
      loadCands(candPage, candPageSize)
      loadReqs(reqPage, reqPageSize)
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  useVinaPageExport({
    screenKey: `hr-recruitment-${tab}`,
    title: tab === 'reqs' ? 'Danh sách Yêu cầu Tuyển dụng' : 'Pipeline Ứng viên Tuyển dụng ATS',
    onExportExcel: () => {
      if (tab === 'reqs') {
        return exportCurrentTable(
          'xlsx',
          'Danh sách Yêu cầu Tuyển dụng',
          ['Mã YC', 'Chức danh', 'Phòng ban', 'Quản lý TD', 'Đã tuyển', 'Định biên', 'Lương tối thiểu', 'Lương tối đa', 'Ưu tiên', 'Trạng thái'],
          (reqs || []).map(r => [r.code || '', r.title || '', r.deptName || '', r.hiringManagerName || '', r.hiredCount || 0, r.headcountTarget || 0, Number(r.salaryMin || 0), Number(r.salaryMax || 0), r.priority || '', r.statusText || '']),
          'YeuCauTuyenDung'
        )
      }
      return exportCurrentTable(
        'xlsx',
        'Pipeline Ứng viên Tuyển dụng ATS',
        ['Mã UV', 'Họ và tên', 'Email', 'SĐT', 'Vị trí tuyển dụng', 'Nguồn', 'Lương kỳ vọng', 'Lương Offer', 'Điểm PV', 'Giai đoạn'],
        (cands || []).map(c => [c.code || '', c.fullName || '', c.email || '', c.phone || '', c.reqTitle || '', c.source || '', Number(c.expectedSalary || 0), Number(c.offeredSalary || 0), c.scorecardCount > 0 ? `${c.avgScore}/10` : '—', c.stageText || '']),
        'UngVienATS'
      )
    },
    onExportPdf: () => {
      if (tab === 'reqs') {
        return exportCurrentTable(
          'pdf',
          'DANH SÁCH YÊU CẦU TUYỂN DỤNG',
          ['Mã YC', 'Chức danh', 'Phòng ban', 'Tuyển / ĐB', 'Khung lương', 'Ưu tiên', 'Trạng thái'],
          (reqs || []).map(r => [r.code || '', r.title || '', r.deptName || '', `${r.hiredCount}/${r.headcountTarget}`, `${fmtMoney(r.salaryMin)} - ${fmtMoney(r.salaryMax)}`, r.priority || '', r.statusText || ''])
        )
      }
      return exportCurrentTable(
        'pdf',
        'PIPELINE ỨNG VIÊN TUYỂN DỤNG ATS',
        ['Mã UV', 'Ứng viên', 'Vị trí', 'Nguồn', 'Kỳ vọng / Offer', 'Điểm PV', 'Giai đoạn'],
        (cands || []).map(c => [c.code || '', c.fullName || '', c.reqTitle || '', c.source || '', `${fmtMoney(c.expectedSalary)}${c.offeredSalary > 0 ? ` / ${fmtMoney(c.offeredSalary)}` : ''}`, c.scorecardCount > 0 ? `${c.avgScore}/10` : '—', c.stageText || ''])
      )
    }
  }, [tab, reqs, cands])

  return (
    <>
      <div className="toolbar">
        <div>
          <h1>Tuyển dụng ATS &amp; Thư mời Nhận việc (Offer Letter PDF)</h1>
          <div className="muted">Quản lý Yêu cầu tuyển dụng, Pipeline ứng viên đa vòng, Phiếu chấm điểm phỏng vấn &amp; xuất Offer Letter PDF (PdfSharpCore).</div>
        </div>
        <div className="sp" />
        <input style={{ maxWidth: 195 }} placeholder="Tìm tên / mã / vị trí…" value={q} onChange={e => setQ(e.target.value)}
          onKeyDown={e => { if (e.key === 'Enter') { loadCands(1, candPageSize); loadReqs(1, reqPageSize) } }} />
        {tab === 'reqs'
          ? <button type="button" className="btn sm" onClick={() => setShowNewReq(true)}>+ Tạo yêu cầu TD</button>
          : <button type="button" className="btn sm" onClick={() => setShowNewCand(true)}>+ Thêm ứng viên</button>}
      </div>

      <div className="hr-tabs">
        <button type="button" className={`hr-tab ${tab === 'candidates' ? 'active' : ''}`} onClick={() => setTab('candidates')}>Pipeline Ứng viên ({candTotal})</button>
        <button type="button" className={`hr-tab ${tab === 'reqs' ? 'active' : ''}`} onClick={() => setTab('reqs')}>Yêu cầu Tuyển dụng ({reqTotal})</button>
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      {tab === 'candidates' ? (
        <>
          <div className="toolbar">
            <select style={{ maxWidth: 220 }} value={reqFilter} onChange={e => { setReqFilter(e.target.value); setCandPage(1) }}>
              <option value="">— Tất cả vị trí —</option>
              {allReqs.map(r => <option key={r.id} value={r.id}>{r.code} · {r.title}</option>)}
            </select>
            <select style={{ maxWidth: 190 }} value={stageFilter} onChange={e => { setStageFilter(e.target.value); setCandPage(1) }}>
              <option value="">— Tất cả giai đoạn —</option>
              {CANDSTAGES.map((s, i) => <option key={i} value={i}>{s}</option>)}
            </select>
            <button type="button" className="btn ghost sm" onClick={() => loadCands(1, candPageSize)}>Lọc</button>
          </div>

          <div className="card" style={{ padding: 0 }}>
            <div className="table-wrap">
              <table>
                <thead>
                  <tr>
                    <th>Mã UV</th><th>Ứng viên</th><th>Vị trí tuyển dụng</th><th>Nguồn</th>
                    <th className="right">Lương kỳ vọng / Offer</th><th className="right">Điểm PV</th>
                    <th>Giai đoạn</th><th className="right">Offer PDF</th>
                  </tr>
                </thead>
                <tbody>
                  {cands.map(c => (
                    <tr key={c.id} className="clickable" onClick={() => openCandidateDrawer(c)}>
                      <td className="mono"><b>{c.code}</b></td>
                      <td><b>{c.fullName}</b><div className="muted mono">{c.email || c.phone || '—'}</div></td>
                      <td><b>{c.reqTitle || '—'}</b><div className="muted">{c.reqCode} · {c.deptName}</div></td>
                      <td><span className="pill">{c.source}</span></td>
                      <td className="right tnum">
                        <div>{fmtMoney(c.expectedSalary)}</div>
                        {c.offeredSalary > 0 && <div className="muted" style={{ color: 'var(--brand)' }}>Offer: <b>{fmtMoney(c.offeredSalary)}</b></div>}
                      </td>
                      <td className="right tnum">{c.scorecardCount > 0 ? <b>{c.avgScore}/10 ({c.scorecardCount})</b> : <span className="muted">—</span>}</td>
                      <td><Badge text={c.stageText} css={c.stageCss} /></td>
                      <td className="right" onClick={ev => ev.stopPropagation()}>
                        <a href={api.exportOfferUrl(c.id)} target="_blank" rel="noreferrer" className="btn xs ghost">Offer PDF</a>
                      </td>
                    </tr>
                  ))}
                  {cands.length === 0 && <tr><td colSpan={8} className="muted center" style={{ padding: 24 }}>Chưa có ứng viên phù hợp.</td></tr>}
                </tbody>
              </table>
            </div>
            <DataTablePager page={candPage} pageSize={candPageSize} totalCount={candTotal} onPageChange={setCandPage}
              onPageSizeChange={ps => { setCandPageSize(ps); setCandPage(1) }} />
          </div>
        </>
      ) : (
        <div className="card" style={{ padding: 0 }}>
          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>Mã YC</th><th>Vị trí / Chức danh</th><th>Phòng ban</th><th>Quản lý TD</th>
                  <th className="right">Tuyển / ĐB</th><th className="right">Khung lương</th><th>Ưu tiên</th><th>Trạng thái</th>
                </tr>
              </thead>
              <tbody>
                {reqs.map(r => (
                  <tr key={r.id}>
                    <td className="mono"><b>{r.code}</b></td>
                    <td><b>{r.title}</b><div className="muted">{r.employmentType} · {r.candidatesCount} ứng viên</div></td>
                    <td>{r.deptName}</td>
                    <td>{r.hiringManagerName || '—'}</td>
                    <td className="right tnum"><b>{r.hiredCount}</b> / {r.headcountTarget}</td>
                    <td className="right tnum">{fmtMoney(r.salaryMin)} – {fmtMoney(r.salaryMax)}</td>
                    <td><Badge text={r.priority} css={r.priority === 'High' ? 'danger' : 'info'} /></td>
                    <td><Badge text={r.statusText} css={r.statusCss} /></td>
                  </tr>
                ))}
                {reqs.length === 0 && <tr><td colSpan={8} className="muted center" style={{ padding: 24 }}>Chưa có yêu cầu tuyển dụng.</td></tr>}
              </tbody>
            </table>
          </div>
          <DataTablePager page={reqPage} pageSize={reqPageSize} totalCount={reqTotal} onPageChange={setReqPage}
            onPageSizeChange={ps => { setReqPageSize(ps); setReqPage(1) }} />
        </div>
      )}

      <DetailDrawer open={Boolean(openCand)} onClose={() => setOpenCand(null)}
        badge={openCand && <span className="detail-code-pill">{openCand.code}</span>}
        title={openCand?.fullName || ''} subtitle={openCand ? `${openCand.reqTitle || ''} · Nguồn: ${openCand.source}` : ''}
        footer={openCand && (
          <>
            <a href={api.exportOfferUrl(openCand.id)} target="_blank" rel="noreferrer" className="btn ghost sm">In Offer Letter PDF</a>
            <button type="button" className="btn gray sm" onClick={() => setOpenCand(null)}>Đóng</button>
          </>
        )}>
        {openCand && (
          <>
            <div className="detail-section" style={{ padding: '12px 14px' }}>
              <WorkflowStepper steps={['Nộp CV', 'Sàng lọc', 'Phỏng vấn', 'Offer', 'Nhận việc']}
                currentIdx={openCand.stage >= 6 ? 4 : openCand.stage === 5 ? 3 : openCand.stage >= 2 ? 2 : openCand.stage === 1 ? 1 : 0} />
            </div>

            <div className="detail-section">
              <div className="detail-section-head"><span>Chuyển giai đoạn Pipeline &amp; Phát hành Offer</span><Badge text={openCand.stageText} css={openCand.stageCss} /></div>
              <div style={{ padding: 14 }}>
                <div className="form-grid">
                  <Field label="Mức lương Offer (VNĐ)"><input type="number" step="500000" value={offerForm.offeredSalary} onChange={e => setOfferForm({ ...offerForm, offeredSalary: e.target.value })} /></Field>
                  <Field label="Hiệu lực Offer đến ngày"><input type="date" value={offerForm.offerValidUntil} onChange={e => setOfferForm({ ...offerForm, offerValidUntil: e.target.value })} /></Field>
                </div>
                <div style={{ marginTop: 10 }}>
                  <Field label="Ghi chú hồ sơ / Điều kiện Offer"><input value={offerForm.note} onChange={e => setOfferForm({ ...offerForm, note: e.target.value })} /></Field>
                </div>
                <label style={{ display: 'inline-flex', alignItems: 'center', gap: 6, marginTop: 10, fontWeight: 500 }}>
                  <input type="checkbox" style={{ width: 'auto' }} checked={offerForm.convertToEmployee} onChange={e => setOfferForm({ ...offerForm, convertToEmployee: e.target.checked })} />
                  Tự động tạo Hồ sơ Nhân viên &amp; Checklist Onboarding khi chuyển sang "Đã nhận việc"
                </label>
                <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap', marginTop: 12 }}>
                  <button type="button" className="btn ghost sm" onClick={() => advanceStage(2)}>Chuyển PV Vòng 1</button>
                  <button type="button" className="btn ghost sm" onClick={() => advanceStage(4)}>Chuyển PV Giám đốc</button>
                  <button type="button" className="btn sm" onClick={() => advanceStage(5)}>Gửi Offer Letter</button>
                  <button type="button" className="btn success sm" onClick={() => advanceStage(6)}>Xác nhận Nhận việc (Hire)</button>
                  <button type="button" className="btn danger sm" onClick={() => advanceStage(7)}>Từ chối</button>
                </div>
              </div>
            </div>

            <div className="detail-section">
              <div className="detail-section-head">Phiếu chấm điểm Phỏng vấn ({candScores.length})</div>
              <div style={{ padding: 14 }}>
                <div className="form-grid">
                  <Field label="Vòng PV"><input value={newScore.roundName} onChange={e => setNewScore({ ...newScore, roundName: e.target.value })} /></Field>
                  <Field label="Người phỏng vấn"><input value={newScore.interviewerName} onChange={e => setNewScore({ ...newScore, interviewerName: e.target.value })} /></Field>
                  <Field label="Chuyên môn (0-10)"><input type="number" step="0.5" min="0" max="10" value={newScore.technicalScore} onChange={e => setNewScore({ ...newScore, technicalScore: e.target.value })} /></Field>
                  <Field label="Văn hóa / Giao tiếp"><input type="number" step="0.5" min="0" max="10" value={newScore.cultureScore} onChange={e => setNewScore({ ...newScore, cultureScore: e.target.value })} /></Field>
                  <Field label="Kết luận">
                    <select value={newScore.recommendation} onChange={e => setNewScore({ ...newScore, recommendation: e.target.value })}>
                      {RECS.map((r, i) => <option key={i} value={i}>{r}</option>)}
                    </select>
                  </Field>
                  <Field label="Nhận xét"><input value={newScore.notes} onChange={e => setNewScore({ ...newScore, notes: e.target.value })} placeholder="Điểm mạnh / cần lưu ý..." /></Field>
                </div>
                <div style={{ marginTop: 10, display: 'flex', justifyContent: 'flex-end' }}>
                  <button type="button" className="btn sm" onClick={submitScorecard}>+ Lưu Scorecard</button>
                </div>
              </div>
              <div className="table-wrap" style={{ border: 'none', borderTop: '1px solid var(--border)' }}>
                <table>
                  <thead><tr><th>Vòng PV</th><th>Người chấm</th><th className="right">Tổng điểm</th><th>Kết luận</th></tr></thead>
                  <tbody>
                    {candScores.map(s => (
                      <tr key={s.id}>
                        <td><b>{s.roundName}</b><div className="muted">{s.notes || ''}</div></td>
                        <td>{s.interviewerName}</td>
                        <td className="right tnum"><b>{s.overallScore}/10</b></td>
                        <td><Badge text={s.recText} css={s.recCss} /></td>
                      </tr>
                    ))}
                    {candScores.length === 0 && <tr><td colSpan={4} className="muted center" style={{ padding: 14 }}>Chưa có phiếu chấm điểm.</td></tr>}
                  </tbody>
                </table>
              </div>
            </div>
          </>
        )}
      </DetailDrawer>

      {showNewReq && <RequisitionForm depts={depts} onClose={() => setShowNewReq(false)} onSaved={() => { setShowNewReq(false); setMsg({ ok: true, text: 'Đã tạo yêu cầu tuyển dụng.' }); loadReqs(1, reqPageSize); loadRefs() }} />}
      {showNewCand && <CandidateForm reqs={allReqs} onClose={() => setShowNewCand(false)} onSaved={() => { setShowNewCand(false); setMsg({ ok: true, text: 'Đã thêm ứng viên vào Pipeline.' }); loadCands(1, candPageSize) }} />}
    </>
  )
}

function RequisitionForm({ depts, onClose, onSaved }) {
  const [f, setF] = useState({ title: '', departmentId: depts[0]?.id || '', headcountTarget: 1, salaryMin: 15000000, salaryMax: 25000000, hiringManagerName: '', priority: 'Normal', description: '' })
  const [err, setErr] = useState('')
  const save = async () => {
    try {
      await api.saveRequisition({ ...f, departmentId: f.departmentId ? Number(f.departmentId) : null, headcountTarget: Number(f.headcountTarget), salaryMin: Number(f.salaryMin), salaryMax: Number(f.salaryMax), status: 1 })
      onSaved()
    } catch (e) { setErr(e.message) }
  }
  return (
    <Modal title="Tạo Yêu cầu Tuyển dụng (Job Requisition)" onClose={onClose}
      footer={<><button type="button" className="btn gray sm" onClick={onClose}>Hủy</button><button type="button" className="btn sm" onClick={save}>Lưu yêu cầu</button></>}>
      {err && <Flash msg={{ ok: false, text: err }} />}
      <div className="form-grid">
        <Field label="Chức danh tuyển dụng *"><input value={f.title} onChange={e => setF({ ...f, title: e.target.value })} placeholder="VD: Chuyên viên Kế toán" /></Field>
        <Field label="Phòng ban"><select value={f.departmentId} onChange={e => setF({ ...f, departmentId: e.target.value })}><option value="">—</option>{depts.map(d => <option key={d.id} value={d.id}>{d.name}</option>)}</select></Field>
        <Field label="Số lượng cần tuyển"><input type="number" min="1" value={f.headcountTarget} onChange={e => setF({ ...f, headcountTarget: e.target.value })} /></Field>
        <Field label="Người phụ trách"><input value={f.hiringManagerName} onChange={e => setF({ ...f, hiringManagerName: e.target.value })} /></Field>
        <Field label="Lương tối thiểu"><input type="number" step="500000" value={f.salaryMin} onChange={e => setF({ ...f, salaryMin: e.target.value })} /></Field>
        <Field label="Lương tối đa"><input type="number" step="500000" value={f.salaryMax} onChange={e => setF({ ...f, salaryMax: e.target.value })} /></Field>
      </div>
      <div style={{ marginTop: 10 }}><Field label="Mô tả công việc"><textarea rows={3} value={f.description} onChange={e => setF({ ...f, description: e.target.value })} /></Field></div>
    </Modal>
  )
}

function CandidateForm({ reqs, onClose, onSaved }) {
  const [f, setF] = useState({ requisitionId: reqs[0]?.id || '', fullName: '', email: '', phone: '', source: 'TopCV', expectedSalary: 18000000, resumeNote: '' })
  const [err, setErr] = useState('')
  const save = async () => {
    try {
      await api.createCandidate({ ...f, requisitionId: Number(f.requisitionId), expectedSalary: Number(f.expectedSalary) })
      onSaved()
    } catch (e) { setErr(e.message) }
  }
  return (
    <Modal title="Thêm Ứng viên vào Pipeline ATS" onClose={onClose}
      footer={<><button type="button" className="btn gray sm" onClick={onClose}>Hủy</button><button type="button" className="btn sm" onClick={save}>Lưu ứng viên</button></>}>
      {err && <Flash msg={{ ok: false, text: err }} />}
      <div className="form-grid">
        <Field label="Vị trí ứng tuyển *"><select value={f.requisitionId} onChange={e => setF({ ...f, requisitionId: e.target.value })}>{reqs.length === 0 ? <option value="">— Chưa có vị trí —</option> : reqs.map(r => <option key={r.id} value={r.id}>{r.code} · {r.title}</option>)}</select></Field>
        <Field label="Họ và tên *"><input value={f.fullName} onChange={e => setF({ ...f, fullName: e.target.value })} /></Field>
        <Field label="Email"><input type="email" value={f.email} onChange={e => setF({ ...f, email: e.target.value })} /></Field>
        <Field label="Số điện thoại"><input value={f.phone} onChange={e => setF({ ...f, phone: e.target.value })} /></Field>
        <Field label="Nguồn"><select value={f.source} onChange={e => setF({ ...f, source: e.target.value })}><option>TopCV</option><option>LinkedIn</option><option>VietnamWorks</option><option>Referral</option><option>Direct</option></select></Field>
        <Field label="Lương kỳ vọng"><input type="number" step="500000" value={f.expectedSalary} onChange={e => setF({ ...f, expectedSalary: e.target.value })} /></Field>
      </div>
      <div style={{ marginTop: 10 }}><Field label="Tóm tắt hồ sơ"><input value={f.resumeNote} onChange={e => setF({ ...f, resumeNote: e.target.value })} /></Field></div>
    </Modal>
  )
}

export function ChecklistsPage() {
  const [rows, setRows] = useState([])
  const [flowFilter, setFlowFilter] = useState('')
  const [q, setQ] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [totalCount, setTotalCount] = useState(0)
  const [emps, setEmps] = useState([])
  const [openCl, setOpenCl] = useState(null)
  const [newTask, setNewTask] = useState({ category: 'IT', title: '', assigneeRole: 'IT' })
  const [showNew, setShowNew] = useState(false)
  const [newCl, setNewCl] = useState({ employeeId: '', flowType: 0, title: '', targetDate: vnTodayIso(), notes: '' })
  const [msg, setMsg] = useState(null)

  const load = (p = page, ps = pageSize) => {
    api.checklists({ flowType: flowFilter === '' ? null : flowFilter, q, page: p, pageSize: ps }).then(r => {
      const d = r.data
      if (d?.items) {
        setRows(d.items); setTotalCount(d.totalCount); setPage(d.page)
        if (openCl) {
          const fresh = d.items.find(x => x.id === openCl.id)
          if (fresh) setOpenCl(fresh)
        }
      }
      else { setRows(d || []); setTotalCount((d || []).length) }
    }).catch(e => setMsg({ ok: false, text: e.message }))
  }

  useEffect(() => { load(page, pageSize) }, [flowFilter, page, pageSize])
  useEffect(() => {
    api.employees().then(r => {
      setEmps(r.data || [])
      if (r.data?.[0]) setNewCl(c => ({ ...c, employeeId: r.data[0].id }))
    }).catch(e => setMsg({ ok: false, text: `Không tải được danh sách nhân viên: ${e.message}` }))
  }, [])

  const toggleItem = async (itemId) => {
    try {
      const r = await api.toggleChecklistItem(itemId)
      setMsg({ ok: true, text: r.data.msg })
      load(page, pageSize)
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const addItem = async () => {
    if (!newTask.title.trim()) return
    try {
      await api.addChecklistItem(openCl.id, newTask)
      setNewTask({ category: 'IT', title: '', assigneeRole: 'IT' })
      load(page, pageSize)
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const createCl = async () => {
    try {
      await api.createChecklist({ ...newCl, employeeId: Number(newCl.employeeId), flowType: Number(newCl.flowType) })
      setShowNew(false)
      setMsg({ ok: true, text: 'Đã tạo Checklist quy trình nhân sự.' })
      load(1, pageSize)
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  useVinaPageExport({
    screenKey: 'hr-checklists',
    title: 'Onboarding & Offboarding Checklists',
    onExportExcel: () => exportCurrentTable(
      'xlsx',
      'Onboarding & Offboarding Checklists',
      ['Mã NV', 'Nhân viên', 'Phòng ban', 'Luồng', 'Tiêu đề Checklist', 'Tiến độ', 'Hạn hoàn tất', 'Trạng thái'],
      (rows || []).map(cl => [cl.employeeCode || '', cl.employeeName || '', cl.dept || '', cl.flowTypeName || '', cl.title || '', `${cl.doneCount}/${cl.totalCount} (${cl.progressPct}%)`, cl.targetDate || '', cl.statusText || '']),
      'Checklists'
    ),
    onExportPdf: () => exportCurrentTable(
      'pdf',
      'ONBOARDING & OFFBOARDING CHECKLISTS',
      ['Nhân viên', 'Luồng', 'Tiêu đề Checklist', 'Tiến độ', 'Hạn hoàn tất', 'Trạng thái'],
      (rows || []).map(cl => [`${cl.employeeName || ''} (${cl.employeeCode || ''})`, cl.flowTypeName || '', cl.title || '', `${cl.doneCount}/${cl.totalCount} (${cl.progressPct}%)`, cl.targetDate || '', cl.statusText || ''])
    )
  }, [rows])

  return (
    <>
      <div className="toolbar">
        <div>
          <h1>Onboarding &amp; Offboarding Checklists</h1>
          <div className="muted">Theo dõi bàn giao tài sản, cấp/thu hồi tài khoản MiniSSO, ký HĐLĐ và đào tạo hội nhập cho nhân sự.</div>
        </div>
        <div className="sp" />
        <input style={{ maxWidth: 185 }} placeholder="Tìm nhân viên / tiêu đề…" value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && load(1, pageSize)} />
        <select style={{ maxWidth: 195 }} value={flowFilter} onChange={e => { setFlowFilter(e.target.value); setPage(1) }}>
          <option value="">— Tất cả luồng —</option>
          {CHECKFLOWS.map((f, i) => <option key={i} value={i}>{f}</option>)}
        </select>
        <button type="button" className="btn sm" onClick={() => setShowNew(true)}>+ Tạo Checklist</button>
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      <div className="card" style={{ padding: 0 }}>
        <div className="table-wrap">
          <table>
            <thead>
              <tr><th>Nhân viên</th><th>Luồng</th><th>Tiêu đề Checklist</th><th>Tiến độ</th><th>Hạn hoàn tất</th><th>Trạng thái</th><th className="right">Thao tác</th></tr>
            </thead>
            <tbody>
              {rows.map(cl => (
                <tr key={cl.id} className="clickable" onClick={() => setOpenCl(cl)}>
                  <td><b>{cl.employeeName}</b><div className="muted mono">{cl.employeeCode} · {cl.dept}</div></td>
                  <td><Badge text={cl.flowTypeName} css={cl.flowType === 0 ? 'primary' : 'warning'} /></td>
                  <td><b>{cl.title}</b><div className="muted">{cl.notes || ''}</div></td>
                  <td style={{ minWidth: 130 }}>
                    <div style={{ display: 'flex', justifyContent: 'space-between', fontSize: 11.5, marginBottom: 4 }}>
                      <span>{cl.doneCount}/{cl.totalCount} mục</span><b>{cl.progressPct}%</b>
                    </div>
                    <div className="hr-progress"><div className="hr-progress-bar" style={{ width: `${cl.progressPct}%` }} /></div>
                  </td>
                  <td className="mono">{cl.targetDate}</td>
                  <td><Badge text={cl.statusText} css={cl.statusCss} /></td>
                  <td className="right"><span className="muted">Cập nhật →</span></td>
                </tr>
              ))}
              {rows.length === 0 && <tr><td colSpan={7} className="muted center" style={{ padding: 24 }}>Chưa có checklist.</td></tr>}
            </tbody>
          </table>
        </div>
        <DataTablePager page={page} pageSize={pageSize} totalCount={totalCount} onPageChange={setPage}
          onPageSizeChange={ps => { setPageSize(ps); setPage(1) }} />
      </div>

      <DetailDrawer open={Boolean(openCl)} onClose={() => setOpenCl(null)}
        badge={openCl && <span className="detail-code-pill">{openCl.flowTypeName}</span>}
        title={openCl?.title || ''} subtitle={openCl ? `${openCl.employeeName} (${openCl.employeeCode}) · ${openCl.doneCount}/${openCl.totalCount} hoàn tất` : ''}
        footer={<button type="button" className="btn gray sm" onClick={() => setOpenCl(null)}>Đóng</button>}>
        {openCl && (
          <>
            <div className="detail-section">
              <div className="detail-section-head"><span>Danh sách Hạng mục cần xử lý</span><Badge text={openCl.statusText} css={openCl.statusCss} /></div>
              <div style={{ padding: 12, display: 'flex', flexDirection: 'column', gap: 8 }}>
                {(openCl.items || []).map(it => (
                  <label key={it.id} style={{ display: 'flex', alignItems: 'center', gap: 10, padding: '8px 10px', borderRadius: 8, border: '1px solid var(--border)', background: it.isCompleted ? 'var(--ok-bg)' : '#fff', cursor: 'pointer', marginBottom: 0 }}>
                    <input type="checkbox" style={{ width: 'auto' }} checked={it.isCompleted} onChange={() => toggleItem(it.id)} />
                    <div style={{ flex: 1 }}>
                      <div style={{ fontWeight: 600, textDecoration: it.isCompleted ? 'line-through' : 'none' }}>{it.title}</div>
                      <div className="muted" style={{ fontSize: 11 }}>{it.category} · Phụ trách: {it.assigneeRole}{it.completedBy ? ` · Xong bởi ${it.completedBy}` : ''}</div>
                    </div>
                  </label>
                ))}
              </div>
            </div>
            <div className="detail-section" style={{ padding: 12 }}>
              <div className="form-grid" style={{ alignItems: 'end' }}>
                <Field label="Nhóm"><select value={newTask.category} onChange={e => setNewTask({ ...newTask, category: e.target.value })}><option>HR</option><option>IT</option><option>Facility</option><option>Finance</option><option>Training</option></select></Field>
                <Field label="Nội dung công việc mới"><input value={newTask.title} onChange={e => setNewTask({ ...newTask, title: e.target.value })} placeholder="VD: Bàn giao thẻ từ..." /></Field>
                <button type="button" className="btn sm" onClick={addItem}>+ Thêm mục</button>
              </div>
            </div>
          </>
        )}
      </DetailDrawer>

      {showNew && (
        <Modal title="Tạo Checklist Onboarding / Offboarding" onClose={() => setShowNew(false)}
          footer={<><button type="button" className="btn gray sm" onClick={() => setShowNew(false)}>Hủy</button><button type="button" className="btn sm" onClick={createCl}>Tạo Checklist</button></>}>
          <div className="form-grid">
            <Field label="Nhân viên"><select value={newCl.employeeId} onChange={e => setNewCl({ ...newCl, employeeId: e.target.value })}>{emps.length === 0 ? <option value="">— Chưa có nhân viên —</option> : emps.map(e => <option key={e.id} value={e.id}>{e.code} · {e.fullName}</option>)}</select></Field>
            <Field label="Loại luồng"><select value={newCl.flowType} onChange={e => setNewCl({ ...newCl, flowType: e.target.value })}>{CHECKFLOWS.map((f, i) => <option key={i} value={i}>{f}</option>)}</select></Field>
            <Field label="Tiêu đề"><input value={newCl.title} onChange={e => setNewCl({ ...newCl, title: e.target.value })} placeholder="Tự sinh nếu để trống" /></Field>
            <Field label="Hạn hoàn tất"><input type="date" value={newCl.targetDate} onChange={e => setNewCl({ ...newCl, targetDate: e.target.value })} /></Field>
          </div>
          <div style={{ marginTop: 10 }}><Field label="Ghi chú"><input value={newCl.notes} onChange={e => setNewCl({ ...newCl, notes: e.target.value })} /></Field></div>
        </Modal>
      )}
    </>
  )
}

export function PerformanceOKR() {
  const [cycles, setCycles] = useState([])
  const [reviews, setReviews] = useState([])
  const [totalCount, setTotalCount] = useState(0)
  const [cycleFilter, setCycleFilter] = useState('')
  const [statusFilter, setStatusFilter] = useState('')
  const [q, setQ] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [emps, setEmps] = useState([])
  const [openRev, setOpenRev] = useState(null)
  const [evalForm, setEvalForm] = useState({ selfScore: 85, managerScore: 85, feedback: '' })
  const [showNewRev, setShowNewRev] = useState(false)
  const [newRev, setNewRev] = useState({ cycleId: '', employeeId: '', objectiveTitle: '', keyResultsText: '', weightPct: 100, selfScore: 80 })
  const [msg, setMsg] = useState(null)

  const loadCycles = () => api.perfCycles().then(r => {
    setCycles(r.data || [])
    if (r.data?.[0] && !newRev.cycleId) setNewRev(nr => ({ ...nr, cycleId: r.data[0].id }))
  }).catch(() => {})

  const loadReviews = (p = page, ps = pageSize) => {
    api.perfReviews({ cycleId: cycleFilter || null, status: statusFilter === '' ? null : statusFilter, q, page: p, pageSize: ps }).then(r => {
      const d = r.data
      if (d?.items) { setReviews(d.items); setTotalCount(d.totalCount); setPage(d.page) }
      else { setReviews(d || []); setTotalCount((d || []).length) }
    }).catch(e => setMsg({ ok: false, text: e.message }))
  }

  useEffect(() => {
    loadCycles()
    api.employees().then(r => {
      setEmps(r.data || [])
      if (r.data?.[0]) setNewRev(nr => ({ ...nr, employeeId: r.data[0].id }))
    }).catch(() => {})
  }, [])
  useEffect(() => { loadReviews(page, pageSize) }, [cycleFilter, statusFilter, page, pageSize])

  const openDrawer = (rv) => {
    setOpenRev(rv)
    setEvalForm({ selfScore: rv.selfScore || 85, managerScore: rv.managerScore || rv.selfScore || 85, feedback: rv.feedback || '' })
  }

  const advanceReview = async (targetStatus = null) => {
    try {
      const r = await api.advancePerfReview(openRev.id, {
        selfScore: Number(evalForm.selfScore),
        managerScore: Number(evalForm.managerScore),
        feedback: evalForm.feedback,
        targetStatus
      })
      setMsg({ ok: true, text: r.data.msg })
      setOpenRev(null)
      loadReviews(page, pageSize)
      loadCycles()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const createReview = async () => {
    try {
      await api.savePerfReview({
        ...newRev,
        cycleId: Number(newRev.cycleId),
        employeeId: Number(newRev.employeeId),
        weightPct: Number(newRev.weightPct),
        selfScore: Number(newRev.selfScore)
      })
      setShowNewRev(false)
      setMsg({ ok: true, text: 'Đã tạo phiếu mục tiêu OKR/KPI mới.' })
      loadReviews(1, pageSize)
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  useVinaPageExport({
    screenKey: 'hr-performance-okr',
    title: 'Đánh giá Hiệu suất OKR / KPI',
    onExportExcel: () => exportCurrentTable(
      'xlsx',
      'Đánh giá Hiệu suất OKR / KPI',
      ['Chu kỳ', 'Mã NV', 'Nhân viên', 'Phòng ban', 'Mục tiêu OKR / KPI', 'Tự chấm', 'QL chấm', 'Tổng điểm', 'Xếp hạng', 'Trạng thái'],
      (reviews || []).map(rv => [rv.cycleCode || '', rv.employeeCode || '', rv.employeeName || '', rv.dept || '', rv.objectiveTitle || '', Number(rv.selfScore || 0), Number(rv.managerScore || 0), Number(rv.finalScore || 0), rv.ratingGrade || '', rv.statusText || '']),
      'DanhGiaOKR'
    ),
    onExportPdf: () => exportCurrentTable(
      'pdf',
      'ĐÁNH GIÁ HIỆU SUẤT OKR / KPI',
      ['Chu kỳ', 'Nhân viên', 'Mục tiêu OKR / KPI', 'Tự chấm', 'QL chấm', 'Tổng / Hạng', 'Trạng thái'],
      (reviews || []).map(rv => [rv.cycleCode || '', `${rv.employeeName || ''} (${rv.employeeCode || ''})`, rv.objectiveTitle || '', String(rv.selfScore || 0), String(rv.managerScore || 0), `${rv.finalScore || 0} (${rv.ratingGrade || ''})`, rv.statusText || ''])
    )
  }, [reviews])

  return (
    <>
      <div className="toolbar">
        <div>
          <h1>Đánh giá Hiệu suất OKR / KPI Theo Chu kỳ</h1>
          <div className="muted">Quản lý chu kỳ OKR Quý/Năm, Tự đánh giá → Quản lý chấm → Hiệu chuẩn (S/A/B/C/D).</div>
        </div>
        <div className="sp" />
        <input style={{ maxWidth: 185 }} placeholder="Tìm nhân viên / mục tiêu…" value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && loadReviews(1, pageSize)} />
        <select style={{ maxWidth: 205 }} value={cycleFilter} onChange={e => { setCycleFilter(e.target.value); setPage(1) }}>
          <option value="">— Tất cả chu kỳ —</option>
          {cycles.map(c => <option key={c.id} value={c.id}>{c.code} · {c.name}</option>)}
        </select>
        <select style={{ maxWidth: 175 }} value={statusFilter} onChange={e => { setStatusFilter(e.target.value); setPage(1) }}>
          <option value="">— Trạng thái —</option>
          {PERFSTATUS.map((s, i) => <option key={i} value={i}>{s}</option>)}
        </select>
        <button type="button" className="btn sm" onClick={() => setShowNewRev(true)}>+ Tạo OKR/KPI</button>
      </div>

      <div className="kpi-grid">
        {cycles.map(c => (
          <div key={c.id} className="kpi">
            <div className="kpi-top"><span className="kpi-label">{c.code}</span><span className="kpi-icon"><Icon name="award" /></span></div>
            <div className="kpi-val" style={{ fontSize: 18 }}>{c.avgScore > 0 ? `${c.avgScore.toFixed(1)}đ` : 'Đang chấm'}</div>
            <div className="kpi-sub"><span>{c.name}</span><Badge text={`${c.reviewCount} phiếu`} css={c.status === 1 ? 'success' : 'secondary'} /></div>
          </div>
        ))}
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      <div className="card" style={{ padding: 0 }}>
        <div className="table-wrap">
          <table>
            <thead>
              <tr>
                <th>Chu kỳ</th><th>Nhân viên</th><th>Mục tiêu OKR / KPI</th>
                <th className="right">Tự chấm</th><th className="right">QL chấm</th><th className="right">Tổng / Hạng</th><th>Trạng thái</th>
              </tr>
            </thead>
            <tbody>
              {reviews.map(rv => (
                <tr key={rv.id} className="clickable" onClick={() => openDrawer(rv)}>
                  <td className="mono">{rv.cycleCode}</td>
                  <td><b>{rv.employeeName}</b><div className="muted mono">{rv.employeeCode} · {rv.dept}</div></td>
                  <td><b>{rv.objectiveTitle}</b><div className="muted">{rv.keyResultsText}</div></td>
                  <td className="right tnum">{rv.selfScore}</td>
                  <td className="right tnum">{rv.managerScore}</td>
                  <td className="right tnum"><b>{rv.finalScore}</b> <Badge text={rv.ratingGrade} css={rv.ratingGrade === 'S' || rv.ratingGrade === 'A' ? 'success' : 'info'} /></td>
                  <td><Badge text={rv.statusText} css={rv.statusCss} /></td>
                </tr>
              ))}
              {reviews.length === 0 && <tr><td colSpan={7} className="muted center" style={{ padding: 24 }}>Chưa có phiếu OKR/KPI.</td></tr>}
            </tbody>
          </table>
        </div>
        <DataTablePager page={page} pageSize={pageSize} totalCount={totalCount} onPageChange={setPage}
          onPageSizeChange={ps => { setPageSize(ps); setPage(1) }} />
      </div>

      <DetailDrawer open={Boolean(openRev)} onClose={() => setOpenRev(null)}
        badge={openRev && <span className="detail-code-pill">{openRev.cycleCode} · Hạng {openRev.ratingGrade}</span>}
        title={openRev ? `${openRev.employeeName} — ${openRev.objectiveTitle}` : ''}
        subtitle={openRev ? `Người đánh giá: ${openRev.reviewerName} · Điểm tổng hợp: ${openRev.finalScore}` : ''}
        footer={<button type="button" className="btn gray sm" onClick={() => setOpenRev(null)}>Đóng</button>}>
        {openRev && (
          <>
            <div className="detail-section" style={{ padding: '12px 14px' }}>
              <WorkflowStepper steps={['Mục tiêu', 'NV tự chấm', 'QL đánh giá', 'Hiệu chuẩn', 'Xác nhận']} currentIdx={openRev.status} />
            </div>
            <div className="detail-section">
              <div className="detail-section-head">Chấm điểm &amp; Hiệu chuẩn OKR (30% Tự chấm + 70% Quản lý)</div>
              <div style={{ padding: 14 }}>
                <div className="muted" style={{ marginBottom: 10 }}><b>Key Results:</b> {openRev.keyResultsText || '—'}</div>
                <div className="form-grid">
                  <Field label="Điểm NV tự chấm (0–100)"><input type="number" min="0" max="100" value={evalForm.selfScore} onChange={e => setEvalForm({ ...evalForm, selfScore: e.target.value })} /></Field>
                  <Field label="Điểm Quản lý đánh giá (0–100)"><input type="number" min="0" max="100" value={evalForm.managerScore} onChange={e => setEvalForm({ ...evalForm, managerScore: e.target.value })} /></Field>
                </div>
                <div style={{ marginTop: 10 }}><Field label="Nhận xét / Kế hoạch phát triển"><textarea rows={3} value={evalForm.feedback} onChange={e => setEvalForm({ ...evalForm, feedback: e.target.value })} /></Field></div>
                <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap', marginTop: 12 }}>
                  <button type="button" className="btn ghost sm" onClick={() => advanceReview(1)}>Gửi Tự đánh giá</button>
                  <button type="button" className="btn sm" onClick={() => advanceReview(2)}>Quản lý Đánh giá</button>
                  <button type="button" className="btn success sm" onClick={() => advanceReview(3)}>Hiệu chuẩn (Calibrate)</button>
                  <button type="button" className="btn ghost sm" onClick={() => advanceReview(4)}>NV Xác nhận</button>
                </div>
              </div>
            </div>
          </>
        )}
      </DetailDrawer>

      {showNewRev && (
        <Modal title="Giao Mục tiêu OKR / KPI Mới" onClose={() => setShowNewRev(false)}
          footer={<><button type="button" className="btn gray sm" onClick={() => setShowNewRev(false)}>Hủy</button><button type="button" className="btn sm" onClick={createReview}>Lưu OKR/KPI</button></>}>
          <div className="form-grid">
            <Field label="Chu kỳ"><select value={newRev.cycleId} onChange={e => setNewRev({ ...newRev, cycleId: e.target.value })}>{cycles.length === 0 ? <option value="">— Chưa có chu kỳ —</option> : cycles.map(c => <option key={c.id} value={c.id}>{c.code} · {c.name}</option>)}</select></Field>
            <Field label="Nhân viên"><select value={newRev.employeeId} onChange={e => setNewRev({ ...newRev, employeeId: e.target.value })}>{emps.length === 0 ? <option value="">— Chưa có nhân viên —</option> : emps.map(e => <option key={e.id} value={e.id}>{e.code} · {e.fullName}</option>)}</select></Field>
            <Field label="Mục tiêu chính *"><input value={newRev.objectiveTitle} onChange={e => setNewRev({ ...newRev, objectiveTitle: e.target.value })} placeholder="VD: Đạt 120% doanh số quý" /></Field>
            <Field label="Điểm tự chấm ban đầu"><input type="number" min="0" max="100" value={newRev.selfScore} onChange={e => setNewRev({ ...newRev, selfScore: e.target.value })} /></Field>
          </div>
          <div style={{ marginTop: 10 }}><Field label="Key Results chi tiết"><textarea rows={3} value={newRev.keyResultsText} onChange={e => setNewRev({ ...newRev, keyResultsText: e.target.value })} /></Field></div>
        </Modal>
      )}
    </>
  )
}
