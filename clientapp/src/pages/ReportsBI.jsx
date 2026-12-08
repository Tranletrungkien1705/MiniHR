import React, { useEffect, useState } from 'react'
import { api, fmtMoney } from '../api'
import { Badge, DataTablePager, EnterpriseDonutChart, Flash, HorizontalBarChart, Icon } from '../components/EnterprisePrimitives'

export function ReportsBI() {
  const [period, setPeriod] = useState('')
  const [rep, setRep] = useState(null)
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [msg, setMsg] = useState(null)

  const load = (p = period) => {
    api.payrollCostReport(p).then(r => {
      setRep(r.data)
      if (!p && r.data?.period) setPeriod(r.data.period)
      setPage(1)
    }).catch(e => setMsg({ ok: false, text: e.message }))
  }

  useEffect(() => { load(period) }, [])

  if (!rep) return <div className="card"><Flash msg={msg} onClose={() => setMsg(null)} /><p className="muted">Đang tổng hợp báo cáo BI chi phí nhân sự…</p></div>

  const deptBars = (rep.byDepartment || []).filter(d => d.totalCtc > 0 || d.headcount > 0)
    .map(d => ({ code: d.deptCode, label: d.deptName, value: d.totalCtc }))

  const taxSlices = [
    { label: 'BHXH (NLĐ 8% + DN 17.5%)', value: Math.round((rep.totalBhxhEmp + rep.totalBhxhEr) / 1000000 * 10) / 10, color: '#00703c' },
    { label: 'BHYT (NLĐ 1.5% + DN 3%)', value: Math.round((rep.totalBhytEmp + rep.totalBhytEr) / 1000000 * 10) / 10, color: '#0284c7' },
    { label: 'BHTN + KPCĐ (2% + 2%)', value: Math.round((rep.totalBhtnEmp + rep.totalBhtnEr + rep.totalTradeUnionEr) / 1000000 * 10) / 10, color: '#d97706' },
    { label: 'Thuế TNCN', value: Math.round(rep.totalPit / 1000000 * 10) / 10, color: '#dc2626' }
  ]

  const lines = rep.lines || []
  const pagedLines = lines.slice((page - 1) * pageSize, page * pageSize)

  return (
    <>
      <div className="toolbar">
        <div>
          <h1>Báo cáo BI Chi phí Nhân sự (CTC), BHXH &amp; Thuế — Kỳ {rep.period}</h1>
          <div className="muted">Phân tích Total Cost to Company (Gross + 23.5% DN đóng), phân bổ Cost Center, nghĩa vụ BHXH/TNCN, trần OT &amp; Leaderboard Hoa hồng.</div>
        </div>
        <div className="sp" />
        <input type="month" value={period} onChange={e => { setPeriod(e.target.value); load(e.target.value) }} style={{ maxWidth: 155 }} />
        <a href={api.exportPayrollCostExcelUrl(rep.period)} className="btn ghost sm">Xuất Excel (.xlsx)</a>
        <a href={api.exportPayrollCostPdfUrl(rep.period)} target="_blank" rel="noreferrer" className="btn sm">In / Tải PDF</a>
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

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
          <div className="card-header"><h2 className="card-title">Phân bổ Total CTC theo Phòng ban</h2><span className="muted">{deptBars.length} bộ phận</span></div>
          <HorizontalBarChart data={deptBars} valueFmt={v => Math.round(v / 1000000).toLocaleString('vi-VN') + 'M'} unit="" />
        </div>
        <div className="card">
          <div className="card-header"><h2 className="card-title">Cơ cấu Nghĩa vụ BHXH &amp; Thuế (Triệu đ)</h2><span className="muted">Tổng hợp kỳ {rep.period}</span></div>
          <EnterpriseDonutChart slices={taxSlices} centerLabel="Triệu VNĐ" />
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
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        <DataTablePager page={page} pageSize={pageSize} totalCount={lines.length} onPageChange={setPage}
          onPageSizeChange={ps => { setPageSize(ps); setPage(1) }} />
      </div>
    </>
  )
}
