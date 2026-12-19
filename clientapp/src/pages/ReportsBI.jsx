import React, { useCallback, useEffect, useState } from 'react'
import { Link, useLocation, useNavigate } from 'react-router-dom'
import { api, downloadExport, exportCurrentTable, fmtDate, fmtMoney } from '../api'
import { Badge, DataTablePager, DetailDrawer, EnterpriseDonutChart, Field, Flash, HorizontalBarChart, Icon, Modal } from '../components/EnterprisePrimitives'
import { VinaSavedViewsBar, useVinaPageExport } from '../vinacore-ui/index.js'
import { PulseSubscriptionsPage, SubscribePulseModal } from './PulseSubscriptionsPage'

function DrilldownDrawer({ query, period, onClose, onNavigateEmployee }) {
  const [data, setData] = useState(null)
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [loading, setLoading] = useState(false)
  const [err, setErr] = useState('')

  const fetchDrilldown = useCallback((p = 1, ps = pageSize) => {
    if (!query) return
    setLoading(true)
    setErr('')
    api.biDrilldown({
      metric: query.metric,
      dimension: query.dimension,
      value: query.value,
      period: period || '',
      page: p,
      pageSize: ps
    })
      .then(r => { setData(r.data); setPage(r.data?.page || p) })
      .catch(e => setErr(e.message || 'Không tải được dữ liệu drill-down.'))
      .finally(() => setLoading(false))
  }, [query, period, pageSize])

  useEffect(() => {
    if (query) fetchDrilldown(1, pageSize)
    else setData(null)
  }, [query, period])

  if (!query) return null

  const items = data?.items || []
  return (
    <DetailDrawer
      open={Boolean(query)}
      onClose={onClose}
      badge={<span className="detail-code-pill">BI DRILL-DOWN</span>}
      title={data?.title || `${query.dimension}: ${query.value}`}
      subtitle={`Kỳ ${data?.period || period || 'hiện tại'} · ${data?.summary?.count ?? items.length} bản ghi`}
      footer={
        <>
          <div className="muted">Tổng giá trị: <b>{fmtMoney(data?.summary?.totalAmount || 0)}</b></div>
          <button type="button" className="btn gray sm" onClick={onClose}>Đóng</button>
        </>
      }
    >
      {err && <Flash msg={{ ok: false, text: err }} onClose={() => setErr('')} />}
      {data?.summary && (
        <div className="detail-section">
          <div className="detail-kv-grid">
            <div className="detail-kv"><div className="detail-kv-label">Số bản ghi</div><div className="detail-kv-val tnum">{data.summary.count}</div></div>
            <div className="detail-kv"><div className="detail-kv-label">Tổng cộng / Trung bình</div><div className="detail-kv-val tnum"><b>{fmtMoney(data.summary.totalAmount)}</b> (TB {fmtMoney(data.summary.avgAmount)})</div></div>
          </div>
        </div>
      )}
      <div className="card" style={{ padding: 0, marginBottom: 0 }}>
        <div className="table-wrap">
          <table>
            <thead>
              <tr><th>Mã NV</th><th>Nhân viên</th><th>Phòng ban</th><th className="right">Giá trị</th></tr>
            </thead>
            <tbody>
              {loading && <tr><td colSpan={4} className="muted center" style={{ padding: 20 }}>Đang tải dữ liệu chi tiết…</td></tr>}
              {!loading && items.map((row, idx) => (
                <tr key={idx} className={row.employeeId ? 'clickable' : undefined} onClick={() => row.employeeId && onNavigateEmployee(row.employeeId)}>
                  <td className="mono">{row.code || '—'}</td>
                  <td><b>{row.fullName || '—'}</b>{row.bracket ? <div className="muted">{row.bracket}</div> : row.changeType ? <div className="muted">{row.changeType}</div> : null}</td>
                  <td className="muted">{row.department || '—'}</td>
                  <td className="right tnum"><b style={{ color: 'var(--brand)' }}>{fmtMoney(row.amount ?? row.baseSalary ?? 0)}</b></td>
                </tr>
              ))}
              {!loading && items.length === 0 && (
                <tr><td colSpan={4} className="muted center" style={{ padding: 20 }}>Không có bản ghi chi tiết cho phân khúc này.</td></tr>
              )}
            </tbody>
          </table>
        </div>
        {data && (
          <DataTablePager
            page={page}
            pageSize={pageSize}
            totalCount={data.totalCount || items.length}
            onPageChange={(p) => fetchDrilldown(p, pageSize)}
            onPageSizeChange={(ps) => { setPageSize(ps); fetchDrilldown(1, ps) }}
          />
        )}
      </div>
    </DetailDrawer>
  )
}

function ShareSnapshotModal({ open, onClose, period, tab }) {
  const [title, setTitle] = useState(`Báo cáo BI Nhân sự Kỳ ${period || 'hiện tại'}`)
  const [expiresInDays, setExpiresInDays] = useState(7)
  const [busy, setBusy] = useState(false)
  const [result, setResult] = useState(null)
  const [err, setErr] = useState('')
  const [copied, setCopied] = useState(false)

  useEffect(() => {
    if (open) {
      setTitle(`Báo cáo BI Nhân sự Kỳ ${period || 'hiện tại'}`)
      setResult(null)
      setErr('')
      setCopied(false)
    }
  }, [open, period])

  if (!open) return null

  const handleCreate = async () => {
    setBusy(true)
    setErr('')
    try {
      const r = await api.createBiSnapshot({
        viewId: `bi-${tab}`,
        title,
        filtersJson: JSON.stringify({ period, tab }),
        expiresInDays: Number(expiresInDays)
      })
      setResult(r.data)
    } catch (e) {
      setErr(e.message || 'Tạo liên kết chia sẻ thất bại.')
    } finally {
      setBusy(false)
    }
  }

  const fullShareUrl = result ? `${window.location.origin}${result.shareUrl}` : ''
  const copyLink = async () => {
    try {
      await navigator.clipboard.writeText(fullShareUrl)
      setCopied(true)
      setTimeout(() => setCopied(false), 2000)
    } catch { /* ignore */ }
  }

  return (
    <Modal
      title="Chia sẻ Bản chụp Báo cáo BI (Read-Only)"
      onClose={onClose}
      footer={
        <>
          <button type="button" className="btn gray sm" onClick={onClose}>Đóng</button>
          {!result && (
            <button type="button" className="btn sm" disabled={busy} onClick={handleCreate}>
              {busy ? 'Đang ký HMAC…' : 'Tạo liên kết chia sẻ'}
            </button>
          )}
        </>
      }
    >
      {err && <Flash msg={{ ok: false, text: err }} />}
      {!result ? (
        <div style={{ display: 'grid', gap: 12 }}>
          <Field label="Tiêu đề bản chụp báo cáo">
            <input value={title} onChange={e => setTitle(e.target.value)} />
          </Field>
          <Field label="Thời hạn hiệu lực liên kết (tự hết hạn)">
            <select value={expiresInDays} onChange={e => setExpiresInDays(Number(e.target.value))}>
              <option value={1}>1 ngày (24 giờ)</option>
              <option value={7}>7 ngày (Khuyên dùng)</option>
              <option value={30}>30 ngày</option>
            </select>
          </Field>
          <div className="muted">
            Liên kết được ký số HMAC-SHA256, chỉ cho phép xem (Read-Only) số liệu chụp tại thời điểm tạo và tự động vô hiệu sau khi hết hạn.
          </div>
        </div>
      ) : (
        <div style={{ display: 'grid', gap: 12 }}>
          <div style={{ padding: 12, borderRadius: 10, background: 'var(--ok-bg)', border: '1px solid var(--ok-border)', color: '#065f46' }}>
            <b>Đã tạo liên kết chia sẻ có chữ ký bảo mật!</b>
            <div className="muted">Hết hạn lúc: {new Date(result.expiresAtUtc).toLocaleString('vi-VN')}</div>
          </div>
          <Field label="Liên kết chia sẻ Read-Only">
            <div style={{ display: 'flex', gap: 8 }}>
              <input readOnly className="mono" value={fullShareUrl} />
              <button type="button" className="btn sm" onClick={copyLink}>{copied ? 'Đã chép ✓' : 'Sao chép'}</button>
            </div>
          </Field>
          <div>
            <Link to={result.shareUrl} className="btn ghost sm" onClick={onClose}>Mở thử Snapshot →</Link>
          </div>
        </div>
      )}
    </Modal>
  )
}

export function ReportsBI({ initialTab = 'ctc' }) {
  const loc = useLocation()
  const navigate = useNavigate()
  const [tab, setTab] = useState(initialTab)
  const [period, setPeriod] = useState('')
  const [deptFilter, setDeptFilter] = useState('')
  const [rep, setRep] = useState(null)
  const [comp, setComp] = useState(null)
  const [snapshotMeta, setSnapshotMeta] = useState(null)
  const [drillQuery, setDrillQuery] = useState(null)
  const [shareOpen, setShareOpen] = useState(false)
  const [pulseOpen, setPulseOpen] = useState(false)
  const [audits, setAudits] = useState([])
  const [auditTotal, setAuditTotal] = useState(0)
  const [auditPage, setAuditPage] = useState(1)
  const [auditPageSize, setAuditPageSize] = useState(15)

  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [compPage, setCompPage] = useState(1)
  const [compPageSize, setCompPageSize] = useState(15)
  const [msg, setMsg] = useState(null)

  useEffect(() => { setTab(initialTab) }, [initialTab])

  const snapshotToken = (() => {
    try { return new URLSearchParams(loc.search).get('snapshot') || '' } catch { return '' }
  })()

  const load = (p = period) => {
    if (snapshotToken) {
      api.getBiSnapshot(snapshotToken).then(r => {
        const snap = r.data
        setSnapshotMeta(snap)
        if (snap?.data?.payrollCost) {
          setRep(snap.data.payrollCost)
          setPeriod(snap.data.payrollCost.period || '')
        }
        if (snap?.data?.bhxhPit) {
          setComp(snap.data.bhxhPit)
        }
      }).catch(e => setMsg({ ok: false, text: e.message || 'Liên kết Snapshot không hợp lệ hoặc đã hết hạn.' }))
      return
    }
    setSnapshotMeta(null)
    api.payrollCostReport(p).then(r => {
      setRep(r.data)
      if (!p && r.data?.period) setPeriod(r.data.period)
      setPage(1)
    }).catch(e => setMsg({ ok: false, text: e.message }))

    api.bhxhPitReport(p).then(r => {
      setComp(r.data)
      setCompPage(1)
    }).catch(e => setMsg({ ok: false, text: e.message }))
  }

  const loadAudits = (p = auditPage, ps = auditPageSize) => {
    api.auditLogs({ page: p, pageSize: ps }).then(r => {
      const d = r.data
      if (d?.items) { setAudits(d.items); setAuditTotal(d.totalCount); setAuditPage(d.page) }
      else { setAudits(d || []); setAuditTotal((d || []).length) }
    }).catch(() => {})
  }

  useEffect(() => { load(period) }, [snapshotToken])
  useEffect(() => { if (!snapshotToken) loadAudits(auditPage, auditPageSize) }, [auditPage, auditPageSize, snapshotToken])

  const activePeriod = rep?.period || comp?.period || period || ''
  useVinaPageExport({
    screenKey: `hr-reports-${tab}`,
    title: tab === 'bhxh'
      ? `BHXH D02-LT & Thuế TNCN 05/KK (${activePeriod})`
      : tab === 'audit'
        ? 'Nhật ký Kiểm toán Nhạy cảm HR'
        : `Báo cáo BI Chi phí Nhân sự CTC (${activePeriod})`,
    onExportExcel: () => {
      if (tab === 'bhxh') {
        return downloadExport(api.exportBhxhPitExcelUrl(activePeriod), `MiniHR-BHXH-TNCN-${activePeriod || 'ky'}.xlsx`)
      }
      if (tab === 'audit') {
        return exportCurrentTable(
          'xlsx',
          'Nhật ký Kiểm toán Nhạy cảm HR',
          ['Thời gian', 'Tác nhân', 'Hành động', 'Đối tượng', 'Chi tiết'],
          (audits || []).map(a => [fmtDate(a.createdAt), a.actor || '', a.action || '', `${a.entityName} #${a.entityId}`, a.summary || '']),
          'NhatKyKiemToan'
        )
      }
      return downloadExport(api.exportPayrollCostExcelUrl(activePeriod), `MiniHR-ChiPhiCTC-${activePeriod || 'ky'}.xlsx`)
    },
    onExportPdf: () => {
      if (tab === 'bhxh') {
        return downloadExport(api.exportBhxhPitPdfUrl(activePeriod), `MiniHR-BHXH-TNCN-${activePeriod || 'ky'}.pdf`)
      }
      if (tab === 'audit') {
        return exportCurrentTable(
          'pdf',
          'NHẬT KÝ KIỂM TOÁN NHẠY CẢM HR',
          ['Thời gian', 'Tác nhân', 'Hành động', 'Đối tượng', 'Chi tiết'],
          (audits || []).map(a => [fmtDate(a.createdAt), a.actor || '', a.action || '', `${a.entityName} #${a.entityId}`, a.summary || ''])
        )
      }
      return downloadExport(api.exportPayrollCostPdfUrl(activePeriod), `MiniHR-ChiPhiCTC-${activePeriod || 'ky'}.pdf`)
    }
  }, [tab, activePeriod, audits])

  if (!rep) return <div className="card"><Flash msg={msg} onClose={() => setMsg(null)} /><p className="muted">Đang tổng hợp báo cáo BI chi phí nhân sự…</p></div>

  const deptBars = (rep.byDepartment || []).filter(d => d.totalCtc > 0 || d.headcount > 0)
    .map(d => ({ code: d.deptCode, label: d.deptName, value: d.totalCtc }))

  const taxSlices = [
    { label: 'BHXH (NLĐ 8% + DN 17.5%)', value: Math.round((rep.totalBhxhEmp + rep.totalBhxhEr) / 1000000 * 10) / 10, color: '#00703c' },
    { label: 'BHYT (NLĐ 1.5% + DN 3%)', value: Math.round((rep.totalBhytEmp + rep.totalBhytEr) / 1000000 * 10) / 10, color: '#0284c7' },
    { label: 'BHTN + KPCĐ (2% + 2%)', value: Math.round((rep.totalBhtnEmp + rep.totalBhtnEr + rep.totalTradeUnionEr) / 1000000 * 10) / 10, color: '#d97706' },
    { label: 'Thuế TNCN', value: Math.round(rep.totalPit / 1000000 * 10) / 10, color: '#dc2626' }
  ]

  const lines = (rep.lines || []).filter(l => !deptFilter || l.deptName === deptFilter)
  const pagedLines = lines.slice((page - 1) * pageSize, page * pageSize)

  const compLines = comp?.lines || []
  const pagedComp = compLines.slice((compPage - 1) * compPageSize, compPage * compPageSize)

  return (
    <>
      <div className="toolbar">
        <div>
          <h1>Báo cáo BI Chi phí Nhân sự, BHXH &amp; Thuế TNCN — Kỳ {rep.period}</h1>
          <div className="muted">Phân tích Total Cost to Company, D02-LT BHXH/BHYT/BHTN, Biểu 05/KK-TNCN · Bấm vào biểu đồ để Drill-Down chi tiết.</div>
        </div>
        <div className="sp" />
        {!snapshotMeta && (
          <>
            <input type="month" value={period} onChange={e => { setPeriod(e.target.value); load(e.target.value) }} style={{ maxWidth: 155 }} />
            <button type="button" className="btn ghost sm" onClick={() => setPulseOpen(true)}>Lên lịch gửi báo cáo (Pulse)</button>
            <button type="button" className="btn ghost sm" onClick={() => setShareOpen(true)}>Chia sẻ Snapshot</button>
          </>
        )}
      </div>

      {snapshotMeta && (
        <div className="flash ok" style={{ justifyContent: 'space-between', flexWrap: 'wrap' }}>
          <span>
            <b>Bản chụp BI chia sẻ (Read-Only):</b> {snapshotMeta.title} · Tạo bởi {snapshotMeta.createdBy} · Lượt xem: {snapshotMeta.viewCount} · Hết hạn: {new Date(snapshotMeta.expiresAtUtc).toLocaleString('vi-VN')}
          </span>
          <button type="button" className="btn xs ghost" onClick={() => navigate('/reports')}>Quay về báo cáo trực tiếp</button>
        </div>
      )}

      {!snapshotMeta && (
        <VinaSavedViewsBar
          appCode="minihr"
          screenKey="bi-reports"
          apiBaseUrl="/api/v1/saved-views"
          currentFilters={{ tab, period, deptFilter }}
          defaultViews={[
            { id: 'bi-ctc', name: 'Tổng quan CTC', filters: { tab: 'ctc', deptFilter: '' } },
            { id: 'bi-bhxh', name: 'BHXH & Thuế TNCN', filters: { tab: 'bhxh', deptFilter: '' } },
            { id: 'bi-audit', name: 'Nhật ký Kiểm toán', filters: { tab: 'audit', deptFilter: '' } }
          ]}
          onApplyView={(f) => {
            if (f?.tab) setTab(f.tab)
            if (f?.period && f.period !== period) { setPeriod(f.period); load(f.period) }
            setDeptFilter(f?.deptFilter || '')
            setPage(1)
          }}
          onResetFilters={() => { setDeptFilter(''); setTab('ctc'); setPage(1) }}
        />
      )}

      <div className="hr-tabs">
        <button type="button" className={`hr-tab ${tab === 'ctc' ? 'active' : ''}`} onClick={() => setTab('ctc')}>Chi phí CTC &amp; Biến động</button>
        <button type="button" className={`hr-tab ${tab === 'bhxh' ? 'active' : ''}`} onClick={() => setTab('bhxh')}>BHXH D02-LT &amp; Thuế TNCN (05/KK)</button>
        <button type="button" className={`hr-tab ${tab === 'audit' ? 'active' : ''}`} onClick={() => setTab('audit')}>Nhật ký Kiểm toán ({auditTotal})</button>
        {!snapshotMeta && (
          <button type="button" className={`hr-tab ${tab === 'pulses' ? 'active' : ''}`} onClick={() => setTab('pulses')}>Pulse &amp; Cảnh báo Ngưỡng</button>
        )}
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      {tab === 'ctc' && (
        <>
          <div className="kpi-grid">
            <div className="kpi"><div className="kpi-top"><span className="kpi-label">Total CTC (Tổng chi DN)</span><span className="kpi-icon"><Icon name="finance" /></span></div>
              <div className="kpi-val" style={{ color: 'var(--brand)', fontSize: 19 }}>{fmtMoney(rep.totalCtc)}</div>
              <div className="kpi-sub"><span>TB {fmtMoney(rep.avgCostPerHead)} / NV</span><span className="delta-up">{rep.employeeCount} NV</span></div></div>
            <div className="kpi"><div className="kpi-top"><span className="kpi-label">Tổng Gross Pay</span><span className="kpi-icon"><Icon name="chart" /></span></div>
              <div className="kpi-val" style={{ fontSize: 19 }}>{fmtMoney(rep.totalGross)}</div>
              <div className="kpi-sub"><span>OT: {fmtMoney(rep.totalOvertimePay)} · HH: {fmtMoney(rep.totalCommission)}</span></div></div>
            <div className="kpi"><div className="kpi-top"><span className="kpi-label">DN đóng (23.5% BH+KPCĐ)</span><span className="kpi-icon"><Icon name="layers" /></span></div>
              <div className="kpi-val" style={{ fontSize: 19 }}>{fmtMoney(rep.totalEmployerIns)}</div>
              <div className="kpi-sub"><span>NLĐ 10.5%: {fmtMoney(rep.totalEmpIns)}</span></div></div>
            <div className="kpi"><div className="kpi-top"><span className="kpi-label">Thực nhận (Net) &amp; TNCN</span><span className="kpi-icon"><Icon name="award" /></span></div>
              <div className="kpi-val" style={{ color: 'var(--ok)', fontSize: 19 }}>{fmtMoney(rep.totalNet)}</div>
              <div className="kpi-sub"><span>Thuế TNCN: {fmtMoney(rep.totalPit)}</span></div></div>
          </div>

          <div className="charts-grid">
            <div className="card">
              <div className="card-header"><h2 className="card-title">Phân bổ Total CTC theo Phòng ban</h2><span className="muted">{deptBars.length} bộ phận · Bấm để drill-down</span></div>
              <HorizontalBarChart
                data={deptBars}
                valueFmt={v => Math.round(v / 1000000).toLocaleString('vi-VN') + 'M'}
                unit=""
                selectedValue={drillQuery?.dimension === 'department' ? drillQuery.value : deptFilter}
                onBarClick={(d) => {
                  setDeptFilter(prev => prev === d.label ? '' : d.label)
                  setDrillQuery({ metric: 'ctc', dimension: 'department', value: d.code || d.label })
                }}
              />
            </div>
            <div className="card">
              <div className="card-header"><h2 className="card-title">Cơ cấu Nghĩa vụ BHXH &amp; Thuế (Triệu đ)</h2><span className="muted">Bấm lát cắt để drill-down</span></div>
              <EnterpriseDonutChart
                slices={taxSlices}
                centerLabel="Triệu VNĐ"
                selectedLabel={drillQuery?.dimension === 'obligation' ? drillQuery.value : null}
                onSliceClick={(s) => {
                  const metric = s.label.includes('BHXH') ? 'bhxh' : s.label.includes('BHYT') ? 'bhyt' : s.label.includes('BHTN') ? 'bhtn' : 'pit'
                  setDrillQuery({ metric, dimension: 'obligation', value: s.label })
                }}
              />
              <div style={{ marginTop: 14, paddingTop: 10, borderTop: '1px solid #f1f5f9', fontSize: 12.5, display: 'flex', justifyContent: 'space-between', flexWrap: 'wrap', gap: 8 }}>
                <span>Chấm công kỳ: <b style={{ color: 'var(--ok)' }}>{rep.presentCount} đúng giờ</b> · <b style={{ color: 'var(--warn)' }}>{rep.lateCount} muộn</b> · <b style={{ color: 'var(--err)' }}>{rep.absentCount} vắng</b></span>
              </div>
            </div>
          </div>

          <div className="charts-grid">
            <div className="card" style={{ padding: 0 }}>
              <div className="card-header" style={{ margin: 0, padding: '14px 18px' }}>
                <h2 className="card-title">Giám sát Trần Làm thêm giờ (OT Watch — 40h/tháng · 200h/năm)</h2>
              </div>
              <div className="table-wrap">
                <table>
                  <thead><tr><th>Nhân viên</th><th className="right">OT Tháng</th><th className="right">OT Năm</th><th>Cảnh báo</th></tr></thead>
                  <tbody>
                    {(rep.otCeilingWatch || []).map(o => (
                      <tr key={o.employeeId}>
                        <td><b>{o.fullName}</b><div className="muted mono">{o.employeeCode} · {o.deptName}</div></td>
                        <td className="right tnum"><b>{o.monthHours}</b> / {o.monthlyCap}h</td>
                        <td className="right tnum">{o.ytdHours} / {o.ytdCap}h</td>
                        <td><Badge text={o.status} css={o.status === 'Vượt trần' ? 'danger' : o.status === 'Cảnh báo' ? 'warning' : 'success'} /></td>
                      </tr>
                    ))}
                    {(!rep.otCeilingWatch || rep.otCeilingWatch.length === 0) && <tr><td colSpan={4} className="muted center" style={{ padding: 18 }}>Chưa có dữ liệu OT năm nay.</td></tr>}
                  </tbody>
                </table>
              </div>
            </div>

            <div className="card" style={{ padding: 0 }}>
              <div className="card-header" style={{ margin: 0, padding: '14px 18px' }}>
                <h2 className="card-title">Bảng xếp hạng Hoa hồng Sales &amp; KTV</h2>
              </div>
              <div className="table-wrap">
                <table>
                  <thead><tr><th>Nhân viên</th><th>Mô hình</th><th className="right">Chỉ số</th><th className="right">Hoa hồng</th></tr></thead>
                  <tbody>
                    {(rep.commissionLeaderboard || []).slice(0, 8).map((c, idx) => (
                      <tr key={idx}>
                        <td><b>{c.fullName}</b><div className="muted mono">{c.employeeCode} · {c.deptName}</div></td>
                        <td><Badge text={c.mode === 0 ? 'Sales' : 'KTV'} css={c.mode === 0 ? 'primary' : 'info'} /></td>
                        <td className="right tnum">{c.mode === 0 ? fmtMoney(c.metricValue) : `${c.metricValue}h`}</td>
                        <td className="right tnum"><b style={{ color: 'var(--brand)' }}>{fmtMoney(c.finalAmount)}</b></td>
                      </tr>
                    ))}
                    {(!rep.commissionLeaderboard || rep.commissionLeaderboard.length === 0) && <tr><td colSpan={4} className="muted center" style={{ padding: 18 }}>Chưa có hoa hồng kỳ này.</td></tr>}
                  </tbody>
                </table>
              </div>
            </div>
          </div>

          <div className="card" style={{ padding: 0 }}>
            <div className="card-header" style={{ margin: 0, padding: '14px 18px' }}>
              <h2 className="card-title">Chi tiết Phân rã Quỹ lương &amp; Total CTC từng Nhân viên ({lines.length})</h2>
            </div>
            <div className="table-wrap">
              <table>
                <thead>
                  <tr>
                    <th>Mã NV</th><th>Họ tên</th><th>Phòng ban</th><th className="right">Công</th>
                    <th className="right">Gross Pay</th><th className="right">BH NLĐ</th><th className="right">TNCN</th>
                    <th className="right">Thực nhận</th><th className="right">DN 23.5%</th><th className="right">Total CTC</th>
                    <th className="right">Phiếu lương</th>
                  </tr>
                </thead>
                <tbody>
                  {pagedLines.map(l => (
                    <tr key={l.employeeId}>
                      <td className="mono">{l.employeeCode}</td><td><b>{l.employeeName}</b></td><td className="muted">{l.deptName}</td>
                      <td className="right tnum">{l.paidDays}/{l.standardDays}</td>
                      <td className="right tnum">{fmtMoney(l.grossPay)}</td>
                      <td className="right tnum">{fmtMoney(l.bhxhEmp + l.bhytEmp + l.bhtnEmp)}</td>
                      <td className="right tnum">{fmtMoney(l.pitTax)}</td>
                      <td className="right tnum"><b>{fmtMoney(l.net)}</b></td>
                      <td className="right tnum">{fmtMoney(l.bhxhEr + l.bhytEr + l.bhtnEr + l.tradeUnionEr)}</td>
                      <td className="right tnum" style={{ color: 'var(--brand)' }}><b>{fmtMoney(l.totalEmployerCost)}</b></td>
                      <td className="right"><a href={api.exportPayslipUrl(l.employeeId, rep.period)} target="_blank" rel="noreferrer" className="btn xs ghost">PDF</a></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <DataTablePager page={page} pageSize={pageSize} totalCount={lines.length} onPageChange={setPage}
              onPageSizeChange={ps => { setPageSize(ps); setPage(1) }} />
          </div>
        </>
      )}

      {tab === 'bhxh' && comp && (
        <>
          <div className="kpi-grid">
            <div className="kpi"><div className="kpi-label">Tham gia BHXH (D02-LT)</div><div className="kpi-val">{comp.eligibleCount} NV</div><div className="kpi-sub"><span>Miễn/Tạm giảm: {comp.exemptCount} NV</span></div></div>
            <div className="kpi"><div className="kpi-label">Quỹ BH NLĐ (10.5%)</div><div className="kpi-val" style={{ fontSize: 19 }}>{fmtMoney(comp.totalEmpIns)}</div><div className="kpi-sub"><span>8% BHXH + 1.5% YT + 1% TN</span></div></div>
            <div className="kpi"><div className="kpi-label">Quỹ DN + KPCĐ (23.5%)</div><div className="kpi-val" style={{ fontSize: 19, color: 'var(--brand)' }}>{fmtMoney(comp.totalErIns + comp.totalTradeUnion)}</div><div className="kpi-sub"><span>KPCĐ 2%: {fmtMoney(comp.totalTradeUnion)}</span></div></div>
            <div className="kpi"><div className="kpi-label">Tổng Thuế TNCN (05/KK)</div><div className="kpi-val" style={{ fontSize: 19, color: 'var(--err)' }}>{fmtMoney(comp.totalPitTax)}</div><div className="kpi-sub"><span>TN Tính thuế: {fmtMoney(comp.totalAssessableIncome)}</span></div></div>
          </div>

          <div className="card">
            <div className="card-header"><h2 className="card-title">Phân bố Nhân sự theo Bậc Thuế TNCN (Biểu Lũy tiến 7 bậc)</h2><span className="muted">Kỳ {comp.period} · Bấm để drill-down</span></div>
            <HorizontalBarChart
              data={(comp.bracketDistribution || []).map(b => ({ code: `B${b.bracket}`, label: b.label, value: b.employeeCount }))}
              unit="NV"
              selectedValue={drillQuery?.dimension === 'bracket' ? drillQuery.value : null}
              onBarClick={(b) => setDrillQuery({ metric: 'pit_bracket', dimension: 'bracket', value: b.code })}
            />
          </div>

          <div className="card" style={{ padding: 0 }}>
            <div className="card-header" style={{ margin: 0, padding: '14px 18px' }}>
              <h2 className="card-title">Bảng kê Chi tiết D02-LT &amp; Khấu trừ Thuế TNCN ({compLines.length} NV)</h2>
            </div>
            <div className="table-wrap">
              <table>
                <thead>
                  <tr>
                    <th>Mã NV</th><th>Nhân viên</th><th>Sổ BHXH / MST</th><th>Biến động D02-LT</th>
                    <th className="right">Quỹ BHXH/YT</th><th className="right">NLĐ 10.5%</th><th className="right">DN 23.5%</th>
                    <th className="right">TN Tính thuế</th><th className="right">Thuế TNCN</th><th className="right">Phiếu lương</th>
                  </tr>
                </thead>
                <tbody>
                  {pagedComp.map(l => (
                    <tr key={l.employeeId}>
                      <td className="mono">{l.employeeCode}</td>
                      <td><b>{l.fullName}</b><div className="muted">{l.deptName} · Vùng {l.wageRegion} · {l.dependentsCount} NPT</div></td>
                      <td className="mono" style={{ fontSize: 11.5 }}>{l.socialInsNo}<div className="muted">MST: {l.taxCode}</div></td>
                      <td><Badge text={l.changeType} css={l.insEligible ? 'success' : 'warning'} /></td>
                      <td className="right tnum">{fmtMoney(l.bhxhBhytBase)}</td>
                      <td className="right tnum">{fmtMoney(l.bhxhEmp + l.bhytEmp + l.bhtnEmp)}</td>
                      <td className="right tnum">{fmtMoney(l.bhxhEr + l.bhytEr + l.bhtnEr + l.tradeUnionEr)}</td>
                      <td className="right tnum">{fmtMoney(l.assessableIncome)}<div className="muted">{l.pitBracketLabel}</div></td>
                      <td className="right tnum"><b style={{ color: l.pitTax > 0 ? 'var(--err)' : 'var(--ok)' }}>{fmtMoney(l.pitTax)}</b></td>
                      <td className="right"><a href={api.exportPayslipUrl(l.employeeId, comp.period)} target="_blank" rel="noreferrer" className="btn xs ghost">PDF</a></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <DataTablePager page={compPage} pageSize={compPageSize} totalCount={compLines.length} onPageChange={setCompPage}
              onPageSizeChange={ps => { setCompPageSize(ps); setCompPage(1) }} />
          </div>
        </>
      )}

      {tab === 'audit' && (
        <div className="card" style={{ padding: 0 }}>
          <div className="card-header" style={{ margin: 0, padding: '14px 18px' }}>
            <h2 className="card-title">Nhật ký Kiểm toán Nhạy cảm HR &amp; Bảng lương ({auditTotal})</h2>
          </div>
          <div className="table-wrap">
            <table>
              <thead><tr><th>Thời gian</th><th>Tác nhân</th><th>Hành động</th><th>Đối tượng</th><th>Chi tiết</th></tr></thead>
              <tbody>
                {audits.map(a => (
                  <tr key={a.id}>
                    <td className="mono muted">{fmtDate(a.createdAt)}</td>
                    <td><b>{a.actor}</b></td>
                    <td><Badge text={a.action} css="primary" /></td>
                    <td className="mono">{a.entityName} #{a.entityId}</td>
                    <td>{a.summary}</td>
                  </tr>
                ))}
                {audits.length === 0 && <tr><td colSpan={5} className="muted center" style={{ padding: 24 }}>Chưa có log kiểm toán.</td></tr>}
              </tbody>
            </table>
          </div>
          <DataTablePager page={auditPage} pageSize={auditPageSize} totalCount={auditTotal} onPageChange={setAuditPage}
            onPageSizeChange={ps => { setAuditPageSize(ps); setAuditPage(1) }} />
        </div>
      )}

      {tab === 'pulses' && !snapshotMeta && (
        <PulseSubscriptionsPage embedded={true} />
      )}

      <DrilldownDrawer
        query={drillQuery}
        period={activePeriod}
        onClose={() => setDrillQuery(null)}
        onNavigateEmployee={(empId) => { setDrillQuery(null); navigate(`/employees/${empId}`) }}
      />
      <ShareSnapshotModal
        open={shareOpen}
        onClose={() => setShareOpen(false)}
        period={activePeriod}
        tab={tab}
      />
      <SubscribePulseModal
        open={pulseOpen}
        onClose={() => setPulseOpen(false)}
        defaultReportKey={tab === 'bhxh' ? 'bhxh_pit' : 'payroll_cost'}
        onSaved={(saved) => {
          setMsg({ ok: true, text: `Đã lên lịch gửi báo cáo Pulse "${saved.name}". Xem chi tiết tại mục Pulse & Cảnh báo Ngưỡng.` })
        }}
      />
    </>
  )
}
