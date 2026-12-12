import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { Routes, Route, NavLink, Outlet, useLocation, useNavigate, useOutletContext } from 'react-router-dom'
import { api, downloadExport, exportCurrentTable, fmtMoney, fmtDate, EMPSTATUS, WAGEREGIONS, vnPeriodIso } from './api'
import { Badge, CommandPalette, DataTablePager, DetailDrawer, EnterpriseDonutChart, Field, Flash, HorizontalBarChart, Icon, Modal } from './components/EnterprisePrimitives'
import { Departments, OrgChartView, OrgsPage, StatutoryPoliciesPage } from './pages/OrgAndMasters'
import { Attendance, LeaveDrawer, Leaves, Overtimes } from './pages/TimeAndLeave'
import { Commissions, Payrolls } from './pages/PayrollAndCommissions'
import { ReportsBI } from './pages/ReportsBI'
import { ChecklistsPage, PerformanceOKR, RecruitmentATS } from './pages/RecruitmentAndPerformance'
import {
  VinaAppSwitcherButton,
  VinaNotifBell,
  VinaRowDetailHost,
  VinaCopilotDrawer,
  VinaConsentCheckbox,
  VinaPageExportProvider,
  VinaLanguageSwitcher,
  VinaWorkflowMap,
  submitVinaConsent,
  useVinaPageExport,
  useVinaPageExportContext
} from './vinacore-ui/index.js'

const MODULES = [
  {
    id: 'tier1', label: 'Đầu vào & Ca làm', icon: 'users',
    tierTitle: 'Tuyển dụng & Hồ sơ nhân sự',
    items: [
      { to: '/recruitment', label: 'Tuyển dụng ứng viên', icon: 'users' },
      { to: '/employees', label: 'Hồ sơ nhân viên & hợp đồng', icon: 'users' },
      { to: '/departments', label: 'Phòng ban & Bộ phận', icon: 'building' },
      { to: '/org-chart', label: 'Sơ đồ tổ chức', icon: 'tree' },
      { to: '/checklists', label: 'Onboarding & Offboarding', icon: 'layers' },
      { to: '/orgs', label: 'Đơn vị & Pháp nhân', icon: 'layers' },
      { to: '/masters/statutory-policies', label: 'Định mức BHXH & Thuế 2026', icon: 'finance' }
    ]
  },
  {
    id: 'tier2', label: 'Chấm công & Nghỉ phép', icon: 'clock',
    tierTitle: 'Chấm công, Nghỉ phép & Làm thêm giờ',
    items: [
      { to: '/attendance', label: 'Chấm công & Phân ca', icon: 'clock' },
      { to: '/leaves', label: 'Đơn xin nghỉ phép', icon: 'calendar' },
      { to: '/overtimes', label: 'Làm thêm giờ & Tính tiền', icon: 'clock' }
    ]
  },
  {
    id: 'tier3', label: 'Lương & Hiệu suất', icon: 'finance',
    tierTitle: 'Tính lương & Đánh giá hiệu suất',
    items: [
      { to: '/payrolls', label: 'Bảng lương & Tính lương thực nhận', icon: 'finance' },
      { to: '/commissions', label: 'Hoa hồng Sales & KTV', icon: 'award' },
      { to: '/performance', label: 'Đánh giá hiệu suất & Mục tiêu', icon: 'award' }
    ]
  },
  {
    id: 'tier4', label: 'Điều hành & Thuế', icon: 'dashboard',
    tierTitle: 'Báo cáo & Thuế',
    items: [
      { to: '/', label: 'Tổng quan nhân sự', icon: 'dashboard', end: true },
      { to: '/reports', label: 'Báo cáo & Chi phí nhân sự', icon: 'chart', end: true },
      { to: '/reports/bhxh-pit', label: 'Báo cáo bảo hiểm & Thuế TNCN', icon: 'finance' }
    ]
  }
]

// Non-tabular screens: never render page-level export buttons here.
const NO_EXPORT_ROUTES = ['/org-chart', '/masters/statutory-policies']

function matchItem(it, pathname) {
  return it.end ? pathname === it.to : pathname === it.to || pathname.startsWith(it.to + '/')
}

function ShellLayout({ externalRefresh = 0 }) {
  const [navFilter, setNavFilter] = useState('')
  const [sidebarCollapsed, setSidebarCollapsed] = useState(false)
  const [ssoError, setSsoError] = useState(() => {
    try { return new URLSearchParams(window.location.search).get('sso_error') || '' } catch { return '' }
  })
  const [openGroups, setOpenGroups] = useState({})
  const [mobileNavOpen, setMobileNavOpen] = useState(false)
  const [cmdOpen, setCmdOpen] = useState(false)
  const [orgs, setOrgs] = useState([])
  const [currentOrgId, setCurrentOrgId] = useState('')
  const [shellErr, setShellErr] = useState(null)
  const [shellOk, setShellOk] = useState(null)
  const [orgVersion, setOrgVersion] = useState(0)
  const [consentOpen, setConsentOpen] = useState(false)
  const [cEmail, setCEmail] = useState('huong.hl@vinacore.vn')
  const [cName, setCName] = useState('Hoàng Lan Hương')
  const [cTier1, setCTier1] = useState(false)
  const [cTier2, setCTier2] = useState(false)
  const [cBusy, setCBusy] = useState(false)
  const [exportBusy, setExportBusy] = useState('')
  const [session, setSession] = useState({
    authenticated: false,
    checked: false,
    name: null,
    email: null,
    tenant: null,
    roles: [],
    ssoLoginUrl: '/api/auth/sso/login',
    ssoRegisterUrl: '',
    ssoPortalUrl: ''
  })
  const consentDownOnBackdrop = useRef(false)
  const { exportConfig } = useVinaPageExportContext()
  const loc = useLocation()
  const navigate = useNavigate()

  const fetchSession = useCallback(async () => {
    try {
      const r = await fetch('/api/auth/session', { credentials: 'same-origin' })
      if (r.ok) {
        const data = await r.json()
        setSession(prev => ({ ...prev, ...data, checked: true }))
        return
      }
    } catch { /* ignore */ }
    setSession(prev => ({ ...prev, checked: true }))
  }, [])

  useEffect(() => { fetchSession() }, [fetchSession])

  const startSsoLogin = useCallback(() => {
    const returnTo = `${window.location.pathname}${window.location.search}${window.location.hash}`
    const base = session?.ssoLoginUrl || '/api/auth/sso/login'
    window.location.assign(`${base}?returnTo=${encodeURIComponent(returnTo)}`)
  }, [session?.ssoLoginUrl])

  const loggingOut = useRef(false)

  useEffect(() => {
    if (!ssoError) return
    try {
      const p = new URLSearchParams(window.location.search)
      p.delete('sso_error')
      const qs = p.toString()
      window.history.replaceState(null, '', `${window.location.pathname}${qs ? `?${qs}` : ''}${window.location.hash}`)
    } catch { /* ignore */ }
  }, [ssoError])

  const ssoRetrying = Boolean(
    ssoError &&
      (() => {
        try {
          return sessionStorage.getItem('vc_sso_retried') !== '1'
        } catch {
          return false
        }
      })()
  )

  useEffect(() => {
    if (session.authenticated) {
      try { sessionStorage.removeItem('vc_sso_retried') } catch {}
      return
    }
    if (loggingOut.current || !session.checked) return
    if (!ssoError) {
      startSsoLogin()
      return
    }
    try {
      if (sessionStorage.getItem('vc_sso_retried') !== '1') {
        const t = setTimeout(() => {
          try { sessionStorage.setItem('vc_sso_retried', '1') } catch {}
          startSsoLogin()
        }, 1200)
        return () => clearTimeout(t)
      }
    } catch {}
  }, [session.checked, session.authenticated, ssoError, startSsoLogin])

  const handleLogout = async () => {
    loggingOut.current = true
    let ssoLogoutUrl = null
    try {
      const res = await fetch('/api/auth/logout', { method: 'POST', credentials: 'same-origin' })
      const data = await res.json().catch(() => ({}))
      ssoLogoutUrl = data?.ssoLogoutUrl || null
    } catch { /* ignore */ }
    setSession(prev => ({ ...prev, authenticated: false, name: null, email: null, tenant: null, roles: [] }))
    if (ssoLogoutUrl) window.location.assign(ssoLogoutUrl)
  }

  const handlePageExport = async (kind) => {
    if (exportBusy) return
    const handler = kind === 'xlsx' ? exportConfig?.onExportExcel : exportConfig?.onExportPdf
    if (typeof handler !== 'function') return
    setExportBusy(kind)
    try {
      await handler()
      setShellOk({ ok: true, text: `Đã xuất ${kind === 'xlsx' ? 'Excel (.xlsx)' : 'PDF (.pdf)'}: ${exportConfig?.title || activeItem?.label || 'MiniHR'}.` })
    } catch (e) {
      setShellErr({ ok: false, text: e?.message || 'Xuất tệp thất bại.' })
    } finally {
      setExportBusy('')
    }
  }

  const flatItems = useMemo(() => MODULES.flatMap(m => m.items.map(it => ({ ...it, group: m.label, path: it.to }))), [])
  const activeMod = useMemo(() => MODULES.find(m => m.items.some(it => matchItem(it, loc.pathname))) || MODULES[3], [loc.pathname])
  const activeItem = useMemo(() => flatItems.find(it => matchItem(it, loc.pathname)) || activeMod.items[0], [flatItems, activeMod, loc.pathname])
  const visibleTiers = useMemo(() => {
    const q = navFilter.trim().toLowerCase()
    if (!q) return MODULES
    return MODULES.map(m => ({
      ...m,
      items: m.items.filter(it => `${it.label} ${m.tierTitle}`.toLowerCase().includes(q))
    })).filter(m => m.items.length > 0)
  }, [navFilter])


  const exportVisible = !NO_EXPORT_ROUTES.includes(loc.pathname) &&
    (typeof exportConfig?.onExportExcel === 'function' || typeof exportConfig?.onExportPdf === 'function')

  const loadOrgs = () => {
    api.orgs().then(r => {
      const list = r.data?.items || []
      setOrgs(list)
      setCurrentOrgId(r.data?.currentOrgId || list.find(x => x.current)?.id || '')
    }).catch(e => setShellErr({ ok: false, text: `Không tải được danh sách đơn vị: ${e.message}` }))
  }

  useEffect(() => { loadOrgs() }, [])
  useEffect(() => { setMobileNavOpen(false) }, [loc.pathname])

  useEffect(() => {
    const h = (e) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') { e.preventDefault(); setCmdOpen(v => !v) }
      else if (e.key === 'Escape') setCmdOpen(false)
    }
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [])

  const isGroupOpen = (id) => navFilter.trim() !== '' || Boolean(openGroups[id])
  const toggleGroup = (id) => setOpenGroups(prev => ({ ...prev, [id]: !prev[id] }))

  if (!session.checked || (!session.authenticated && (!ssoError || ssoRetrying))) {
    return (
      <div style={{ minHeight: '100dvh', display: 'grid', placeItems: 'center', background: '#0f172a', color: '#e2e8f0', padding: 24, textAlign: 'center', fontSize: 15, fontWeight: 600 }}>
        Đang đồng bộ phiên đăng nhập tập trung MiniSSO...
      </div>
    )
  }

  if (!session.authenticated) {
    return (
      <div style={{ minHeight: '100dvh', display: 'grid', placeItems: 'center', background: '#0f172a', padding: 24 }}>
        <div style={{ background: '#fff', borderRadius: 14, padding: '28px 26px', width: 'min(420px, 100%)', textAlign: 'center', boxShadow: '0 20px 44px -12px rgba(0,0,0,0.5)' }}>
          <h2 style={{ margin: '0 0 8px' }}>MiniHR</h2>
          <p className="muted" style={{ margin: '0 0 16px' }}>Phiên đăng nhập MiniSSO chưa hợp lệ ({ssoError}). Vui lòng đăng nhập lại.</p>
          <button type="button" className="btn" style={{ width: '100%' }} onClick={startSsoLogin}>Đăng nhập qua MiniSSO</button>
        </div>
      </div>
    )
  }

  const handleOrgSwitch = async (orgId) => {
    try {
      await api.switchOrg({ orgId })
      setCurrentOrgId(orgId)
      setOrgVersion(v => v + 1)
      loadOrgs()
    } catch (e) { setShellErr({ ok: false, text: e.message }) }
  }

  return (
    <div className="hr-shell">
      <VinaRowDetailHost />
      <header className="hr-topbar">
        <div className="hr-top-left">
          <button type="button" className="hr-menu-btn" aria-label="Mở menu" aria-expanded={mobileNavOpen} onClick={() => setMobileNavOpen(v => !v)}>
            <Icon name="menu" size={18} />
          </button>
          <button type="button" className="hr-collapse-top" aria-label="Thu gọn / mở rộng thanh bên" title="Thu gọn / mở rộng thanh bên" onClick={() => setSidebarCollapsed(v => !v)}>
            <Icon name={sidebarCollapsed ? 'panel-left-open' : 'panel-left-close'} size={17} />
          </button>
          <VinaAppSwitcherButton />
          <NavLink to="/" className="hr-brand">
            <div className="hr-brand-mark">MH</div>
            <div>
              <div className="hr-brand-name">MiniHR</div>
              <div className="hr-brand-sub">Nhân sự &amp; Tiền lương</div>
            </div>
          </NavLink>
        </div>
        <div className="hr-top-context">
          <span>{activeMod.label}</span>
          <span style={{ opacity: 0.45 }}>/</span>
          <strong>{activeItem?.label}</strong>
        </div>
        <div className="hr-top-right">
          <button type="button" className="hr-top-btn hr-cmd-btn" onClick={() => setCmdOpen(true)}>
            <Icon name="search" size={14} /><span>Tìm nhanh</span><span className="hr-kbd">Ctrl+K</span>
          </button>
          <VinaNotifBell />
          <VinaLanguageSwitcher />
          {session.authenticated ? (
            <>
              <span className="hr-top-btn hr-user-pill" style={{ cursor: 'default' }} title={session.email || session.name || ''}>
                {session.tenant ? `[${session.tenant}] ` : ''}{session.name || session.email || 'Tài khoản'}
              </span>
              <button type="button" className="hr-top-btn" onClick={handleLogout}>
                Đăng xuất
              </button>
            </>
          ) : (
            <>
              <button type="button" className="hr-top-btn" onClick={startSsoLogin}>
                Đăng nhập MiniSSO
              </button>
              <a href={session.ssoRegisterUrl || '#'} className="hr-top-btn">
                Đăng ký
              </a>
            </>
          )}
        </div>
      </header>

      <div className="hr-body">
        {mobileNavOpen && <div className="mobile-nav-backdrop" onClick={() => setMobileNavOpen(false)} />}
        <aside className={`hr-sidebar ${sidebarCollapsed ? 'collapsed' : ''} ${mobileNavOpen ? 'mobile-open' : ''}`}>
          <div className="hr-sidebar-head">
            <span className="hr-sidebar-title">Chức năng chính</span>
            <div style={{ display: 'flex', alignItems: 'center', gap: 6 }}>
              <button type="button" className="hr-collapse-btn" onClick={() => setSidebarCollapsed(v => !v)} aria-label="Thu gọn menu">
                <Icon name={sidebarCollapsed ? 'chevron-right' : 'chevron-left'} size={15} />
              </button>
              <button type="button" className="hr-collapse-btn hr-mobile-close" onClick={() => setMobileNavOpen(false)} aria-label="Đóng menu">
                <Icon name="x" size={15} />
              </button>
            </div>
          </div>
          <div className="hr-sidebar-search">
            <input value={navFilter} onChange={e => setNavFilter(e.target.value)} placeholder="Lọc chức năng & Master..." />
          </div>
          <nav className="hr-subnav" aria-label="Menu chức năng MiniHR">
            {visibleTiers.map(tier => {
              const expanded = isGroupOpen(tier.id)
              return (
                <div key={tier.id} className="hr-nav-section">
                  <button type="button" className="hr-nav-group hr-nav-group-btn" aria-expanded={expanded} onClick={() => toggleGroup(tier.id)}>
                    <span className="hr-nav-group-label">
                      <Icon name={tier.icon} size={14} />
                      <span>{tier.tierTitle}</span>
                    </span>
                    <span className="hr-nav-group-chev" aria-hidden="true">
                      <Icon name={expanded ? 'chevron-down' : 'chevron-right'} size={15} />
                    </span>
                  </button>
                  {expanded && tier.items.map(it => (
                    <NavLink key={it.to} to={it.to} end={it.end} onClick={() => setMobileNavOpen(false)} className={({ isActive }) => `hr-sublink ${isActive ? 'active' : ''}`}>
                      <Icon name={it.icon} size={15} /><span>{it.label}</span>
                    </NavLink>
                  ))}
                </div>
              )
            })}
            {visibleTiers.length === 0 && (
              <div className="muted" style={{ padding: '12px 10px' }}>Không tìm thấy mục phù hợp.</div>
            )}
          </nav>
          <div className="hr-sidebar-foot">
            <span>MiniHR Pro 2026</span><span className="mono" style={{ fontSize: 10.5, color: 'var(--brand)' }}>Bảng lương VN</span>
          </div>
        </aside>

        <div className="hr-main">
          <div className="hr-subbar">
            <div className="breadcrumb">
              <span>MiniHR</span><span>›</span><span>{activeMod.label}</span><span>›</span><strong>{activeItem?.label}</strong>
            </div>
            <div className="subbar-right">
              {exportVisible && typeof exportConfig?.onExportExcel === 'function' && (
                <button type="button" className="btn xs success" disabled={!!exportBusy} onClick={() => handlePageExport('xlsx')}
                  title={`Xuất Excel (.xlsx) · ${exportConfig?.title || activeItem?.label || 'MiniHR'}`}>
                  {exportBusy === 'xlsx' ? 'Đang xuất...' : 'Xuất Excel (.xlsx)'}
                </button>
              )}
              {exportVisible && typeof exportConfig?.onExportPdf === 'function' && (
                <button type="button" className="btn xs" disabled={!!exportBusy} onClick={() => handlePageExport('pdf')}
                  title={`In / Tải PDF · ${exportConfig?.title || activeItem?.label || 'MiniHR'}`}>
                  {exportBusy === 'pdf' ? 'Đang tạo...' : 'In / Tải PDF'}
                </button>
              )}
              <div className="topbar-pill">
                <span className="muted">Đơn vị:</span>
                <select className="hr-org-select" value={currentOrgId} aria-label="Chuyển đổi đơn vị"
                  onChange={e => handleOrgSwitch(e.target.value)}>
                  {orgs.map(o => <option key={o.id} value={o.id}>{o.name}</option>)}
                </select>
              </div>
              <button type="button" className="btn xs ghost" onClick={() => setConsentOpen(true)} title="Quyền riêng tư tự nguyện NĐ 13/2023">NĐ 13/2023</button>
              <a href={session.ssoPortalUrl || '#'} target="_blank" rel="noreferrer" className="btn xs ghost">Portal ↗</a>
              <a href="/swagger" target="_blank" rel="noreferrer" className="btn xs ghost">Swagger</a>
            </div>
          </div>
          <main className="content-body" key={`${orgVersion}-${externalRefresh}`}>
            <Flash msg={shellOk} onClose={() => setShellOk(null)} />
            <Flash msg={shellErr} onClose={() => setShellErr(null)} />
            <Outlet context={{ onOrgSwitched: () => { loadOrgs(); setOrgVersion(v => v + 1) } }} />
          </main>
        </div>
      </div>

      <CommandPalette open={cmdOpen} onClose={() => setCmdOpen(false)} items={flatItems} onNavigate={p => navigate(p)} />

      {consentOpen && (
        <div
          className="vc-modal-backdrop"
          role="dialog"
          aria-modal="true"
          aria-label="Quyền riêng tư NĐ 13/2023"
          onMouseDown={(e) => { consentDownOnBackdrop.current = e.target === e.currentTarget }}
          onClick={(e) => {
            if (consentDownOnBackdrop.current && e.target === e.currentTarget) setConsentOpen(false)
            consentDownOnBackdrop.current = false
          }}
        >
          <div className="vc-modal">
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 12 }}>
              <h3 style={{ margin: 0, fontSize: 16 }}>Quyền riêng tư &amp; Đồng thuận NĐ 13/2023/NĐ-CP</h3>
              <button type="button" className="vc-btn" onClick={() => setConsentOpen(false)}>Đóng</button>
            </div>
            <div className="form-grid" style={{ marginBottom: 12 }}>
              <Field label="Họ và tên *"><input value={cName} onChange={(e) => setCName(e.target.value)} /></Field>
              <Field label="Email công việc *"><input type="email" value={cEmail} onChange={(e) => setCEmail(e.target.value)} /></Field>
            </div>
            <VinaConsentCheckbox
              consentProfileAndLogin={cTier1}
              consentPreferencesAndAiHistory={cTier2}
              onChangeTier1={setCTier1}
              onChangeTier2={setCTier2}
              showError={!cTier1}
              disabled={cBusy}
            />
            <div style={{ display: 'flex', justifyContent: 'space-between', gap: 8, marginTop: 14, flexWrap: 'wrap' }}>
              <a
                className="vc-btn"
                href={`/api/v1/consent/export?download=1&email=${encodeURIComponent(cEmail || 'huong.hl@vinacore.vn')}`}
                target="_blank"
                rel="noreferrer"
              >
                Tải bản sao JSON
              </a>
              <button
                type="button"
                className="vc-btn vc-btn-primary"
                disabled={cBusy || !cTier1}
                onClick={async () => {
                  setCBusy(true)
                  try {
                    await submitVinaConsent('', {
                      email: cEmail,
                      fullName: cName,
                      role: 'C&B',
                      systemCode: 'MiniHR',
                      consentProfileAndLogin: cTier1,
                      consentPreferencesAndAiHistory: cTier2
                    })
                    setShellOk({ ok: true, text: 'Đã ghi nhận đồng thuận NĐ 13/2023/NĐ-CP.' })
                    setConsentOpen(false)
                  } catch (ex) {
                    setShellErr({ ok: false, text: ex.message || 'Lỗi lưu đồng thuận.' })
                  } finally {
                    setCBusy(false)
                  }
                }}
              >
                {cBusy ? 'Đang lưu...' : 'Xác nhận lưu đồng thuận'}
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  )
}

function Dashboard() {
  const navigate = useNavigate()
  const [d, setD] = useState(null)
  const [leaves, setLeaves] = useState([])
  const [attSum, setAttSum] = useState(null)
  const [pipeStats, setPipeStats] = useState({
    openReqs: 0,
    candidatesCount: 0,
    shiftsCount: 0,
    overtimesTotal: 0,
    payrollsCount: 0,
    perfReviewsCount: 0,
    pendingPerfCount: 0,
    bhxhEmpCount: 0
  })
  const [openLeave, setOpenLeave] = useState(null)
  const [msg, setMsg] = useState(null)
  const period = vnPeriodIso()

  const load = () => {
    api.dashboard().then(r => setD(r.data)).catch(e => setMsg({ ok: false, text: e.message }))
    api.leaves(0).then(r => setLeaves(r.data || [])).catch(e => setMsg({ ok: false, text: e.message }))
    api.attSummary(period).then(r => setAttSum(r.data)).catch(e => setMsg({ ok: false, text: e.message }))

    Promise.allSettled([
      api.requisitions(),
      api.candidates(),
      api.shifts(),
      api.overtimes({ page: 1, pageSize: 1 }),
      api.payrolls(),
      api.perfReviews(),
      api.bhxhPitReport(period)
    ]).then(([reqR, candR, shiftR, otR, payR, perfR, bhxhR]) => {
      const val = (x) => (x.status === 'fulfilled' ? x.value?.data : null)
      const reqs = val(reqR) || []
      const cands = val(candR) || []
      const shifts = val(shiftR) || []
      const otData = val(otR)
      const pays = Array.isArray(val(payR)) ? val(payR) : (val(payR)?.items || [])
      const perfs = Array.isArray(val(perfR)) ? val(perfR) : (val(perfR)?.items || [])
      const bhxhData = val(bhxhR)
      const openReqs = Array.isArray(reqs) ? reqs.filter(x => x.status === 1 || x.status === 2).length : 0
      const pendingPerfCount = Array.isArray(perfs) ? perfs.filter(x => x.status < 4).length : 0
      const bhxhEmpCount = Array.isArray(bhxhData?.lines) ? bhxhData.lines.length : (bhxhData?.employeeCount ?? 0)
      setPipeStats({
        openReqs,
        candidatesCount: Array.isArray(cands) ? cands.length : (cands?.totalCount ?? 0),
        shiftsCount: Array.isArray(shifts) ? shifts.length : 0,
        overtimesTotal: otData?.totalCount ?? (Array.isArray(otData) ? otData.length : 0),
        payrollsCount: pays.length,
        perfReviewsCount: perfs.length,
        pendingPerfCount,
        bhxhEmpCount
      })
    })
  }
  useEffect(() => { load() }, [])

  const dashExportConfig = useMemo(() => ({
    screenKey: 'hr-dashboard',
    title: 'Bảng điều khiển Nhân sự & Tiền lương MiniHR',
    onExportExcel: () => downloadExport(api.exportExcelUrl(), 'MiniHR-TongQuan.xlsx'),
    onExportPdf: () => downloadExport(api.exportPdfUrl(), 'MiniHR-TongQuan.pdf')
  }), [])
  useVinaPageExport(dashExportConfig, [dashExportConfig])

  if (!d) return <div className="card"><Flash msg={msg} onClose={() => setMsg(null)} /><p className="muted">Đang tải tổng quan nhân sự…</p></div>

  const deptBars = (d.byDept || []).map(x => ({ code: x.code, label: x.dept, value: x.count }))
  const attSlices = [
    { label: 'Đúng giờ', value: attSum?.present || 0, color: '#059669' },
    { label: 'Đi muộn', value: attSum?.late || 0, color: '#d97706' },
    { label: 'Vắng mặt', value: attSum?.absent || 0, color: '#dc2626' },
    { label: 'Nghỉ phép', value: d.onLeave || 0, color: '#0284c7' }
  ]

  const approve = async (id, ok, level = null) => {
    try {
      const r = await api.approve(id, { approve: ok, level })
      setMsg({ ok: true, text: r.data.msg })
      setOpenLeave(null)
      load()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const approvalPending = (d.pendingLeaves || 0) + (d.pendingOvertimes || 0)
  const workflowSteps = [
    {
      id: 'b1',
      stepNo: 1,
      phase: 'input',
      title: 'Tuyển dụng ATS & Hồ sơ Nhân sự/HĐLĐ',
      subtitle: `${d.headcount} nhân sự chính thức · ${pipeStats.candidatesCount} ứng viên · ${pipeStats.openReqs} tin tuyển`,
      role: 'HR',
      count: d.headcount,
      countLabel: 'nhân sự',
      status: 'ok',
      to: '/employees'
    },
    {
      id: 'b2',
      stepNo: 2,
      phase: 'input',
      title: 'Phân ca làm việc & Lịch Nghỉ lễ',
      subtitle: `${pipeStats.shiftsCount} ca mẫu · Quy chuẩn 26 công/tháng & lịch lễ VN`,
      role: 'HR',
      count: pipeStats.shiftsCount,
      countLabel: 'ca làm',
      status: 'ok',
      to: '/attendance'
    },
    {
      id: 'b3',
      stepNo: 3,
      phase: 'process',
      title: 'Chấm công, Giải trình & Đăng ký OT',
      subtitle: `${attSum?.present || 0} lượt đúng giờ · ${pipeStats.overtimesTotal} phiếu làm thêm giờ`,
      role: 'Nhân viên',
      count: (attSum?.present || 0) + pipeStats.overtimesTotal,
      countLabel: 'công/OT',
      status: 'ok',
      to: '/overtimes'
    },
    {
      id: 'b4',
      stepNo: 4,
      phase: 'approve',
      title: 'Duyệt Nghỉ phép & OT vượt trần',
      subtitle: `${d.pendingLeaves || 0} đơn phép + ${d.pendingOvertimes || 0} đơn OT chờ duyệt C1/C2`,
      role: 'Trưởng bộ phận',
      count: approvalPending,
      pendingCount: approvalPending,
      countLabel: 'chờ duyệt',
      status: approvalPending > 0 ? 'warn' : 'ok',
      to: '/leaves'
    },
    {
      id: 'b5',
      stepNo: 5,
      phase: 'finance',
      title: 'Tính lương VN 2026 (BHXH/BHTN/TNCN)',
      subtitle: `${pipeStats.payrollsCount} kỳ lương · Quỹ lương ${fmtMoney(d.payrollMonth)}`,
      role: 'C&B',
      count: pipeStats.payrollsCount,
      countLabel: 'kỳ lương',
      status: 'ok',
      to: '/payrolls'
    },
    {
      id: 'b6',
      stepNo: 6,
      phase: 'approve',
      title: 'Đánh giá OKR & Duyệt Bảng lương UNC',
      subtitle: `${pipeStats.perfReviewsCount} phiếu OKR (${pipeStats.pendingPerfCount} đang hiệu chuẩn)`,
      role: 'Giám đốc',
      count: pipeStats.perfReviewsCount,
      pendingCount: pipeStats.pendingPerfCount,
      countLabel: 'hồ sơ OKR',
      status: pipeStats.pendingPerfCount > 0 ? 'warn' : 'ok',
      to: '/performance'
    },
    {
      id: 'b7',
      stepNo: 7,
      phase: 'done',
      title: 'Báo cáo D02-LT, 05/KK-TNCN & Quỹ lương',
      subtitle: `Quyết toán ${pipeStats.bhxhEmpCount || d.headcount} lao động · CTC & BHXH/TNCN`,
      role: 'Kế toán',
      count: pipeStats.bhxhEmpCount || d.headcount,
      countLabel: 'hồ sơ thuế',
      status: 'ok',
      to: '/reports/bhxh-pit'
    }
  ]

  return (
    <>
      <div className="toolbar">
        <div><h1>Tổng quan Nhân sự &amp; Tiền lương</h1><div className="muted">Theo dõi quân số, chuyên cần tháng {period}, đơn nghỉ phép / OT chờ duyệt và quỹ lương thực nhận.</div></div>
        <div className="sp" />
        <NavLink to="/reports" className="btn ghost sm">Báo cáo BI CTC</NavLink>
      </div>
      <VinaWorkflowMap
        title="Quy trình Nhân sự & Tiền lương 2026"
        subtitle="Từ Tuyển dụng ATS & Phân ca → Chấm công / OT → Phê duyệt C1/C2 → Tính lương BHXH/TNCN 2026 → Báo cáo D02-LT & 05/KK-TNCN."
        steps={workflowSteps}
        activeStepId={approvalPending > 0 ? 'b4' : 'b5'}
        onSelectStep={(step) => step?.to && navigate(step.to)}
      />
      <Flash msg={msg} onClose={() => setMsg(null)} />
      <div className="kpi-grid">
        <div className="kpi"><div className="kpi-top"><span className="kpi-label">Quân số đang làm</span><span className="kpi-icon"><Icon name="users" /></span></div>
          <div className="kpi-val">{d.headcount}</div><div className="kpi-sub"><span>Nhân sự chính thức</span><span className="delta-up">Active</span></div></div>
        <div className="kpi"><div className="kpi-top"><span className="kpi-label">Đang nghỉ phép</span><span className="kpi-icon"><Icon name="calendar" /></span></div>
          <div className="kpi-val" style={{ color: 'var(--warn)' }}>{d.onLeave}</div><div className="kpi-sub"><span>Đơn OT chờ duyệt: <b>{d.pendingOvertimes || 0}</b></span></div></div>
        <div className="kpi"><div className="kpi-top"><span className="kpi-label">Đơn phép chờ duyệt</span><span className="kpi-icon"><Icon name="clock" /></span></div>
          <div className="kpi-val">{d.pendingLeaves}</div><div className="kpi-sub"><span>Cần xử lý C1/C2</span>{d.pendingLeaves > 0 && <span className="delta-warn">Pending</span>}</div></div>
        <div className="kpi"><div className="kpi-top"><span className="kpi-label">Quỹ lương gần nhất</span><span className="kpi-icon"><Icon name="finance" /></span></div>
          <div className="kpi-val" style={{ color: 'var(--ok)', fontSize: 19 }}>{fmtMoney(d.payrollMonth)}</div><div className="kpi-sub"><span>Hoa hồng duyệt tháng: {fmtMoney(d.currentMonthCommission || 0)}</span></div></div>
      </div>

      <div className="charts-grid">
        <div className="card">
          <div className="card-header"><h2 className="card-title">Phân bổ quân số theo Phòng ban</h2><span className="muted">{d.byDept.length} bộ phận</span></div>
          <HorizontalBarChart data={deptBars} unit="NV" />
        </div>
        <div className="card">
          <div className="card-header"><h2 className="card-title">Chuyên cần tháng {period}</h2><span className="muted">Chấm công &amp; Phép</span></div>
          <EnterpriseDonutChart slices={attSlices} centerLabel="Lượt công" />
        </div>
      </div>

      <div className="card">
        <div className="card-header"><h2 className="card-title">Đơn nghỉ phép chờ duyệt ({leaves.length})</h2><NavLink to="/leaves" className="btn xs ghost">Mở danh sách →</NavLink></div>
        <div className="table-wrap">
          <table><thead><tr><th>Mã NV</th><th>Nhân viên</th><th>Loại phép</th><th>Thời gian</th><th className="right">Ngày công</th><th>Lý do</th><th>Trạng thái</th></tr></thead>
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
  const [rows, setRows] = useState([])
  const [q, setQ] = useState('')
  const [dept, setDept] = useState('')
  const [depts, setDepts] = useState([])
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [totalCount, setTotalCount] = useState(0)
  const [openId, setOpenId] = useState(null)
  const [showNew, setShowNew] = useState(false)
  const [msg, setMsg] = useState(null)

  const load = (p = page, ps = pageSize) => {
    api.employees({ q, deptId: dept || null, page: p, pageSize: ps }).then(r => {
      const d = r.data
      if (d?.items) { setRows(d.items); setTotalCount(d.totalCount); setPage(d.page) }
      else { setRows(d || []); setTotalCount((d || []).length) }
    }).catch(e => setMsg({ ok: false, text: e.message }))
  }

  useEffect(() => { load(page, pageSize) }, [dept, page, pageSize])
  useEffect(() => { api.departments().then(r => setDepts(r.data || [])).catch(e => setMsg({ ok: false, text: e.message })) }, [])

  const empExportConfig = useMemo(() => {
    const title = 'Hồ sơ Nhân viên & Hợp đồng Lao động'
    const columns = ['Mã NV', 'Họ và tên', 'Chức vụ', 'Phòng ban', 'Vùng lương', 'NPT', 'Lương CB', 'Lương BH', 'Trạng thái']
    const tableRows = (rows || []).map(e => [
      e.code || '', e.fullName || '', e.position || '', e.dept || '',
      `Vùng ${e.wageRegion || 1}`, e.dependentsCount || 0, Number(e.baseSalary || 0), Number(e.insuranceSalary || 0), e.statusText || ''
    ])
    return {
      screenKey: 'hr-employees',
      title,
      onExportExcel: () => exportCurrentTable('xlsx', title, columns, tableRows, 'NhanVien'),
      onExportPdf: () => exportCurrentTable('pdf', title, columns, tableRows)
    }
  }, [rows])
  useVinaPageExport(empExportConfig, [empExportConfig])

  return (
    <>
      <div className="toolbar">
        <div><h1>Hồ sơ Nhân viên</h1><div className="muted">Quản lý hồ sơ, người phụ thuộc, mức lương đóng BHXH 2024–2026, vùng lương và phụ cấp.</div></div>
        <div className="sp" />
        <select style={{ maxWidth: 170 }} value={dept} onChange={e => { setDept(e.target.value); setPage(1) }}><option value="">— Phòng ban —</option>{depts.map(d => <option key={d.id} value={d.id}>{d.name}</option>)}</select>
        <input style={{ maxWidth: 210 }} placeholder="Tìm tên / mã / SĐT…" value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && load(1, pageSize)} />
        <button type="button" className="btn ghost sm" onClick={() => load(1, pageSize)}>Tìm</button>
        <button type="button" className="btn sm" onClick={() => setShowNew(true)}>+ Thêm NV</button>
      </div>
      <Flash msg={msg} onClose={() => setMsg(null)} />
      <div className="card" style={{ padding: 0 }}>
        <div className="table-wrap">
          <table>
            <thead>
              <tr>
                <th>Mã</th><th>Họ tên</th><th>Chức vụ</th><th>Phòng ban</th><th>Vùng / NPT</th>
                <th className="right">Lương CB</th><th className="right">Lương BH</th><th>Trạng thái</th><th className="right">Phiếu lương</th>
              </tr>
            </thead>
            <tbody>
              {rows.map(e => (
                <tr key={e.id} className="clickable" onClick={() => setOpenId(e.id)}>
                  <td className="mono"><b>{e.code}</b></td><td><b>{e.fullName}</b></td><td>{e.position || '—'}</td><td>{e.dept || '—'}</td>
                  <td className="tnum">Vùng {e.wageRegion || 1} · {e.dependentsCount || 0} NPT</td>
                  <td className="right tnum">{fmtMoney(e.baseSalary)}</td>
                  <td className="right tnum muted">{fmtMoney(e.insuranceSalary)}</td>
                  <td><Badge text={e.statusText} css={e.statusCss} /></td>
                  <td className="right" onClick={ev => ev.stopPropagation()}><a href={api.exportPayslipUrl(e.id)} target="_blank" rel="noreferrer" className="btn xs ghost">In / Tải PDF</a></td>
                </tr>
              ))}
              {rows.length === 0 && <tr><td colSpan={9} className="muted center" style={{ padding: 24 }}>Chưa có nhân viên phù hợp.</td></tr>}
            </tbody>
          </table>
        </div>
        <DataTablePager page={page} pageSize={pageSize} totalCount={totalCount} onPageChange={setPage}
          onPageSizeChange={ps => { setPageSize(ps); setPage(1) }} />
      </div>
      <EmpDrawer id={openId} depts={depts} onClose={() => setOpenId(null)} onUpdated={(text) => { setMsg({ ok: true, text }); load(page, pageSize) }} />
      {showNew && <EmpForm depts={depts} onClose={() => setShowNew(false)} onSaved={() => { setShowNew(false); setMsg({ ok: true, text: 'Đã thêm nhân viên mới.' }); load(1, pageSize) }} />}
    </>
  )
}

function EmpDrawer({ id, depts, onClose, onUpdated }) {
  const [e, setE] = useState(null)
  const [edit, setEdit] = useState(null)
  const [payslipPeriod, setPayslipPeriod] = useState(vnPeriodIso())
  const [err, setErr] = useState('')
  const load = () => {
    if (!id) return
    api.employee(id).then(r => {
      const d = r.data
      setE(d)
      setEdit({
        fullName: d.fullName, position: d.position || '', departmentId: d.deptId || '',
        phone: d.phone || '', email: d.email || '', baseSalary: d.baseSalary,
        insuranceSalary: d.insuranceSalary || d.baseSalary, wageRegion: d.wageRegion || 1,
        dependentsCount: d.dependentsCount || 0, mealAllowance: d.mealAllowance || 0,
        transportAllowance: d.transportAllowance || 0, phoneAllowance: d.phoneAllowance || 0,
        responsibilityAllowance: d.responsibilityAllowance || 0,
        bankName: d.bankName || '', bankAccountNo: d.bankAccountNo || '',
        taxCode: d.taxCode || '', socialInsNo: d.socialInsNo || '',
        annualLeaveDays: d.annualLeaveDays, status: d.status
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
        insuranceSalary: Number(edit.insuranceSalary),
        wageRegion: Number(edit.wageRegion),
        dependentsCount: Number(edit.dependentsCount),
        mealAllowance: Number(edit.mealAllowance),
        transportAllowance: Number(edit.transportAllowance),
        phoneAllowance: Number(edit.phoneAllowance),
        responsibilityAllowance: Number(edit.responsibilityAllowance),
        annualLeaveDays: Number(edit.annualLeaveDays),
        status: Number(edit.status)
      })
      load()
      onUpdated('Đã cập nhật hồ sơ nhân viên.')
    } catch (ex) { setErr(ex.message) }
  }

  const archiveEmp = async () => {
    if (!window.confirm(`Lưu trữ / xóa nhân viên ${e.code} (${e.fullName})?`)) return
    try {
      const r = await api.deleteEmployee(id)
      onClose()
      onUpdated(r.data.msg)
    } catch (ex) { setErr(ex.message) }
  }

  const quickCheckIn = async () => {
    try { const r = await api.checkIn(id); onUpdated(r.data.msg) } catch (ex) { setErr(ex.message) }
  }

  return (
    <DetailDrawer open={Boolean(id)} onClose={onClose}
      badge={e && <span className="detail-code-pill">{e.code}</span>}
      title={e ? e.fullName : 'Đang tải…'}
      subtitle={e ? `${e.position || 'Nhân viên'} · ${e.dept || 'Chưa phân phòng ban'}` : ''}
      footer={e && (
        <>
          <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap', alignItems: 'center' }}>
            <button type="button" className="btn ghost sm" onClick={quickCheckIn}>Chấm vào</button>
            <input type="month" value={payslipPeriod} onChange={ev => setPayslipPeriod(ev.target.value)} style={{ width: 138, padding: '5px 8px' }} aria-label="Kỳ phiếu lương" />
            <a href={api.exportPayslipUrl(e.id, payslipPeriod)} target="_blank" rel="noreferrer" className="btn ghost sm">Phiếu lương PDF</a>
            <button type="button" className="btn danger sm" onClick={archiveEmp}>Lưu trữ / Xóa</button>
          </div>
          <div style={{ display: 'flex', gap: 8 }}>
            <button type="button" className="btn gray sm" onClick={onClose}>Đóng</button>
            <button type="button" className="btn sm" onClick={save}>Lưu thay đổi</button>
          </div>
        </>
      )}>
      {err && <Flash msg={{ ok: false, text: err }} onClose={() => setErr('')} />}
      {e && edit && (
        <>
          <div className="detail-section">
            <div className="detail-section-head"><span>Thông tin hợp đồng &amp; Phép</span><Badge text={e.statusText} css={e.statusCss} /></div>
            <div className="detail-kv-grid">
              <div className="detail-kv"><div className="detail-kv-label">Ngày vào làm</div><div className="detail-kv-val">{fmtDate(e.joinDate)}</div></div>
              <div className="detail-kv"><div className="detail-kv-label">Quỹ phép năm</div><div className="detail-kv-val tnum">{e.leaveBalanceDays ?? e.annualLeaveDays} ngày</div></div>
              <div className="detail-kv"><div className="detail-kv-label">Lương cơ bản / BH</div><div className="detail-kv-val tnum">{fmtMoney(e.baseSalary)} / {fmtMoney(e.insuranceSalary)}</div></div>
              <div className="detail-kv"><div className="detail-kv-label">Vùng / Người phụ thuộc</div><div className="detail-kv-val">Vùng {e.wageRegion} · {e.dependentsCount} NPT</div></div>
            </div>
          </div>

          <div className="detail-section">
            <div className="detail-section-head">Cập nhật hồ sơ, Bảo hiểm &amp; Phụ cấp</div>
            <div style={{ padding: 14 }} className="form-grid">
              <Field label="Họ tên"><input value={edit.fullName} onChange={ev => setEdit({ ...edit, fullName: ev.target.value })} /></Field>
              <Field label="Chức vụ"><input value={edit.position} onChange={ev => setEdit({ ...edit, position: ev.target.value })} /></Field>
              <Field label="Phòng ban"><select value={edit.departmentId} onChange={ev => setEdit({ ...edit, departmentId: ev.target.value })}><option value="">—</option>{depts.map(d => <option key={d.id} value={d.id}>{d.name}</option>)}</select></Field>
              <Field label="Trạng thái"><select value={edit.status} onChange={ev => setEdit({ ...edit, status: ev.target.value })}>{EMPSTATUS.map((s, i) => <option key={i} value={i}>{s}</option>)}</select></Field>
              <Field label="Lương cơ bản"><input type="number" value={edit.baseSalary} onChange={ev => setEdit({ ...edit, baseSalary: ev.target.value })} /></Field>
              <Field label="Lương đóng BHXH"><input type="number" value={edit.insuranceSalary} onChange={ev => setEdit({ ...edit, insuranceSalary: ev.target.value })} /></Field>
              <Field label="Vùng lương (BHTN)"><select value={edit.wageRegion} onChange={ev => setEdit({ ...edit, wageRegion: ev.target.value })}>{WAGEREGIONS.map(r => <option key={r.value} value={r.value}>{r.label}</option>)}</select></Field>
              <Field label="Người phụ thuộc"><input type="number" min="0" value={edit.dependentsCount} onChange={ev => setEdit({ ...edit, dependentsCount: ev.target.value })} /></Field>
              <Field label="Phụ cấp ăn ca (miễn thuế ≤730k)"><input type="number" value={edit.mealAllowance} onChange={ev => setEdit({ ...edit, mealAllowance: ev.target.value })} /></Field>
              <Field label="Phụ cấp xăng xe"><input type="number" value={edit.transportAllowance} onChange={ev => setEdit({ ...edit, transportAllowance: ev.target.value })} /></Field>
              <Field label="Phụ cấp điện thoại"><input type="number" value={edit.phoneAllowance} onChange={ev => setEdit({ ...edit, phoneAllowance: ev.target.value })} /></Field>
              <Field label="Phụ cấp trách nhiệm"><input type="number" value={edit.responsibilityAllowance} onChange={ev => setEdit({ ...edit, responsibilityAllowance: ev.target.value })} /></Field>
              <Field label="SĐT"><input value={edit.phone} onChange={ev => setEdit({ ...edit, phone: ev.target.value })} /></Field>
              <Field label="Email"><input value={edit.email} onChange={ev => setEdit({ ...edit, email: ev.target.value })} /></Field>
              <Field label="Ngân hàng"><input value={edit.bankName} onChange={ev => setEdit({ ...edit, bankName: ev.target.value })} /></Field>
              <Field label="Số tài khoản"><input value={edit.bankAccountNo} onChange={ev => setEdit({ ...edit, bankAccountNo: ev.target.value })} /></Field>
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
  const [f, setF] = useState({
    fullName: '', code: '', position: '', departmentId: '', phone: '', email: '',
    baseSalary: 15000000, insuranceSalary: 15000000, wageRegion: 1, dependentsCount: 0,
    mealAllowance: 730000, transportAllowance: 500000, phoneAllowance: 0, responsibilityAllowance: 0,
    annualLeaveDays: 12
  })
  const [err, setErr] = useState('')
  const up = (k, v) => setF({ ...f, [k]: v })
  const save = async () => {
    try {
      if (!f.fullName.trim()) { setErr('Cần nhập họ tên nhân viên.'); return }
      await api.createEmployee({
        ...f,
        departmentId: f.departmentId ? Number(f.departmentId) : null,
        baseSalary: Number(f.baseSalary),
        insuranceSalary: Number(f.insuranceSalary || f.baseSalary),
        wageRegion: Number(f.wageRegion),
        dependentsCount: Number(f.dependentsCount || 0),
        mealAllowance: Number(f.mealAllowance || 0),
        transportAllowance: Number(f.transportAllowance || 0),
        phoneAllowance: Number(f.phoneAllowance || 0),
        responsibilityAllowance: Number(f.responsibilityAllowance || 0),
        annualLeaveDays: Number(f.annualLeaveDays)
      })
      onSaved()
    } catch (e) { setErr(e.message) }
  }
  return (
    <Modal wide title="Thêm nhân viên mới" onClose={onClose} footer={<><button type="button" className="btn gray sm" onClick={onClose}>Hủy</button><button type="button" className="btn sm" onClick={save}>Lưu nhân viên</button></>}>
      {err && <Flash msg={{ ok: false, text: err }} />}
      <div className="form-grid">
        <Field label="Họ tên *"><input value={f.fullName} onChange={e => up('fullName', e.target.value)} placeholder="VD: Nguyễn Minh Anh" /></Field>
        <Field label="Mã NV"><input value={f.code} onChange={e => up('code', e.target.value)} placeholder="Tự sinh nếu trống" /></Field>
        <Field label="Chức vụ"><input value={f.position} onChange={e => up('position', e.target.value)} /></Field>
        <Field label="Phòng ban"><select value={f.departmentId} onChange={e => up('departmentId', e.target.value)}><option value="">—</option>{depts.map(d => <option key={d.id} value={d.id}>{d.name}</option>)}</select></Field>
        <Field label="Lương cơ bản"><input type="number" value={f.baseSalary} onChange={e => up('baseSalary', e.target.value)} /></Field>
        <Field label="Lương đóng BHXH"><input type="number" value={f.insuranceSalary} onChange={e => up('insuranceSalary', e.target.value)} /></Field>
        <Field label="Vùng lương"><select value={f.wageRegion} onChange={e => up('wageRegion', e.target.value)}>{WAGEREGIONS.map(r => <option key={r.value} value={r.value}>{r.label}</option>)}</select></Field>
        <Field label="Người phụ thuộc"><input type="number" min="0" value={f.dependentsCount} onChange={e => up('dependentsCount', e.target.value)} /></Field>
        <Field label="Phụ cấp ăn ca"><input type="number" value={f.mealAllowance} onChange={e => up('mealAllowance', e.target.value)} /></Field>
        <Field label="Phụ cấp xăng xe"><input type="number" value={f.transportAllowance} onChange={e => up('transportAllowance', e.target.value)} /></Field>
        <Field label="Phép năm"><input type="number" value={f.annualLeaveDays} onChange={e => up('annualLeaveDays', e.target.value)} /></Field>
        <Field label="SĐT"><input value={f.phone} onChange={e => up('phone', e.target.value)} /></Field>
        <Field label="Email"><input value={f.email} onChange={e => up('email', e.target.value)} /></Field>
      </div>
    </Modal>
  )
}

function OrgsRouteWrapper() {
  const { onOrgSwitched } = useOutletContext() || {}
  return <OrgsPage onOrgSwitched={onOrgSwitched} />
}

export default function App() {
  const [copilotRefresh, setCopilotRefresh] = useState(0)
  const [copilotToast, setCopilotToast] = useState(null)

  return (
    <VinaPageExportProvider>
      <Routes>
        <Route path="/" element={<ShellLayout externalRefresh={copilotRefresh} />}>
          <Route index element={<Dashboard />} />
          <Route path="reports" element={<ReportsBI />} />
          <Route path="reports/bhxh-pit" element={<ReportsBI initialTab="bhxh" />} />
          <Route path="recruitment" element={<RecruitmentATS />} />
          <Route path="checklists" element={<ChecklistsPage />} />
          <Route path="performance" element={<PerformanceOKR />} />
          <Route path="employees" element={<Employees />} />
          <Route path="departments" element={<Departments />} />
          <Route path="org-chart" element={<OrgChartView />} />
          <Route path="orgs" element={<OrgsRouteWrapper />} />
          <Route path="masters/statutory-policies" element={<StatutoryPoliciesPage />} />
          <Route path="attendance" element={<Attendance />} />
          <Route path="leaves" element={<Leaves />} />
          <Route path="overtimes" element={<Overtimes />} />
          <Route path="payrolls" element={<Payrolls />} />
          <Route path="commissions" element={<Commissions />} />
        </Route>
      </Routes>

      {copilotToast && (
        <div
          role="status"
          style={{
            position: 'fixed',
            left: '50%',
            bottom: 24,
            transform: 'translateX(-50%)',
            zIndex: 1300,
            background: '#065f46',
            color: '#fff',
            padding: '10px 16px',
            borderRadius: 10,
            fontWeight: 600,
            fontSize: 13,
            boxShadow: '0 10px 28px rgba(15,23,42,0.22)'
          }}
        >
          {copilotToast}
        </div>
      )}

      <VinaCopilotDrawer
        botName="HrCopilot"
        roleLabel="C&B · Tuyển dụng · Nhân viên"
        providerLabel="Gemini 3.5 Flash AI"
        ssoLoginUrl="/api/auth/sso/login"
        suggestedPrompts={[
          'Kiểm tra phép năm của nhân viên NV0002',
          'Tính thử lương NET/GROSS mức lương 25 triệu 1 người phụ thuộc',
          'Tạo đơn xin nghỉ phép năm cho NV0002 ngày mai lý do việc gia đình',
          'Danh sách ứng viên và lịch phỏng vấn đang mở'
        ]}
        welcomeMessage="Xin chào! Tôi là HrCopilot của MiniHR. Tôi hỗ trợ tra cứu quỹ phép năm, giả lập bảng lương NET/GROSS & BHXH/TNCN 2026, lập đơn xin nghỉ phép (xác nhận trước khi lưu DB) và tra cứu ứng viên ATS."
        onActionConfirmed={(data) => {
          if (data?.entityCode) {
            setCopilotRefresh((v) => v + 1)
            setCopilotToast(`HrCopilot đã xác nhận thao tác (${data.entityCode}).`)
            setTimeout(() => setCopilotToast(null), 3500)
          }
        }}
      />
    </VinaPageExportProvider>
  )
}
