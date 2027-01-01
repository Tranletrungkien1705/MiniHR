import React from 'react'
import { useSuiteMotionPolicy, useSuiteChrome } from './suiteMotion.jsx'
import './hrMotion.css'

// Mount only after the native session gate shows the actual shell.
export function HrChrome({ children }) {
  const chromeRef = useSuiteChrome()
  return <div className="vsky-shell hr-shell" data-suite-motion-root ref={chromeRef}>{children}</div>
}

// The parent branch, not a timer, decides when each real HR read is pending.
export function HrPending({ label, scene = 'roster', compact = false, full = false }) {
  const policy = useSuiteMotionPolicy()
  return (
    <div className={`suite-wait hr-pending ${full ? 'suite-wait--full' : compact ? 'suite-wait--compact' : 'suite-wait--inline'}`} data-scene={scene} data-suite-animate={(policy & 2) ? 'on' : 'off'}>
      <div className="suite-wait__signal" role="status" aria-live="polite" aria-atomic="true">
        <svg className="suite-wait__mark" viewBox="0 0 80 80" aria-hidden="true" focusable="false">
          <circle className="suite-wait__track" cx="40" cy="40" r="31" />
          <circle className="suite-wait__arc" cx="40" cy="40" r="31" strokeDasharray="45 150" />
          {scene === 'session' ? (
            <g><rect x="26" y="36" width="28" height="20" rx="4" /><path d="M32 36v-5a8 8 0 0 1 16 0v5M40 43v6" /></g>
          ) : scene === 'ledger' ? (
            <g><rect x="24" y="26" width="32" height="28" rx="3" /><path d="M24 35h32M24 44h32M36 35v19M46 35v19" /></g>
          ) : (
            <g><circle cx="33" cy="34" r="5" /><path d="M24 51v-3a9 9 0 0 1 18 0v3M46 33h11M46 40h11M46 47h8" /><path className="hr-roster-check" d="m47 52 3 3 6-6" /></g>
          )}
        </svg>
        <div className="suite-wait__copy">{!compact && <strong>MiniHR</strong>}<p>{label}</p></div>
      </div>
    </div>
  )
}
