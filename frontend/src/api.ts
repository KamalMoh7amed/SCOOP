const KEY = 'scope.auth'
export type Auth = { token: string; role: 'Admin' | 'User' | 'Scanner'; email: string; name?: string }

export const getAuth = (): Auth | null => {
  try { return JSON.parse(localStorage.getItem(KEY) || 'null') } catch { return null }
}
export const setAuth = (a: Auth | null) => {
  if (a) localStorage.setItem(KEY, JSON.stringify(a)); else localStorage.removeItem(KEY)
}

const BASE_KEY = 'scope.apiBase'
export const getApiBase = (): string =>
  (localStorage.getItem(BASE_KEY) || (import.meta.env.VITE_API_BASE as string | undefined) || '').replace(/\/+$/, '')
export const setApiBase = (v: string) => { if (v.trim()) localStorage.setItem(BASE_KEY, v.trim()); else localStorage.removeItem(BASE_KEY) }

export async function api<T = unknown>(path: string, opts: { method?: string; body?: unknown; form?: FormData } = {}): Promise<T> {
  const headers: Record<string, string> = {}
  const auth = getAuth()
  if (auth) headers.Authorization = `Bearer ${auth.token}`
  let body: BodyInit | undefined
  if (opts.form) body = opts.form
  else if (opts.body !== undefined) { headers['Content-Type'] = 'application/json'; body = JSON.stringify(opts.body) }
  const res = await fetch(`${getApiBase()}/api${path}`, { method: opts.method ?? (body ? 'POST' : 'GET'), headers, body })
  if (res.status === 401 && auth) setAuth(null)
  const text = await res.text()
  const data = text ? JSON.parse(text) : null
  if (!res.ok) throw new Error(data?.error || (res.status === 429 ? 'Too many attempts, try again soon' : `Request failed (${res.status})`))
  return data as T
}

export async function download(path: string, filename: string) {
  const auth = getAuth()
  const res = await fetch(`${getApiBase()}/api${path}`, { headers: auth ? { Authorization: `Bearer ${auth.token}` } : {} })
  if (!res.ok) throw new Error('Download failed')
  const url = URL.createObjectURL(await res.blob())
  const a = document.createElement('a'); a.href = url; a.download = filename; a.click()
  setTimeout(() => URL.revokeObjectURL(url), 1000)
}

export const ticketUrl = (code: string) => `${getApiBase()}/api/tickets/${code}.png`
