import { api, getAuth, setAuth } from './api'

describe('api client', () => {
  beforeEach(() => { localStorage.clear(); vi.restoreAllMocks() })

  it('stores and clears auth', () => {
    setAuth({ token: 't', role: 'User', email: 'a@b.c' })
    expect(getAuth()?.token).toBe('t')
    setAuth(null)
    expect(getAuth()).toBeNull()
  })

  it('sends bearer token and throws server error message', async () => {
    setAuth({ token: 'abc', role: 'Admin', email: 'a@b.c' })
    const f = vi.fn().mockResolvedValue({ ok: false, status: 400, text: async () => JSON.stringify({ error: 'Nope' }) })
    vi.stubGlobal('fetch', f)
    await expect(api('/x')).rejects.toThrow('Nope')
    expect(f.mock.calls[0][1].headers.Authorization).toBe('Bearer abc')
  })

  it('clears auth on 401', async () => {
    setAuth({ token: 'abc', role: 'User', email: 'a@b.c' })
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ ok: false, status: 401, text: async () => '' }))
    await expect(api('/x')).rejects.toThrow()
    expect(getAuth()).toBeNull()
  })
})
