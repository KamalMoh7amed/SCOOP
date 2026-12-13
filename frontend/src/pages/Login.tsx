import { useT } from '../i18n'
import { useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { api, getApiBase, setApiBase, type Auth } from '../api'
import { errorMessage } from '../types'
import PasswordInput from '../PasswordInput'

export default function Login({ onLogin }: { onLogin: (a: Auth, next?: string | null) => void }) {
  const t = useT()
  const [sp] = useSearchParams()
  const [email, setEmail] = useState(''); const [password, setPassword] = useState(''); const [err, setErr] = useState('')
  async function submit(e: React.FormEvent) {
    e.preventDefault(); setErr('')
    try { onLogin(await api<Auth>('/auth/login', { body: { email, password } }), sp.get('next')) } catch (x) { setErr(errorMessage(x)) }
  }
  return (
    <form className="card" style={{ maxWidth: 420, margin: '40px auto' }} onSubmit={submit}>
      <h1>{t('Log in')}</h1>
      <label htmlFor="e">{t('Email')}</label><input id="e" type="email" value={email} onChange={e => setEmail(e.target.value)} required dir="ltr" />
      <label htmlFor="p">{t('Password')}</label><PasswordInput id="p" value={password} onChange={setPassword} autoComplete="current-password" />
      {err && <div className="error">{err}</div>}
      <p><button className="btn">{t('Log in')}</button></p>
      <p><Link to="/forgot">{t('Forgot your password?')}</Link></p>
      <p className="muted">{t('New here?')} <Link to={`/signup${sp.get('next') ? `?next=${encodeURIComponent(sp.get('next')!)}` : ''}`}>{t('Create an account')}</Link></p>
      {'Capacitor' in window && (
        <details><summary>{t('Server')}</summary>
          <input aria-label="Server address" defaultValue={getApiBase()} placeholder="https://..." onBlur={e => setApiBase(e.target.value)} />
        </details>
      )}
    </form>
  )
}
