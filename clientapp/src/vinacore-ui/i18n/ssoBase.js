// Single source of truth for the MiniSSO base URL on the client.
// Value comes from the server (`ssoAuthority` of GET /api/auth/session, driven by env SSO_AUTHORITY).
const KEY = 'vc_sso_authority_v1';

function isLocalSsoHost() {
  if (typeof window === 'undefined') return false;
  const h = window.location.hostname;
  return h.includes('minisso') || ((h === '127.0.0.1' || h === 'localhost') && window.location.port === '5099');
}

/** Synchronous: cached authority ('' = same origin when running on SSO host, or unknown). */
export function getSsoBase() {
  if (isLocalSsoHost()) return '';
  try {
    const v = window.sessionStorage.getItem(KEY);
    if (v) return String(v).replace(/\/+$/, '');
  } catch {}
  return '';
}

/** Async: fetch authority from /api/auth/session once and cache it. */
export async function hydrateSsoBase() {
  if (isLocalSsoHost()) return '';
  const cached = getSsoBase();
  if (cached) return cached;
  try {
    const r = await fetch('/api/auth/session', { credentials: 'include' });
    if (!r.ok) return '';
    const d = await r.json();
    const a = d && d.ssoAuthority ? String(d.ssoAuthority).replace(/\/+$/, '') : '';
    if (a) window.sessionStorage.setItem(KEY, a);
    return a;
  } catch {
    return '';
  }
}
