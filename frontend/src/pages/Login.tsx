import { useT } from '../i18n'
import { useState } from 'react'
import { Link } from 'react-router-dom'
import { api, type Auth } from '../api'
import { errorMessage } from '../types'

export default function Login({ onLogin }: { onLogin: (a: Auth) => void }) {
  const t = useT()
  const [email, setEmail] = useState(''); const [password, setPassword] = useState(''); const [err, setErr] = useState('')
  async function submit(e: React.FormEvent) {
    e.preventDefault(); setErr('')
    try { onLogin(await api<Auth>('/auth/login', { body: { email, password } })) } catch (x) { setErr(errorMessage(x)) }
  }
  return (
    <form className="card" style={{ maxWidth: 420, margin: '40px auto' }} onSubmit={submit}>
      <h1>{t('Log in')}</h1>
      <label htmlFor="e">{t('Email')}</label><input id="e" type="email" value={email} onChange={e => setEmail(e.target.value)} required />
      <label htmlFor="p">{t('Password')}</label><input id="p" type="password" value={password} onChange={e => setPassword(e.target.value)} required />
      {err && <div className="error">{err}</div>}
      <p><button className="btn">{t('Log in')}</button></p>
      <p><Link to="/forgot">{t('Forgot your password?')}</Link></p>
    </form>
  )
}
