import React, { useCallback, useEffect, useMemo, useState } from 'react'
import { Link } from 'react-router-dom'
import { api, exportCurrentTable, fmtDate, fmtMoney } from '../api'
import { Badge, DataTablePager, DetailDrawer, Field, Flash, Icon, Modal } from '../components/EnterprisePrimitives'
import { useVinaPageExport } from '../vinacore-ui/index.js'

const REPORT_OPTIONS = [
  { value: 'payroll_cost', label: 'Chi phí Nhân sự CTC & Quỹ lương' },
  { value: 'bhxh_pit', label: 'BHXH D02-LT & Thuế TNCN 05/KK' },
  { value: 'attendance_ot', label: 'Chuyên cần & Trần Làm thêm giờ (OT)' },
  { value: 'hr_overview', label: 'Tổng quan Nhân sự & Biến động' }
]

const SCHEDULE_OPTIONS = [
  { value: 'Daily', label: 'Hàng ngày (Daily)', defaultCron: '0 8 * * 1-5' },
  { value: 'Weekly', label: 'Hàng tuần (Weekly)', defaultCron: '0 8 * * 1' },
  { value: 'Monthly', label: 'Hàng tháng (Monthly)', defaultCron: '0 9 25 * *' },
  { value: 'Custom', label: 'Tùy chỉnh Cron', defaultCron: '0 8 * * 1' }
]

const FORMAT_OPTIONS = [
  { value: 'PDF', label: 'Đính kèm PDF (.pdf)' },
  { value: 'XLSX', label: 'Đính kèm Excel (.xlsx)' },
  { value: 'Summary', label: 'Tóm tắt KPI (Summary)' }
]

const METRIC_OPTIONS = [
  { value: 'overtime_spike', label: 'Tăng ca đột biến (OT Spike · giờ/tháng)', unit: 'giờ' },
  { value: 'attendance_drop', label: 'Sụt giảm tỷ lệ chuyên cần (%)', unit: '%' },
  { value: 'turnover_rate', label: 'Tỷ lệ nghỉ việc (Turnover · %)', unit: '%' },
  { value: 'payroll_variance', label: 'Biến động quỹ lương CTC (%)', unit: '%' }
]

const OPERATOR_OPTIONS = [
  { value: 'gt', label: 'Lớn hơn (>)' },
  { value: 'lt', label: 'Nhỏ hơn (<)' },
  { value: 'pctChange', label: 'Biến động % (pctChange >)' }
]

const SEVERITY_OPTIONS = [
  { value: 'Info', label: 'Thông tin (Info)', css: 'info' },
  { value: 'Warning', label: 'Cảnh báo (Warning)', css: 'warning' },
  { value: 'Critical', label: 'Nghiêm trọng (Critical)', css: 'danger' }
]

const CHANNEL_OPTIONS = ['Email', 'InApp', 'Webhook']

function labelOf(list, value, fallback) {
  return list.find(x => x.value === value)?.label || fallback || value || '—'
}

function severityCss(sev) {
  return SEVERITY_OPTIONS.find(x => x.value === sev)?.css || 'secondary'
}

function statusCss(status) {
  if (status === 'Acknowledged' || status === 'Resolved') return 'success'
  if (status === 'Triggered') return 'danger'
  return 'secondary'
}

function fmtDateTime(val) {
  if (!val) return 'Chưa gửi'
  try {
    return new Date(val).toLocaleString('vi-VN')
  } catch {
    return String(val)
  }
}

export function SubscribePulseModal({
  open,
  onClose,
  initialValue = null,
  defaultReportKey = 'payroll_cost',
  onSaved
}) {
  const [name, setName] = useState('')
  const [reportKey, setReportKey] = useState(defaultReportKey)
  const [pulseSchedule, setPulseSchedule] = useState('Weekly')
  const [cronExpr, setCronExpr] = useState('0 8 * * 1')
  const [format, setFormat] = useState('PDF')
  const [channels, setChannels] = useState(['Email', 'InApp'])
  const [recipientsText, setRecipientsText] = useState('quan.tm@vinacore.vn, huong.hl@vinacore.vn')
  const [isActive, setIsActive] = useState(true)
  const [busy, setBusy] = useState(false)
  const [err, setErr] = useState('')

  useEffect(() => {
    if (!open) return
    setErr('')
    if (initialValue) {
      setName(initialValue.name || '')
      setReportKey(initialValue.reportKey || defaultReportKey)
      setPulseSchedule(initialValue.pulseSchedule || 'Weekly')
      setCronExpr(initialValue.cronExpr || '0 8 * * 1')
      setFormat(initialValue.format || 'PDF')
      setChannels(Array.isArray(initialValue.channels) && initialValue.channels.length ? initialValue.channels : ['Email', 'InApp'])
      setRecipientsText(Array.isArray(initialValue.recipients) ? initialValue.recipients.join(', ') : '')
      setIsActive(initialValue.isActive ?? true)
    } else {
      setName('')
      setReportKey(defaultReportKey)
      setPulseSchedule('Weekly')
      setCronExpr('0 8 * * 1')
      setFormat('PDF')
      setChannels(['Email', 'InApp'])
      setRecipientsText('quan.tm@vinacore.vn, huong.hl@vinacore.vn')
      setIsActive(true)
    }
  }, [open, initialValue, defaultReportKey])

  if (!open) return null

  const toggleChannel = (ch) => {
    setChannels(prev => prev.includes(ch) ? prev.filter(x => x !== ch) : [...prev, ch])
  }

  const handleScheduleChange = (nextSched) => {
    setPulseSchedule(nextSched)
    const preset = SCHEDULE_OPTIONS.find(x => x.value === nextSched)?.defaultCron
    if (preset && nextSched !== 'Custom') setCronExpr(preset)
  }

  const handleSubmit = async (e) => {
    e.preventDefault()
    setBusy(true)
    setErr('')
    try {
      const recipients = recipientsText
        .split(/[,;\n]+/)
        .map(s => s.trim())
        .filter(Boolean)
      const payload = {
        name: name.trim() || undefined,
        pulseSchedule,
        reportKey,
        cronExpr: cronExpr.trim(),
        format,
        channels: channels.length ? channels : ['InApp'],
        recipients,
        filtersJson: JSON.stringify({ reportKey }),
        isActive
      }
      const res = initialValue?.id
        ? await api.updateBiPulse(initialValue.id, payload)
        : await api.createBiPulse(payload)
      if (onSaved) onSaved(res.data, Boolean(initialValue?.id))
      onClose()
    } catch (ex) {
      setErr(ex.message || 'Không thể lưu lịch gửi báo cáo Pulse.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <Modal
      title={initialValue?.id ? 'Cập nhật Lịch gửi Báo cáo (Pulse)' : 'Lên lịch Gửi báo cáo Định kỳ (Pulse)'}
      onClose={onClose}
      wide
      footer={
        <>
          <button type="button" className="btn gray sm" onClick={onClose}>Hủy</button>
          <button type="submit" form="pulse-sub-form" className="btn sm" disabled={busy}>
            {busy ? 'Đang lưu…' : (initialValue?.id ? 'Lưu cập nhật' : 'Tạo lịch Pulse')}
          </button>
        </>
      }
    >
      {err && <Flash msg={{ ok: false, text: err }} onClose={() => setErr('')} />}
      <form id="pulse-sub-form" onSubmit={handleSubmit} style={{ display: 'grid', gap: 12 }}>
        <Field label="Tên lịch gửi báo cáo *">
          <input
            value={name}
            onChange={e => setName(e.target.value)}
            placeholder="VD: Pulse Chi phí CTC Hàng tuần gửi Ban Giám đốc"
          />
        </Field>
        <div className="form-grid">
          <Field label="Nguồn báo cáo BI">
            <select value={reportKey} onChange={e => setReportKey(e.target.value)}>
              {REPORT_OPTIONS.map(o => <option key={o.value} value={o.value}>{o.label}</option>)}
            </select>
          </Field>
          <Field label="Định dạng tệp gửi">
            <select value={format} onChange={e => setFormat(e.target.value)}>
              {FORMAT_OPTIONS.map(o => <option key={o.value} value={o.value}>{o.label}</option>)}
            </select>
          </Field>
          <Field label="Chu kỳ Pulse">
            <select value={pulseSchedule} onChange={e => handleScheduleChange(e.target.value)}>
              {SCHEDULE_OPTIONS.map(o => <option key={o.value} value={o.value}>{o.label}</option>)}
            </select>
          </Field>
          <Field label="Biểu thức Cron (5 phần)">
            <input
              className="mono"
              value={cronExpr}
              onChange={e => setCronExpr(e.target.value)}
              placeholder="0 8 * * 1"
              required
            />
          </Field>
        </div>
        <div>
          <label>Kênh phân phối bản tin</label>
          <div style={{ display: 'flex', gap: 10, flexWrap: 'wrap', marginTop: 4 }}>
            {CHANNEL_OPTIONS.map(ch => (
              <label key={ch} style={{ display: 'inline-flex', alignItems: 'center', gap: 6, margin: 0, cursor: 'pointer', padding: '5px 10px', borderRadius: 8, border: '1px solid var(--border)', background: channels.includes(ch) ? 'var(--brand-soft)' : '#fff' }}>
                <input
                  type="checkbox"
                  style={{ width: 15, height: 15 }}
                  checked={channels.includes(ch)}
                  onChange={() => toggleChannel(ch)}
                />
                <span>{ch}</span>
              </label>
            ))}
          </div>
        </div>
        <Field label="Danh sách người nhận (phân cách bởi dấu phẩy)">
          <textarea
            rows={2}
            value={recipientsText}
            onChange={e => setRecipientsText(e.target.value)}
            placeholder="quan.tm@vinacore.vn, huong.hl@vinacore.vn"
          />
        </Field>
        <label style={{ display: 'inline-flex', alignItems: 'center', gap: 8, margin: 0, cursor: 'pointer' }}>
          <input
            type="checkbox"
            style={{ width: 16, height: 16 }}
            checked={isActive}
            onChange={e => setIsActive(e.target.checked)}
          />
          <span>Kích hoạt lịch gửi tự động ngay</span>
        </label>
      </form>
    </Modal>
  )
}

export function ThresholdAlertModal({ open, onClose, initialValue = null, onSaved }) {
  const [name, setName] = useState('')
  const [metricKey, setMetricKey] = useState('overtime_spike')
  const [operator, setOperator] = useState('gt')
  const [thresholdValue, setThresholdValue] = useState('35')
  const [cooldownMinutes, setCooldownMinutes] = useState('120')
  const [severity, setSeverity] = useState('Warning')
  const [channels, setChannels] = useState(['InApp', 'Email'])
  const [recipientsText, setRecipientsText] = useState('huong.hl@vinacore.vn')
  const [isActive, setIsActive] = useState(true)
  const [busy, setBusy] = useState(false)
  const [err, setErr] = useState('')

  useEffect(() => {
    if (!open) return
    setErr('')
    if (initialValue) {
      setName(initialValue.name || '')
      setMetricKey(initialValue.metricKey || 'overtime_spike')
      setOperator(initialValue.operator || 'gt')
      setThresholdValue(String(initialValue.thresholdValue ?? 35))
      setCooldownMinutes(String(initialValue.cooldownMinutes ?? 60))
      setSeverity(initialValue.severity || 'Warning')
      setChannels(Array.isArray(initialValue.channels) && initialValue.channels.length ? initialValue.channels : ['InApp', 'Email'])
      setRecipientsText(Array.isArray(initialValue.recipients) ? initialValue.recipients.join(', ') : '')
      setIsActive(initialValue.isActive ?? true)
    } else {
      setName('')
      setMetricKey('overtime_spike')
      setOperator('gt')
      setThresholdValue('35')
      setCooldownMinutes('120')
      setSeverity('Warning')
      setChannels(['InApp', 'Email'])
      setRecipientsText('huong.hl@vinacore.vn')
      setIsActive(true)
    }
  }, [open, initialValue])

  if (!open) return null

  const toggleChannel = (ch) => {
    setChannels(prev => prev.includes(ch) ? prev.filter(x => x !== ch) : [...prev, ch])
  }

  const handleSubmit = async (e) => {
    e.preventDefault()
    setBusy(true)
    setErr('')
    try {
      const recipients = recipientsText
        .split(/[,;\n]+/)
        .map(s => s.trim())
        .filter(Boolean)
      const payload = {
        name: name.trim() || undefined,
        metricKey,
        operator,
        thresholdValue: Number(thresholdValue || 0),
        cooldownMinutes: Math.max(1, Number(cooldownMinutes || 60)),
        severity,
        channels: channels.length ? channels : ['InApp'],
        recipients,
        isActive
      }
      const res = initialValue?.id
        ? await api.updateBiAlertRule(initialValue.id, payload)
        : await api.createBiAlertRule(payload)
      if (onSaved) onSaved(res.data, Boolean(initialValue?.id))
      onClose()
    } catch (ex) {
      setErr(ex.message || 'Không thể lưu quy tắc cảnh báo ngưỡng.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <Modal
      title={initialValue?.id ? 'Chỉnh sửa Quy tắc Cảnh báo Ngưỡng' : 'Thêm Quy tắc Cảnh báo Ngưỡng KPI'}
      onClose={onClose}
      wide
      footer={
        <>
          <button type="button" className="btn gray sm" onClick={onClose}>Hủy</button>
          <button type="submit" form="alert-rule-form" className="btn sm" disabled={busy}>
            {busy ? 'Đang lưu…' : (initialValue?.id ? 'Lưu cập nhật' : 'Tạo quy tắc')}
          </button>
        </>
      }
    >
      {err && <Flash msg={{ ok: false, text: err }} onClose={() => setErr('')} />}
      <form id="alert-rule-form" onSubmit={handleSubmit} style={{ display: 'grid', gap: 12 }}>
        <Field label="Tên quy tắc cảnh báo *">
          <input
            value={name}
            onChange={e => setName(e.target.value)}
            placeholder="VD: Cảnh báo Tăng ca vượt trần 35h/tháng"
          />
        </Field>
        <div className="form-grid">
          <Field label="Chỉ số giám sát (Metric)">
            <select value={metricKey} onChange={e => setMetricKey(e.target.value)}>
              {METRIC_OPTIONS.map(o => <option key={o.value} value={o.value}>{o.label}</option>)}
            </select>
          </Field>
          <Field label="Toán tử so sánh">
            <select value={operator} onChange={e => setOperator(e.target.value)}>
              {OPERATOR_OPTIONS.map(o => <option key={o.value} value={o.value}>{o.label}</option>)}
            </select>
          </Field>
          <Field label="Ngưỡng kích hoạt">
            <input
              type="number"
              step="0.01"
              min="0"
              value={thresholdValue}
              onChange={e => setThresholdValue(e.target.value)}
              required
            />
          </Field>
          <Field label="Thời gian nghỉ lặp (Cooldown · phút)">
            <input
              type="number"
              min="1"
              max="10080"
              value={cooldownMinutes}
              onChange={e => setCooldownMinutes(e.target.value)}
              required
            />
          </Field>
          <Field label="Mức độ nghiêm trọng">
            <select value={severity} onChange={e => setSeverity(e.target.value)}>
              {SEVERITY_OPTIONS.map(o => <option key={o.value} value={o.value}>{o.label}</option>)}
            </select>
          </Field>
        </div>
        <div>
          <label>Kênh thông báo khi vượt ngưỡng</label>
          <div style={{ display: 'flex', gap: 10, flexWrap: 'wrap', marginTop: 4 }}>
            {CHANNEL_OPTIONS.map(ch => (
              <label key={ch} style={{ display: 'inline-flex', alignItems: 'center', gap: 6, margin: 0, cursor: 'pointer', padding: '5px 10px', borderRadius: 8, border: '1px solid var(--border)', background: channels.includes(ch) ? 'var(--brand-soft)' : '#fff' }}>
                <input
                  type="checkbox"
                  style={{ width: 15, height: 15 }}
                  checked={channels.includes(ch)}
                  onChange={() => toggleChannel(ch)}
                />
                <span>{ch}</span>
              </label>
            ))}
          </div>
        </div>
        <Field label="Người nhận cảnh báo (Email / Nhóm)">
          <input
            value={recipientsText}
            onChange={e => setRecipientsText(e.target.value)}
            placeholder="huong.hl@vinacore.vn, quan.tm@vinacore.vn"
          />
        </Field>
        <label style={{ display: 'inline-flex', alignItems: 'center', gap: 8, margin: 0, cursor: 'pointer' }}>
          <input
            type="checkbox"
            style={{ width: 16, height: 16 }}
            checked={isActive}
            onChange={e => setIsActive(e.target.checked)}
          />
          <span>Bật giám sát quy tắc này</span>
        </label>
      </form>
    </Modal>
  )
}

export function ScheduledDigestDrawer({ open, subscription, onClose, onTested }) {
  const [busy, setBusy] = useState(false)
  const [preview, setPreview] = useState(null)
  const [err, setErr] = useState('')

  useEffect(() => {
    if (open) {
      setPreview(null)
      setErr('')
    }
  }, [open, subscription?.id])

  if (!open || !subscription) return null

  const runSendTest = async () => {
    setBusy(true)
    setErr('')
    try {
      const res = await api.sendTestBiPulse(subscription.id)
      setPreview(res.data)
      if (onTested) onTested(res.data)
    } catch (ex) {
      setErr(ex.message || 'Gửi thử bản tin thất bại.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <DetailDrawer
      open={open}
      onClose={onClose}
      badge={<span className="detail-code-pill">PULSE DIGEST · {subscription.format}</span>}
      title={subscription.name}
      subtitle={`${labelOf(REPORT_OPTIONS, subscription.reportKey)} · Cron: ${subscription.cronExpr}`}
      footer={
        <>
          <div className="muted">Cập nhật: {fmtDateTime(subscription.updatedAtUtc)}</div>
          <div style={{ display: 'flex', gap: 8 }}>
            <button type="button" className="btn gray sm" onClick={onClose}>Đóng</button>
            <button type="button" className="btn sm" disabled={busy} onClick={runSendTest}>
              {busy ? 'Đang tạo bản tin…' : 'Gửi thử bản tin ngay'}
            </button>
          </div>
        </>
      }
    >
      {err && <Flash msg={{ ok: false, text: err }} onClose={() => setErr('')} />}
      <div className="detail-section">
        <div className="detail-section-head"><span>Cấu hình lịch &amp; phân phối</span><Badge text={subscription.isActive ? 'Đang bật' : 'Tạm tắt'} css={subscription.isActive ? 'success' : 'secondary'} /></div>
        <div className="detail-kv-grid">
          <div className="detail-kv"><div className="detail-kv-label">Chu kỳ</div><div className="detail-kv-val">{labelOf(SCHEDULE_OPTIONS, subscription.pulseSchedule)}</div></div>
          <div className="detail-kv"><div className="detail-kv-label">Biểu thức Cron</div><div className="detail-kv-val mono">{subscription.cronExpr}</div></div>
          <div className="detail-kv"><div className="detail-kv-label">Kênh gửi</div><div className="detail-kv-val">{(subscription.channels || []).join(', ') || 'InApp'}</div></div>
          <div className="detail-kv"><div className="detail-kv-label">Lần gửi gần nhất</div><div className="detail-kv-val">{fmtDateTime(preview?.sentAtUtc || subscription.lastSentAtUtc)}</div></div>
          <div className="detail-kv full"><div className="detail-kv-label">Người nhận</div><div className="detail-kv-val">{(subscription.recipients || []).join(', ') || 'Chưa cấu hình email'}</div></div>
        </div>
      </div>

      {preview?.digestSummary && (
        <div className="detail-section">
          <div className="detail-section-head">
            <span>Kết quả bản tin thử nghiệm · Kỳ {preview.digestSummary.period}</span>
            <Badge text={preview.lastStatus || 'TestSent'} css="success" />
          </div>
          <div className="detail-kv-grid">
            <div className="detail-kv"><div className="detail-kv-label">Quân số hiện hữu</div><div className="detail-kv-val tnum">{preview.digestSummary.headcount} NV (nghỉ phép: {preview.digestSummary.onLeave})</div></div>
            <div className="detail-kv"><div className="detail-kv-label">Total CTC</div><div className="detail-kv-val tnum" style={{ color: 'var(--brand)' }}>{fmtMoney(preview.digestSummary.totalCtc)}</div></div>
            <div className="detail-kv"><div className="detail-kv-label">Quỹ BHXH DN đóng</div><div className="detail-kv-val tnum">{fmtMoney(preview.digestSummary.totalEmployerIns)}</div></div>
            <div className="detail-kv"><div className="detail-kv-label">Tổng Thuế TNCN</div><div className="detail-kv-val tnum">{fmtMoney(preview.digestSummary.totalPitTax)}</div></div>
            {preview.attachmentName && (
              <div className="detail-kv full">
                <div className="detail-kv-label">Tệp đính kèm đã kết xuất</div>
                <div className="detail-kv-val mono">{preview.attachmentName} ({(preview.attachmentSizeBytes / 1024).toFixed(1)} KB)</div>
              </div>
            )}
          </div>
          <div style={{ padding: '12px 14px', borderTop: '1px solid #f1f5f9' }}>
            <div className="detail-kv-label" style={{ marginBottom: 6 }}>Điểm nhấn tóm tắt (Highlights)</div>
            <ul style={{ margin: 0, paddingLeft: 18, display: 'grid', gap: 4 }}>
              {(preview.digestSummary.highlights || []).map((h, i) => (
                <li key={i} style={{ fontSize: 12.5 }}>{h}</li>
              ))}
            </ul>
          </div>
        </div>
      )}
    </DetailDrawer>
  )
}

export function AlertHistoryLog({
  events = [],
  totalCount = 0,
  page = 1,
  pageSize = 15,
  severityFilter = '',
  statusFilter = '',
  onFilterChange,
  onPageChange,
  onPageSizeChange,
  onAcknowledge,
  busyId = null
}) {
  return (
    <div className="card" style={{ padding: 0 }}>
      <div className="card-header" style={{ margin: 0, padding: '14px 18px' }}>
        <div>
          <h2 className="card-title">Nhật ký Sự kiện Cảnh báo Ngưỡng ({totalCount})</h2>
          <div className="muted">Theo dõi các lần vượt ngưỡng OT, chuyên cần, nghỉ việc và biến động quỹ lương.</div>
        </div>
        <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
          <select
            style={{ width: 'auto', minWidth: 145 }}
            aria-label="Lọc mức độ cảnh báo"
            value={severityFilter}
            onChange={e => onFilterChange?.({ severity: e.target.value, status: statusFilter })}
          >
            <option value="">— Tất cả mức độ —</option>
            {SEVERITY_OPTIONS.map(s => <option key={s.value} value={s.value}>{s.label}</option>)}
          </select>
          <select
            style={{ width: 'auto', minWidth: 155 }}
            aria-label="Lọc trạng thái cảnh báo"
            value={statusFilter}
            onChange={e => onFilterChange?.({ severity: severityFilter, status: e.target.value })}
          >
            <option value="">— Tất cả trạng thái —</option>
            <option value="Triggered">Đang kích hoạt (Triggered)</option>
            <option value="Acknowledged">Đã xác nhận (Acknowledged)</option>
          </select>
        </div>
      </div>
      <div className="table-wrap">
        <table>
          <thead>
            <tr>
              <th>Thời điểm</th>
              <th>Quy tắc &amp; Chỉ số</th>
              <th className="right">Quan sát</th>
              <th className="right">Ngưỡng</th>
              <th>Mức độ</th>
              <th>Trạng thái</th>
              <th>Chi tiết cảnh báo</th>
              <th className="right">Thao tác</th>
            </tr>
          </thead>
          <tbody>
            {events.map(ev => (
              <tr key={ev.id}>
                <td className="mono muted" style={{ whiteSpace: 'nowrap' }}>{fmtDateTime(ev.triggeredAtUtc)}</td>
                <td>
                  <b>{ev.ruleName}</b>
                  <div className="muted mono" style={{ fontSize: 11 }}>{ev.metricKey} · {ev.operator}</div>
                </td>
                <td className="right tnum"><b>{Number(ev.observedValue ?? 0).toLocaleString('vi-VN')}</b></td>
                <td className="right tnum muted">{Number(ev.thresholdValue ?? 0).toLocaleString('vi-VN')}</td>
                <td><Badge text={ev.severity} css={severityCss(ev.severity)} /></td>
                <td>
                  <Badge text={ev.status === 'Acknowledged' ? 'Đã xác nhận' : 'Kích hoạt'} css={statusCss(ev.status)} />
                  {ev.acknowledgedBy && <div className="muted" style={{ fontSize: 11 }}>Bởi {ev.acknowledgedBy}</div>}
                </td>
                <td style={{ minWidth: 220 }}>{ev.message}</td>
                <td className="right">
                  {ev.status !== 'Acknowledged' && typeof onAcknowledge === 'function' ? (
                    <button
                      type="button"
                      className="btn xs ghost"
                      disabled={busyId === ev.id}
                      onClick={() => onAcknowledge(ev.id)}
                    >
                      {busyId === ev.id ? 'Đang xử lý…' : 'Xác nhận'}
                    </button>
                  ) : (
                    <span className="muted">—</span>
                  )}
                </td>
              </tr>
            ))}
            {events.length === 0 && (
              <tr><td colSpan={8} className="muted center" style={{ padding: 24 }}>Chưa có sự kiện cảnh báo nào phù hợp bộ lọc.</td></tr>
            )}
          </tbody>
        </table>
      </div>
      <DataTablePager
        page={page}
        pageSize={pageSize}
        totalCount={totalCount}
        onPageChange={onPageChange}
        onPageSizeChange={onPageSizeChange}
      />
    </div>
  )
}

export function PulseSubscriptionsPage({ embedded = false }) {
  const [tab, setTab] = useState('pulses')
  const [pulses, setPulses] = useState([])
  const [rules, setRules] = useState([])
  const [events, setEvents] = useState([])
  const [eventsTotal, setEventsTotal] = useState(0)
  const [eventsPage, setEventsPage] = useState(1)
  const [eventsPageSize, setEventsPageSize] = useState(15)
  const [severityFilter, setSeverityFilter] = useState('')
  const [statusFilter, setStatusFilter] = useState('')

  const [pulsePage, setPulsePage] = useState(1)
  const [pulsePageSize, setPulsePageSize] = useState(15)
  const [rulePage, setRulePage] = useState(1)
  const [rulePageSize, setRulePageSize] = useState(15)

  const [q, setQ] = useState('')
  const [loading, setLoading] = useState(true)
  const [msg, setMsg] = useState(null)
  const [evalSummary, setEvalSummary] = useState(null)

  const [pulseModalOpen, setPulseModalOpen] = useState(false)
  const [editingPulse, setEditingPulse] = useState(null)
  const [ruleModalOpen, setRuleModalOpen] = useState(false)
  const [editingRule, setEditingRule] = useState(null)
  const [drawerSub, setDrawerSub] = useState(null)
  const [busyAction, setBusyAction] = useState('')
  const [ackBusyId, setAckBusyId] = useState(null)

  const loadAll = useCallback(async () => {
    setLoading(true)
    try {
      const [pRes, rRes] = await Promise.all([api.biPulses(), api.biAlertRules()])
      setPulses(pRes.data?.items || [])
      setRules(rRes.data?.items || [])
    } catch (e) {
      setMsg({ ok: false, text: e.message || 'Không tải được dữ liệu Pulse & Cảnh báo.' })
    } finally {
      setLoading(false)
    }
  }, [])

  const loadEvents = useCallback(async (p = eventsPage, ps = eventsPageSize, sev = severityFilter, st = statusFilter) => {
    try {
      const res = await api.biAlertEvents({ page: p, pageSize: ps, severity: sev, status: st })
      setEvents(res.data?.items || [])
      setEventsTotal(res.data?.totalCount || 0)
      setEventsPage(res.data?.page || p)
    } catch (e) {
      setMsg({ ok: false, text: e.message || 'Không tải được nhật ký cảnh báo.' })
    }
  }, [eventsPage, eventsPageSize, severityFilter, statusFilter])

  useEffect(() => { loadAll() }, [loadAll])
  useEffect(() => { loadEvents(eventsPage, eventsPageSize, severityFilter, statusFilter) }, [eventsPage, eventsPageSize, severityFilter, statusFilter])

  const filteredPulses = useMemo(() => {
    const k = q.trim().toLowerCase()
    if (!k) return pulses
    return pulses.filter(p => `${p.name} ${p.reportKey} ${p.pulseSchedule} ${p.format} ${(p.recipients || []).join(' ')}`.toLowerCase().includes(k))
  }, [pulses, q])

  const filteredRules = useMemo(() => {
    const k = q.trim().toLowerCase()
    if (!k) return rules
    return rules.filter(r => `${r.name} ${r.metricKey} ${r.operator} ${r.severity}`.toLowerCase().includes(k))
  }, [rules, q])

  const pagedPulses = filteredPulses.slice((pulsePage - 1) * pulsePageSize, pulsePage * pulsePageSize)
  const pagedRules = filteredRules.slice((rulePage - 1) * rulePageSize, rulePage * rulePageSize)

  useVinaPageExport(embedded ? null : {
    screenKey: `hr-bi-pulses-${tab}`,
    title: tab === 'rules'
      ? 'Quy tắc Cảnh báo Ngưỡng KPI MiniHR'
      : tab === 'events'
        ? 'Nhật ký Cảnh báo Ngưỡng MiniHR'
        : 'Lịch gửi Báo cáo BI Định kỳ (Pulse)',
    onExportExcel: () => {
      if (tab === 'rules') {
        return exportCurrentTable(
          'xlsx',
          'Quy tắc Cảnh báo Ngưỡng KPI',
          ['Tên quy tắc', 'Chỉ số', 'Điều kiện', 'Ngưỡng', 'Cooldown (phút)', 'Mức độ', 'Trạng thái'],
          filteredRules.map(r => [r.name, r.metricKey, r.operator, Number(r.thresholdValue || 0), r.cooldownMinutes, r.severity, r.isActive ? 'Đang bật' : 'Tạm tắt']),
          'QuyTacCanhBao'
        )
      }
      if (tab === 'events') {
        return exportCurrentTable(
          'xlsx',
          'Nhật ký Sự kiện Cảnh báo Ngưỡng',
          ['Thời điểm', 'Quy tắc', 'Chỉ số', 'Quan sát', 'Ngưỡng', 'Mức độ', 'Trạng thái', 'Chi tiết'],
          events.map(e => [fmtDate(e.triggeredAtUtc), e.ruleName, e.metricKey, Number(e.observedValue || 0), Number(e.thresholdValue || 0), e.severity, e.status, e.message]),
          'NhatKyCanhBao'
        )
      }
      return exportCurrentTable(
        'xlsx',
        'Lịch gửi Báo cáo BI Định kỳ (Pulse)',
        ['Tên lịch', 'Báo cáo', 'Chu kỳ', 'Cron', 'Định dạng', 'Kênh gửi', 'Người nhận', 'Trạng thái'],
        filteredPulses.map(p => [p.name, p.reportKey, p.pulseSchedule, p.cronExpr, p.format, (p.channels || []).join(', '), (p.recipients || []).join(', '), p.isActive ? 'Đang bật' : 'Tạm tắt']),
        'LichPulseBI'
      )
    },
    onExportPdf: () => {
      if (tab === 'rules') {
        return exportCurrentTable(
          'pdf',
          'QUY TẮC CẢNH BÁO NGƯỠNG KPI',
          ['Tên quy tắc', 'Chỉ số', 'Toán tử', 'Ngưỡng', 'Cooldown', 'Mức độ', 'Trạng thái'],
          filteredRules.map(r => [r.name, r.metricKey, r.operator, Number(r.thresholdValue || 0), `${r.cooldownMinutes}p`, r.severity, r.isActive ? 'Bật' : 'Tắt'])
        )
      }
      if (tab === 'events') {
        return exportCurrentTable(
          'pdf',
          'NHẬT KÝ SỰ KIỆN CẢNH BÁO NGƯỠNG',
          ['Thời điểm', 'Quy tắc', 'Quan sát', 'Ngưỡng', 'Mức độ', 'Trạng thái'],
          events.map(e => [fmtDate(e.triggeredAtUtc), e.ruleName, Number(e.observedValue || 0), Number(e.thresholdValue || 0), e.severity, e.status])
        )
      }
      return exportCurrentTable(
        'pdf',
        'LỊCH GỬI BÁO CÁO BI ĐỊNH KỲ (PULSE)',
        ['Tên lịch', 'Báo cáo', 'Chu kỳ', 'Cron', 'Định dạng', 'Trạng thái'],
        filteredPulses.map(p => [p.name, p.reportKey, p.pulseSchedule, p.cronExpr, p.format, p.isActive ? 'Đang bật' : 'Tạm tắt'])
      )
    }
  }, [embedded, tab, filteredPulses, filteredRules, events])

  const handleTogglePulseActive = async (p) => {
    setBusyAction(`pulse-${p.id}`)
    try {
      await api.updateBiPulse(p.id, {
        name: p.name,
        pulseSchedule: p.pulseSchedule,
        reportKey: p.reportKey,
        cronExpr: p.cronExpr,
        format: p.format,
        channels: p.channels,
        recipients: p.recipients,
        filtersJson: p.filtersJson,
        isActive: !p.isActive
      })
      setMsg({ ok: true, text: `Đã ${!p.isActive ? 'bật' : 'tạm tắt'} lịch gửi "${p.name}".` })
      loadAll()
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setBusyAction('')
    }
  }

  const handleDeletePulse = async (p) => {
    if (!window.confirm(`Xóa lịch gửi báo cáo "${p.name}"?`)) return
    setBusyAction(`del-pulse-${p.id}`)
    try {
      await api.deleteBiPulse(p.id)
      setMsg({ ok: true, text: `Đã xóa lịch gửi "${p.name}".` })
      loadAll()
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setBusyAction('')
    }
  }

  const handleSendTest = async (p) => {
    setBusyAction(`test-${p.id}`)
    try {
      const r = await api.sendTestBiPulse(p.id)
      setMsg({ ok: true, text: r.data?.message || `Đã gửi thử "${p.name}".` })
      setDrawerSub(p)
      loadAll()
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setBusyAction('')
    }
  }

  const handleToggleRuleActive = async (r) => {
    setBusyAction(`rule-${r.id}`)
    try {
      await api.updateBiAlertRule(r.id, {
        name: r.name,
        metricKey: r.metricKey,
        operator: r.operator,
        thresholdValue: r.thresholdValue,
        cooldownMinutes: r.cooldownMinutes,
        severity: r.severity,
        channels: r.channels,
        recipients: r.recipients,
        isActive: !r.isActive
      })
      setMsg({ ok: true, text: `Đã ${!r.isActive ? 'bật' : 'tạm tắt'} quy tắc "${r.name}".` })
      loadAll()
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setBusyAction('')
    }
  }

  const handleDeleteRule = async (r) => {
    if (!window.confirm(`Xóa quy tắc cảnh báo "${r.name}"?`)) return
    setBusyAction(`del-rule-${r.id}`)
    try {
      await api.deleteBiAlertRule(r.id)
      setMsg({ ok: true, text: `Đã xóa quy tắc "${r.name}".` })
      loadAll()
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setBusyAction('')
    }
  }

  const handleEvaluateNow = async (force = true) => {
    setBusyAction('eval-now')
    try {
      const res = await api.evaluateBiAlertsNow({ force })
      setEvalSummary(res.data)
      setMsg({
        ok: true,
        text: `Đã đánh giá ${res.data?.evaluatedCount ?? 0} quy tắc ngưỡng — kích hoạt ${res.data?.triggeredCount ?? 0} cảnh báo mới.`
      })
      loadAll()
      loadEvents(1, eventsPageSize, severityFilter, statusFilter)
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setBusyAction('')
    }
  }

  const handleAcknowledge = async (eventId) => {
    setAckBusyId(eventId)
    try {
      await api.acknowledgeBiAlertEvent(eventId)
      setMsg({ ok: true, text: `Đã xác nhận sự kiện cảnh báo #${eventId}.` })
      loadEvents(eventsPage, eventsPageSize, severityFilter, statusFilter)
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setAckBusyId(null)
    }
  }

  const activePulses = pulses.filter(p => p.isActive).length
  const activeRules = rules.filter(r => r.isActive).length
  const unackCount = events.filter(e => e.status === 'Triggered').length

  return (
    <>
      {!embedded && (
        <div className="toolbar">
          <div>
            <h1>Lịch gửi Báo cáo Tự động (Pulse) &amp; Cảnh báo Ngưỡng KPI</h1>
            <div className="muted">Cấu hình gửi bản tin BI định kỳ (PDF/XLSX/Summary) và giám sát tự động OT, chuyên cần, nghỉ việc, biến động quỹ lương.</div>
          </div>
          <div className="sp" />
          <Link to="/reports" className="btn ghost sm">← Báo cáo BI</Link>
          <button type="button" className="btn ghost sm" disabled={busyAction === 'eval-now'} onClick={() => handleEvaluateNow(true)}>
            {busyAction === 'eval-now' ? 'Đang đánh giá…' : 'Đánh giá ngưỡng ngay'}
          </button>
          <button type="button" className="btn ghost sm" onClick={() => { setEditingRule(null); setRuleModalOpen(true) }}>
            + Quy tắc ngưỡng
          </button>
          <button type="button" className="btn sm" onClick={() => { setEditingPulse(null); setPulseModalOpen(true) }}>
            + Lên lịch Pulse
          </button>
        </div>
      )}

      {embedded && (
        <div className="toolbar" style={{ marginBottom: 12 }}>
          <input
            style={{ maxWidth: 260 }}
            placeholder="Tìm lịch Pulse hoặc quy tắc ngưỡng…"
            value={q}
            onChange={e => { setQ(e.target.value); setPulsePage(1); setRulePage(1) }}
          />
          <div className="sp" />
          <button type="button" className="btn ghost sm" disabled={busyAction === 'eval-now'} onClick={() => handleEvaluateNow(true)}>
            {busyAction === 'eval-now' ? 'Đang đánh giá…' : 'Đánh giá ngưỡng ngay'}
          </button>
          <button type="button" className="btn ghost sm" onClick={() => { setEditingRule(null); setRuleModalOpen(true) }}>
            + Quy tắc ngưỡng
          </button>
          <button type="button" className="btn sm" onClick={() => { setEditingPulse(null); setPulseModalOpen(true) }}>
            + Lên lịch Pulse
          </button>
        </div>
      )}

      <Flash msg={msg} onClose={() => setMsg(null)} />

      <div className="kpi-grid">
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Lịch Pulse đang bật</span><span className="kpi-icon"><Icon name="calendar" /></span></div>
          <div className="kpi-val">{activePulses} / {pulses.length}</div>
          <div className="kpi-sub"><span>Gửi bản tin BI định kỳ</span><span className="delta-up">Hoạt động</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Quy tắc ngưỡng KPI</span><span className="kpi-icon"><Icon name="clock" /></span></div>
          <div className="kpi-val">{activeRules} / {rules.length}</div>
          <div className="kpi-sub"><span>OT · Chuyên cần · Nghỉ việc · CTC</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Sự kiện cảnh báo</span><span className="kpi-icon"><Icon name="chart" /></span></div>
          <div className="kpi-val" style={{ color: unackCount > 0 ? 'var(--err)' : 'var(--ok)' }}>{eventsTotal}</div>
          <div className="kpi-sub"><span>Chưa xác nhận (trang này): <b>{unackCount}</b></span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Kiểm tra gần nhất</span><span className="kpi-icon"><Icon name="award" /></span></div>
          <div className="kpi-val" style={{ fontSize: 15 }}>{evalSummary?.evaluatedAtUtc ? fmtDateTime(evalSummary.evaluatedAtUtc) : (rules[0]?.lastEvaluatedAtUtc ? fmtDateTime(rules[0].lastEvaluatedAtUtc) : 'Sẵn sàng')}</div>
          <div className="kpi-sub"><span>Worker tự động chu kỳ 5 phút</span></div>
        </div>
      </div>

      {evalSummary?.metrics && (
        <div className="card">
          <div className="card-header">
            <h2 className="card-title">Kết quả Đo lường Chỉ số Ngưỡng Tức thời</h2>
            <span className="muted">Đánh giá lúc {fmtDateTime(evalSummary.evaluatedAtUtc)}</span>
          </div>
          <div className="kpi-grid" style={{ marginBottom: 0 }}>
            {evalSummary.metrics.map(m => (
              <div key={m.metricKey} className="kpi" style={{ boxShadow: 'none' }}>
                <div className="kpi-label">{m.label}</div>
                <div className="kpi-val" style={{ fontSize: 18 }}>
                  {m.unit === 'VNĐ' ? fmtMoney(m.observedValue) : `${Number(m.observedValue).toLocaleString('vi-VN')} ${m.unit}`}
                </div>
                <div className="muted" style={{ fontSize: 11.5 }}>{m.detailText}</div>
              </div>
            ))}
          </div>
        </div>
      )}

      <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 10, flexWrap: 'wrap', marginBottom: 14 }}>
        <div className="hr-tabs" style={{ marginBottom: 0 }}>
          <button type="button" className={`hr-tab ${tab === 'pulses' ? 'active' : ''}`} onClick={() => setTab('pulses')}>
            Lịch gửi Pulse ({filteredPulses.length})
          </button>
          <button type="button" className={`hr-tab ${tab === 'rules' ? 'active' : ''}`} onClick={() => setTab('rules')}>
            Quy tắc Ngưỡng ({filteredRules.length})
          </button>
          <button type="button" className={`hr-tab ${tab === 'events' ? 'active' : ''}`} onClick={() => setTab('events')}>
            Nhật ký Cảnh báo ({eventsTotal})
          </button>
        </div>
        {!embedded && (
          <input
            style={{ maxWidth: 250 }}
            placeholder="Tìm lịch Pulse hoặc quy tắc…"
            value={q}
            onChange={e => { setQ(e.target.value); setPulsePage(1); setRulePage(1) }}
          />
        )}
      </div>

      {tab === 'pulses' && (
        <div className="card" style={{ padding: 0 }}>
          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>Tên lịch gửi</th>
                  <th>Báo cáo BI</th>
                  <th>Chu kỳ / Cron</th>
                  <th>Định dạng</th>
                  <th>Kênh &amp; Người nhận</th>
                  <th>Gửi gần nhất</th>
                  <th>Trạng thái</th>
                  <th className="right">Thao tác</th>
                </tr>
              </thead>
              <tbody>
                {loading && <tr><td colSpan={8} className="muted center" style={{ padding: 20 }}>Đang tải danh sách Pulse…</td></tr>}
                {!loading && pagedPulses.map(p => (
                  <tr key={p.id}>
                    <td>
                      <b>{p.name}</b>
                      <div className="muted" style={{ fontSize: 11.5 }}>Tạo bởi {p.createdBy}</div>
                    </td>
                    <td>{labelOf(REPORT_OPTIONS, p.reportKey)}</td>
                    <td>
                      <Badge text={p.pulseSchedule} css="primary" />
                      <div className="mono muted" style={{ fontSize: 11.5, marginTop: 3 }}>{p.cronExpr}</div>
                    </td>
                    <td><Badge text={p.format} css={p.format === 'PDF' ? 'info' : p.format === 'XLSX' ? 'success' : 'secondary'} /></td>
                    <td>
                      <div style={{ display: 'flex', gap: 4, flexWrap: 'wrap' }}>
                        {(p.channels || []).map(c => <span key={c} className="pill">{c}</span>)}
                      </div>
                      <div className="muted" style={{ fontSize: 11.5, marginTop: 3 }}>
                        {(p.recipients || []).join(', ') || 'Chưa gắn người nhận'}
                      </div>
                    </td>
                    <td className="muted" style={{ whiteSpace: 'nowrap' }}>
                      {fmtDateTime(p.lastSentAtUtc)}
                      {p.lastStatus && <div style={{ fontSize: 11 }} className="mono">{p.lastStatus}</div>}
                    </td>
                    <td>
                      <button
                        type="button"
                        className="btn xs ghost"
                        disabled={busyAction === `pulse-${p.id}`}
                        onClick={() => handleTogglePulseActive(p)}
                      >
                        <Badge text={p.isActive ? 'Đang bật' : 'Tạm tắt'} css={p.isActive ? 'success' : 'secondary'} />
                      </button>
                    </td>
                    <td className="right">
                      <div style={{ display: 'inline-flex', gap: 6, flexWrap: 'nowrap' }}>
                        <button type="button" className="btn xs" disabled={busyAction === `test-${p.id}`} onClick={() => handleSendTest(p)}>
                          {busyAction === `test-${p.id}` ? 'Đang gửi…' : 'Gửi thử'}
                        </button>
                        <button type="button" className="btn xs ghost" onClick={() => setDrawerSub(p)}>Xem bản tin</button>
                        <button type="button" className="btn xs ghost" onClick={() => { setEditingPulse(p); setPulseModalOpen(true) }}>Sửa</button>
                        <button type="button" className="btn xs danger" disabled={busyAction === `del-pulse-${p.id}`} onClick={() => handleDeletePulse(p)}>Xóa</button>
                      </div>
                    </td>
                  </tr>
                ))}
                {!loading && pagedPulses.length === 0 && (
                  <tr><td colSpan={8} className="muted center" style={{ padding: 24 }}>Chưa có lịch gửi Pulse nào.</td></tr>
                )}
              </tbody>
            </table>
          </div>
          <DataTablePager
            page={pulsePage}
            pageSize={pulsePageSize}
            totalCount={filteredPulses.length}
            onPageChange={setPulsePage}
            onPageSizeChange={ps => { setPulsePageSize(ps); setPulsePage(1) }}
          />
        </div>
      )}

      {tab === 'rules' && (
        <div className="card" style={{ padding: 0 }}>
          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>Tên quy tắc</th>
                  <th>Chỉ số KPI</th>
                  <th>Điều kiện ngưỡng</th>
                  <th className="right">Cooldown</th>
                  <th>Mức độ</th>
                  <th>Kích hoạt gần nhất</th>
                  <th>Trạng thái</th>
                  <th className="right">Thao tác</th>
                </tr>
              </thead>
              <tbody>
                {loading && <tr><td colSpan={8} className="muted center" style={{ padding: 20 }}>Đang tải quy tắc cảnh báo…</td></tr>}
                {!loading && pagedRules.map(r => (
                  <tr key={r.id}>
                    <td>
                      <b>{r.name}</b>
                      <div className="muted" style={{ fontSize: 11.5 }}>{(r.channels || []).join(', ')} · {(r.recipients || []).join(', ') || 'InApp'}</div>
                    </td>
                    <td>{labelOf(METRIC_OPTIONS, r.metricKey)}</td>
                    <td className="mono">
                      {r.operator} <b>{Number(r.thresholdValue ?? 0).toLocaleString('vi-VN')}</b>
                    </td>
                    <td className="right tnum">{r.cooldownMinutes} phút</td>
                    <td><Badge text={r.severity} css={severityCss(r.severity)} /></td>
                    <td className="muted" style={{ whiteSpace: 'nowrap' }}>{r.lastTriggeredAtUtc ? fmtDateTime(r.lastTriggeredAtUtc) : 'Chưa kích hoạt'}</td>
                    <td>
                      <button
                        type="button"
                        className="btn xs ghost"
                        disabled={busyAction === `rule-${r.id}`}
                        onClick={() => handleToggleRuleActive(r)}
                      >
                        <Badge text={r.isActive ? 'Đang bật' : 'Tạm tắt'} css={r.isActive ? 'success' : 'secondary'} />
                      </button>
                    </td>
                    <td className="right">
                      <div style={{ display: 'inline-flex', gap: 6, flexWrap: 'nowrap' }}>
                        <button type="button" className="btn xs ghost" onClick={() => { setEditingRule(r); setRuleModalOpen(true) }}>Sửa</button>
                        <button type="button" className="btn xs danger" disabled={busyAction === `del-rule-${r.id}`} onClick={() => handleDeleteRule(r)}>Xóa</button>
                      </div>
                    </td>
                  </tr>
                ))}
                {!loading && pagedRules.length === 0 && (
                  <tr><td colSpan={8} className="muted center" style={{ padding: 24 }}>Chưa có quy tắc cảnh báo ngưỡng nào.</td></tr>
                )}
              </tbody>
            </table>
          </div>
          <DataTablePager
            page={rulePage}
            pageSize={rulePageSize}
            totalCount={filteredRules.length}
            onPageChange={setRulePage}
            onPageSizeChange={ps => { setRulePageSize(ps); setRulePage(1) }}
          />
        </div>
      )}

      {tab === 'events' && (
        <AlertHistoryLog
          events={events}
          totalCount={eventsTotal}
          page={eventsPage}
          pageSize={eventsPageSize}
          severityFilter={severityFilter}
          statusFilter={statusFilter}
          onFilterChange={({ severity, status }) => {
            setSeverityFilter(severity)
            setStatusFilter(status)
            setEventsPage(1)
          }}
          onPageChange={setEventsPage}
          onPageSizeChange={ps => { setEventsPageSize(ps); setEventsPage(1) }}
          onAcknowledge={handleAcknowledge}
          busyId={ackBusyId}
        />
      )}

      <SubscribePulseModal
        open={pulseModalOpen}
        onClose={() => setPulseModalOpen(false)}
        initialValue={editingPulse}
        onSaved={(saved, isEdit) => {
          setMsg({ ok: true, text: isEdit ? `Đã cập nhật lịch Pulse "${saved.name}".` : `Đã tạo lịch Pulse "${saved.name}".` })
          loadAll()
        }}
      />

      <ThresholdAlertModal
        open={ruleModalOpen}
        onClose={() => setRuleModalOpen(false)}
        initialValue={editingRule}
        onSaved={(saved, isEdit) => {
          setMsg({ ok: true, text: isEdit ? `Đã cập nhật quy tắc "${saved.name}".` : `Đã tạo quy tắc "${saved.name}".` })
          loadAll()
        }}
      />

      <ScheduledDigestDrawer
        open={Boolean(drawerSub)}
        subscription={drawerSub}
        onClose={() => setDrawerSub(null)}
        onTested={() => loadAll()}
      />
    </>
  )
}
