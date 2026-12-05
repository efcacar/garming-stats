import { serverMessage } from '../i18n'

export class ApiError extends Error {
  constructor(public status: number, message: string, public fields?: Record<string, string[]>) {
    super(message)
  }
}

type Listener = () => void
const unauthorizedListeners = new Set<Listener>()
export function onUnauthorized(fn: Listener) {
  unauthorizedListeners.add(fn)
  return () => unauthorizedListeners.delete(fn)
}

function send(method: string, url: string, body?: unknown): Promise<Response> {
  const headers: Record<string, string> = {
    // Custom header required by the API's CSRF guard (cannot be set cross-site without a CORS preflight).
    'X-Requested-With': 'XMLHttpRequest',
  }
  if (body !== undefined) headers['Content-Type'] = 'application/json'
  return fetch(url, {
    method,
    headers,
    body: body === undefined ? undefined : JSON.stringify(body),
    credentials: 'same-origin',
    cache: 'no-store',
  })
}

// ---- Silent session renewal --------------------------------------------------------------------------------------
// The access cookie lives 15 minutes; a rotating HttpOnly refresh cookie (30 days) renews it. Scripts never see either.
type RefreshOutcome = 'ok' | 'denied' | 'offline'
let refreshing: Promise<RefreshOutcome> | null = null

async function doRefresh(): Promise<RefreshOutcome> {
  try {
    const res = await send('POST', '/api/auth/refresh', {})
    if (res.ok) return 'ok'
    return res.status === 401 || res.status === 403 ? 'denied' : 'offline'
  } catch {
    return 'offline'
  }
}

/** One refresh at a time, also across tabs (the refresh token rotates, so two simultaneous uses would race). */
function refreshSession(): Promise<RefreshOutcome> {
  refreshing ??= (async () => {
    try {
      return navigator.locks ? await navigator.locks.request('garmin-stats-refresh', doRefresh) : await doRefresh()
    } finally {
      refreshing = null
    }
  })()
  return refreshing
}

const NO_REFRESH = ['/api/auth/login', '/api/auth/register', '/api/auth/refresh', '/api/auth/logout', '/api/auth/invitation']

async function request<T>(method: string, url: string, body?: unknown): Promise<T> {
  let res = await send(method, url, body)
  if (res.status === 401 && !NO_REFRESH.some(p => url.startsWith(p))) {
    const outcome = await refreshSession()
    if (outcome === 'ok') res = await send(method, url, body)
    if (res.status === 401 && outcome === 'denied') unauthorizedListeners.forEach(fn => fn())
  }
  if (!res.ok) {
    let message = `Error ${res.status}`
    let fields: Record<string, string[]> | undefined
    try {
      const data = await res.json()
      if (data?.error) message = data.error
      else if (data?.errors) {
        fields = data.errors
        message = Object.values<string[]>(data.errors).flat()[0] ?? message
      }
    } catch { /* non-JSON error body */ }
    throw new ApiError(res.status, serverMessage(message), fields)
  }
  if (res.status === 204) return undefined as T
  const text = await res.text()
  return (text ? JSON.parse(text) : undefined) as T
}

export const api = {
  get: <T>(url: string) => request<T>('GET', url),
  post: <T>(url: string, body?: unknown) => request<T>('POST', url, body ?? {}),
  put: <T>(url: string, body?: unknown) => request<T>('PUT', url, body),
  del: <T>(url: string) => request<T>('DELETE', url),
}
