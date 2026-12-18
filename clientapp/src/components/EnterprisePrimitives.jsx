import React, { useEffect, useMemo, useRef, useState } from 'react'

export function Badge({ text, css }) {
  return <span className={`badge ${css || 'secondary'}`}>{text}</span>
}

export function Flash({ msg, onClose }) {
  if (!msg) return null
  return (
    <div className={`flash ${msg.ok ? 'ok' : 'err'}`}>
      <span>{msg.text}</span>
      {onClose && <button type="button" className="btn xs gray" onClick={onClose}>×</button>}
    </div>
  )
}

export function Modal({ title, onClose, wide, children, footer }) {
  const downOnBackdrop = useRef(false)
  return (
    <div
      className="modal-bg"
      onMouseDown={e => { downOnBackdrop.current = e.target === e.currentTarget }}
      onClick={e => {
        if (downOnBackdrop.current && e.target === e.currentTarget) onClose()
        downOnBackdrop.current = false
      }}
    >
      <div className="modal" style={wide ? { maxWidth: 760 } : undefined}>
        <div className="modal-head"><h2>{title}</h2><button type="button" className="btn gray xs" onClick={onClose}>Đóng</button></div>
        <div className="modal-body">{children}</div>
        {footer && <div className="modal-foot">{footer}</div>}
      </div>
    </div>
  )
}

export function Field({ label, children }) {
  return <div><label>{label}</label>{children}</div>
}

export function Icon({ name, size = 16 }) {
  const props = {
    width: size, height: size, viewBox: '0 0 24 24', fill: 'none',
    stroke: 'currentColor', strokeWidth: 1.9, strokeLinecap: 'round', strokeLinejoin: 'round',
    style: { flexShrink: 0 }
  }
  switch (name) {
    case 'dashboard': return <svg {...props}><rect x="3" y="3" width="7" height="9" rx="1.5"/><rect x="14" y="3" width="7" height="5" rx="1.5"/><rect x="14" y="12" width="7" height="9" rx="1.5"/><rect x="3" y="16" width="7" height="5" rx="1.5"/></svg>
    case 'users':     return <svg {...props}><path d="M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2"/><circle cx="9" cy="7" r="4"/><path d="M22 21v-2a4 4 0 0 0-3-3.87"/><path d="M16 3.13a4 4 0 0 1 0 7.75"/></svg>
    case 'building':  return <svg {...props}><rect x="4" y="2" width="16" height="20" rx="2"/><path d="M9 22v-4h6v4"/><path d="M8 6h.01"/><path d="M16 6h.01"/><path d="M12 6h.01"/><path d="M12 10h.01"/></svg>
    case 'tree':      return <svg {...props}><rect x="9" y="2" width="6" height="5" rx="1"/><rect x="2" y="17" width="6" height="5" rx="1"/><rect x="16" y="17" width="6" height="5" rx="1"/><path d="M12 7v4"/><path d="M5 17v-3a2 2 0 0 1 2-2h10a2 2 0 0 1 2 2v3"/></svg>
    case 'clock':     return <svg {...props}><circle cx="12" cy="12" r="9"/><polyline points="12 7 12 12 15 15"/></svg>
    case 'calendar':  return <svg {...props}><rect x="3" y="4" width="18" height="18" rx="2"/><line x1="16" y1="2" x2="16" y2="6"/><line x1="8" y1="2" x2="8" y2="6"/><line x1="3" y1="10" x2="21" y2="10"/></svg>
    case 'finance':   return <svg {...props}><rect x="2" y="5" width="20" height="14" rx="2"/><path d="M2 10h20"/><path d="M6 15h4"/></svg>
    case 'award':     return <svg {...props}><circle cx="12" cy="8" r="6"/><path d="M15.477 12.89 17 22l-5-3-5 3 1.523-9.11"/></svg>
    case 'chart':     return <svg {...props}><path d="M3 3v18h18"/><path d="M18 17V9"/><path d="M13 17V5"/><path d="M8 17v-3"/></svg>
    case 'layers':    return <svg {...props}><polygon points="12 2 2 7 12 12 22 7 12 2"/><polyline points="2 17 12 22 22 17"/><polyline points="2 12 12 17 22 12"/></svg>
    case 'search':    return <svg {...props}><circle cx="11" cy="11" r="8"/><path d="m21 21-4.3-4.3"/></svg>
    case 'external':  return <svg {...props}><path d="M18 13v6a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V8a2 2 0 0 1 2-2h6"/><polyline points="15 3 21 3 21 9"/><line x1="10" y1="14" x2="21" y2="3"/></svg>
    case 'chevron-left':  return <svg {...props}><polyline points="15 18 9 12 15 6"/></svg>
    case 'chevron-right': return <svg {...props}><polyline points="9 18 15 12 9 6"/></svg>
    case 'chevron-down':  return <svg {...props}><polyline points="6 9 12 15 18 9"/></svg>
    case 'menu':          return <svg {...props}><line x1="4" y1="6" x2="20" y2="6"/><line x1="4" y1="12" x2="20" y2="12"/><line x1="4" y1="18" x2="20" y2="18"/></svg>
    case 'x':             return <svg {...props}><line x1="18" y1="6" x2="6" y2="18"/><line x1="6" y1="6" x2="18" y2="18"/></svg>
    case 'panel-left-close': return <svg {...props}><rect width="18" height="18" x="3" y="3" rx="2"/><path d="M9 3v18"/><path d="m16 15-3-3 3-3"/></svg>
    case 'panel-left-open':  return <svg {...props}><rect width="18" height="18" x="3" y="3" rx="2"/><path d="M9 3v18"/><path d="m14 9 3 3-3 3"/></svg>
    default:          return <svg {...props}><circle cx="12" cy="12" r="9"/><path d="M12 8v4l2.5 2.5"/></svg>
  }
}

export function HorizontalBarChart({ data = [], color = 'var(--brand)', valueFmt = v => v.toLocaleString('vi-VN'), unit = 'NV', onBarClick = null, selectedValue = null }) {
  const max = Math.max(1, ...data.map(d => Number(d.value) || 0))
  const total = data.reduce((a, b) => a + (Number(b.value) || 0), 0) || 1
  if (!data.length) return <div className="muted center" style={{ padding: 20 }}>Chưa có dữ liệu.</div>
  return (
    <div className="hr-hbar-list">
      {data.map((d, idx) => {
        const val = Number(d.value) || 0
        const widthPct = Math.max(val > 0 ? 4 : 0, Math.round((val / max) * 1000) / 10)
        const sharePct = ((val / total) * 100).toFixed(1)
        const interactive = typeof onBarClick === 'function'
        const isSelected = selectedValue && (selectedValue === d.code || selectedValue === d.label)
        return (
          <div
            key={idx}
            className="hr-hbar-row"
            role={interactive ? 'button' : undefined}
            tabIndex={interactive ? 0 : undefined}
            onClick={interactive ? () => onBarClick(d) : undefined}
            onKeyDown={interactive ? (e) => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); onBarClick(d) } } : undefined}
            style={interactive ? {
              cursor: 'pointer',
              padding: '4px 6px',
              margin: '0 -6px',
              borderRadius: 8,
              background: isSelected ? 'var(--brand-soft)' : undefined,
              outline: isSelected ? '1px solid var(--brand-border)' : undefined,
              transition: 'background .12s'
            } : undefined}
            title={`${d.code ? `[${d.code}] ` : ''}${d.label}: ${valueFmt(val)} (${sharePct}%)${interactive ? ' · Bấm để xem chi tiết' : ''}`}
          >
            <div className="hr-hbar-label">
              {d.code && <span className="hr-hbar-code">{d.code}</span>}
              <span className="hr-hbar-name">{d.label}</span>
            </div>
            <div className="hr-hbar-track">
              <div className="hr-hbar-fill" style={{ width: `${widthPct}%`, background: d.color || color }} />
            </div>
            <div className="hr-hbar-val tnum">{valueFmt(val)}{unit ? ` ${unit}` : ''} · {sharePct}%</div>
          </div>
        )
      })}
    </div>
  )
}

export function EnterpriseBarChart({ data = [], height = 215, color = 'var(--brand)', valueFmt = v => v.toLocaleString('vi-VN') }) {
  const max = Math.max(1, ...data.map(d => Number(d.value) || 0))
  const w = 540, padL = 42, padB = 30, padT = 18, padR = 12
  const chartW = w - padL - padR, chartH = height - padT - padB
  const step = data.length ? chartW / data.length : chartW
  const barW = Math.min(40, step * 0.56)
  return (
    <svg viewBox={`0 0 ${w} ${height}`} style={{ width: '100%', height: 'auto', display: 'block' }}>
      {[0, 0.25, 0.5, 0.75, 1].map((t, i) => {
        const y = padT + chartH * (1 - t)
        return (
          <g key={i}>
            <line x1={padL} y1={y} x2={w - padR} y2={y} stroke="#e2e8f0" strokeDasharray={t === 0 ? undefined : '3 3'} />
            <text x={padL - 6} y={y + 4} textAnchor="end" fontSize="10" fill="#64748b">{Math.round(max * t)}</text>
          </g>
        )
      })}
      {data.map((d, idx) => {
        const val = Number(d.value) || 0
        const h = (val / max) * chartH
        const x = padL + idx * step + (step - barW) / 2
        const y = padT + chartH - h
        return (
          <g key={idx}>
            <title>{`${d.label}: ${valueFmt(val)}`}</title>
            <rect x={x} y={y} width={barW} height={Math.max(3, h)} rx="5" fill={d.color || color} opacity="0.92" />
            <text x={x + barW / 2} y={y - 5} textAnchor="middle" fontSize="10.5" fontWeight="700" fill="#334155">{val > 0 ? val : ''}</text>
            <text x={x + barW / 2} y={height - 8} textAnchor="middle" fontSize="10.5" fill="#64748b">{d.label}</text>
          </g>
        )
      })}
    </svg>
  )
}

export function EnterpriseDonutChart({ slices = [], size = 164, centerLabel = 'Tổng', onSliceClick = null, selectedLabel = null }) {
  const sum = slices.reduce((a, b) => a + (Number(b.value) || 0), 0)
  const total = sum || 1
  const r = 56, c = 2 * Math.PI * r
  let offset = 0
  const interactive = typeof onSliceClick === 'function'
  return (
    <div style={{ display: 'flex', alignItems: 'center', gap: 18, flexWrap: 'wrap' }}>
      <svg width={size} height={size} viewBox="0 0 160 160">
        <circle cx="80" cy="80" r={r} fill="none" stroke="#f1f5f9" strokeWidth="19" />
        {slices.map((s, i) => {
          const val = Number(s.value) || 0
          const frac = val / total
          const el = (
            <circle
              key={i}
              cx="80"
              cy="80"
              r={r}
              fill="none"
              stroke={s.color}
              strokeWidth={selectedLabel === s.label ? '23' : '19'}
              strokeDasharray={`${frac * c} ${c}`}
              strokeDashoffset={-offset}
              transform="rotate(-90 80 80)"
              style={interactive ? { cursor: 'pointer', transition: 'stroke-width .14s' } : undefined}
              onClick={interactive ? () => onSliceClick(s) : undefined}
            >
              <title>{`${s.label}: ${val} (${Math.round(frac * 100)}%)${interactive ? ' · Bấm để xem chi tiết' : ''}`}</title>
            </circle>
          )
          offset += frac * c
          return el
        })}
        <text x="80" y="76" textAnchor="middle" fontSize="22" fontWeight="800" fill="#0f172a">{Math.round(sum * 10) / 10}</text>
        <text x="80" y="94" textAnchor="middle" fontSize="11" fill="#64748b">{centerLabel}</text>
      </svg>
      <div style={{ display: 'flex', flexDirection: 'column', gap: 5, flex: 1, minWidth: 130 }}>
        {slices.map((s, i) => (
          <div
            key={i}
            role={interactive ? 'button' : undefined}
            tabIndex={interactive ? 0 : undefined}
            onClick={interactive ? () => onSliceClick(s) : undefined}
            onKeyDown={interactive ? (e) => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); onSliceClick(s) } } : undefined}
            style={{
              display: 'flex',
              alignItems: 'center',
              justifyContent: 'space-between',
              fontSize: 12.5,
              padding: interactive ? '4px 7px' : undefined,
              borderRadius: 7,
              cursor: interactive ? 'pointer' : undefined,
              background: selectedLabel === s.label ? 'var(--brand-soft)' : undefined,
              border: selectedLabel === s.label ? '1px solid var(--brand-border)' : '1px solid transparent'
            }}
          >
            <span style={{ display: 'inline-flex', alignItems: 'center', gap: 7, color: '#334155' }}>
              <span style={{ width: 9, height: 9, borderRadius: 3, background: s.color }} />
              {s.label}
            </span>
            <b className="tnum">{s.value}</b>
          </div>
        ))}
      </div>
    </div>
  )
}

export function ShiftConflictAlert({ result, loading = false }) {
  if (loading) {
    return (
      <div style={{ padding: '8px 12px', borderRadius: 8, background: '#f8fafc', border: '1px solid #e2e8f0', fontSize: 12.5, color: 'var(--text-muted)', marginBottom: 10 }}>
        Đang kiểm tra xung đột ca làm việc &amp; lịch nghỉ phép…
      </div>
    )
  }
  if (!result) return null
  if (!result.hasConflict) {
    return (
      <div style={{ padding: '8px 12px', borderRadius: 8, background: 'var(--ok-bg)', border: '1px solid var(--ok-border)', fontSize: 12.5, color: '#065f46', marginBottom: 10 }}>
        ✓ {result.message || 'Không có xung đột lịch ca làm việc.'}
      </div>
    )
  }
  return (
    <div role="alert" style={{ padding: '10px 12px', borderRadius: 9, background: 'var(--warn-bg)', border: '1px solid var(--warn-border)', fontSize: 12.5, color: '#92400e', marginBottom: 10 }}>
      <div style={{ fontWeight: 700, marginBottom: result.conflicts?.length ? 4 : 0 }}>
        ⚠ Cảnh báo xung đột ca / phép ({result.overlapHours}h chồng lấn)
      </div>
      <div>{result.message}</div>
      {Array.isArray(result.conflicts) && result.conflicts.length > 0 && (
        <ul style={{ margin: '6px 0 0', paddingLeft: 18 }}>
          {result.conflicts.map((c, idx) => (
            <li key={idx} className="mono" style={{ fontSize: 11.5 }}>
              {c.workDate}: {c.shiftCode} ({c.shiftName}) {c.startTime}–{c.endTime} · trùng {c.overlapHours}h
            </li>
          ))}
        </ul>
      )}
    </div>
  )
}

export function DataTablePager({ page = 1, pageSize = 15, totalCount = 0, onPageChange, onPageSizeChange }) {
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize))
  const curPage = Math.min(Math.max(1, page), totalPages)
  const pages = []
  const start = Math.max(1, curPage - 2)
  const end = Math.min(totalPages, start + 4)
  for (let p = Math.max(1, end - 4); p <= end; p++) pages.push(p)

  return (
    <div className="hr-pager">
      <div className="hr-pager-info tnum">
        Trang <b>{curPage}</b> / {totalPages} · Tổng <b>{totalCount}</b> bản ghi
      </div>
      <div className="hr-pager-controls">
        <select className="hr-pager-select" value={pageSize} aria-label="Số dòng mỗi trang"
          onChange={e => onPageSizeChange(Number(e.target.value))}>
          <option value={15}>15 / trang</option>
          <option value={25}>25 / trang</option>
          <option value={50}>50 / trang</option>
        </select>
        <button type="button" className="hr-page-btn" disabled={curPage <= 1} onClick={() => onPageChange(1)} title="Trang đầu">«</button>
        <button type="button" className="hr-page-btn" disabled={curPage <= 1} onClick={() => onPageChange(curPage - 1)} title="Trang trước">‹</button>
        {pages.map(p => (
          <button key={p} type="button" className={`hr-page-btn ${p === curPage ? 'active' : ''}`} onClick={() => onPageChange(p)}>{p}</button>
        ))}
        <button type="button" className="hr-page-btn" disabled={curPage >= totalPages} onClick={() => onPageChange(curPage + 1)} title="Trang sau">›</button>
        <button type="button" className="hr-page-btn" disabled={curPage >= totalPages} onClick={() => onPageChange(totalPages)} title="Trang cuối">»</button>
      </div>
    </div>
  )
}

export function WorkflowStepper({ steps = [], currentIdx = 0 }) {
  return (
    <div className="stepper">
      {steps.map((s, i) => {
        const cls = i < currentIdx ? 'done' : i === currentIdx ? 'active' : ''
        return (
          <div key={i} className={`step-node ${cls}`}>
            <div className="step-dot">{i < currentIdx ? '✓' : i + 1}</div>
            <span className="step-label">{s}</span>
            {i < steps.length - 1 && <div className="step-line" />}
          </div>
        )
      })}
    </div>
  )
}

export function CommandPalette({ open, onClose, items = [], onNavigate }) {
  const [q, setQ] = useState('')
  const downOnBackdrop = useRef(false)
  useEffect(() => { if (!open) setQ('') }, [open])
  const filtered = useMemo(() => {
    const k = q.trim().toLowerCase()
    if (!k) return items.slice(0, 14)
    return items.filter(it => `${it.label} ${it.group || ''} ${it.path || ''}`.toLowerCase().includes(k)).slice(0, 18)
  }, [items, q])
  if (!open) return null
  return (
    <div
      className="modal-bg top"
      onMouseDown={e => { downOnBackdrop.current = e.target === e.currentTarget }}
      onClick={e => {
        if (downOnBackdrop.current && e.target === e.currentTarget) onClose()
        downOnBackdrop.current = false
      }}
    >
      <div className="modal cmd-modal">
        <input autoFocus className="cmd-input" value={q} onChange={e => setQ(e.target.value)}
          placeholder="Tìm nhanh màn hình nhân sự, làm thêm giờ, hoa hồng, bảng lương… (Esc)" />
        <div className="cmd-list">
          {filtered.length === 0 && <div className="muted center" style={{ padding: 20 }}>Không có kết quả phù hợp.</div>}
          {filtered.map((it, idx) => (
            <button key={idx} type="button" className="cmd-item" onClick={() => { onNavigate(it.path); onClose() }}>
              <span style={{ display: 'inline-flex', alignItems: 'center', gap: 9 }}>
                <Icon name={it.icon || 'dashboard'} size={15} />
                <span><b>{it.label}</b><span className="muted mono" style={{ marginLeft: 8, fontSize: 11 }}>{it.path}</span></span>
              </span>
              <span className="pill">{it.group}</span>
            </button>
          ))}
        </div>
      </div>
    </div>
  )
}

export function DetailDrawer({ open, onClose, badge, title, subtitle, footer, children }) {
  const downOnBackdrop = useRef(false)
  useEffect(() => {
    if (!open) return
    const h = (e) => { if (e.key === 'Escape') onClose() }
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [open, onClose])
  if (!open) return null
  return (
    <div
      className="detail-drawer-backdrop"
      onMouseDown={e => { downOnBackdrop.current = e.target === e.currentTarget }}
      onClick={e => {
        if (downOnBackdrop.current && e.target === e.currentTarget) onClose()
        downOnBackdrop.current = false
      }}
    >
      <div className="detail-drawer" role="dialog" aria-modal="true">
        <div className="detail-drawer-head">
          <div style={{ minWidth: 0, flex: 1 }}>
            {badge && <div style={{ marginBottom: 4 }}>{badge}</div>}
            <h2 className="detail-drawer-title">{title}</h2>
            {subtitle && <div className="detail-drawer-subtitle">{subtitle}</div>}
          </div>
          <button type="button" className="detail-drawer-close" onClick={onClose} aria-label="Đóng">✕</button>
        </div>
        <div className="detail-drawer-body">{children}</div>
        {footer && <div className="detail-drawer-foot">{footer}</div>}
      </div>
    </div>
  )
}
