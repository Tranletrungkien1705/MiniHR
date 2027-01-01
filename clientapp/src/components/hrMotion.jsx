import React from 'react'
import { useSuiteMotionPolicy, useSuiteChrome } from './suiteMotion.jsx'
import './hrMotion.css'

// Same Users silhouette as the approved MiniSSO minihr glyph (Lucide, ISC).
// Copyright (c) 2026 Lucide Icons and Contributors
// Permission to use, copy, modify, and/or distribute this software for any
// purpose with or without fee is hereby granted, provided that the above
// copyright notice and this permission notice appear in all copies.
// THE SOFTWARE IS PROVIDED "AS IS" AND THE AUTHOR DISCLAIMS ALL WARRANTIES
// WITH REGARD TO THIS SOFTWARE INCLUDING ALL IMPLIED WARRANTIES OF
// MERCHANTABILITY AND FITNESS. IN NO EVENT SHALL THE AUTHOR BE LIABLE FOR
// ANY SPECIAL, DIRECT, INDIRECT, OR CONSEQUENTIAL DAMAGES OR ANY DAMAGES
// WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR PROFITS, WHETHER IN AN
// ACTION OF CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION, ARISING OUT OF
// OR IN CONNECTION WITH THE USE OR PERFORMANCE OF THIS SOFTWARE.
export function HrBrandMark() {
  return <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth={1.65} strokeLinecap="round" strokeLinejoin="round" aria-hidden="true" focusable="false">
    <path d="M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2" />
    <path d="M16 3.128a4 4 0 0 1 0 7.744" />
    <path d="M22 21v-2a4 4 0 0 0-3-3.87" />
    <circle cx="9" cy="7" r="4" />
  </svg>
}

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
