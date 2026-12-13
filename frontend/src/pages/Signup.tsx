import { useT } from '../i18n'
import { useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { api, type Auth } from '../api'
import { errorMessage } from '../types'
import PasswordInput from '../PasswordInput'
import PasswordRules, { passwordOk } from '../PasswordRules'

export default function Signup({ onLogin }: { onLogin: (a: Auth, next?: string | null) => void }) {
  const t = useT()
  const [sp] = useSearchParams()
  const [name, setName] = useState(''); const [email, setEmail] = useState('')
  const [password, setPassword] = useState(''); const [again, setAgain] = useState(''); const [err, setErr] = useState('')
  async function submit(e: React.FormEvent) {
    e.preventDefault(); setErr('')
    if (!/[A-Za-z]/.test(password) || !/\d/.test(password)) return setErr(t('Password needs a letter and a digit'))
    if (password !== again) return setErr(t('Passwords do not match'))
    try { onLogin(await api<Auth>('/auth/signup', { body: { name, email, password } }), sp.get('next')) } catch (x) { setErr(errorMessage(x)) }
  }
  return (
    <form className="card" style={{ maxWidth: 420, margin: '40px auto' }} onSubmit={submit}>
      <h1>{t('Create an account')}</h1>
      <label htmlFor="n">{t('Name')}</label><input id="n" value={name} maxLength={120} onChange={e => setName(e.target.value)} required dir="auto" />
      <label htmlFor="e">{t('Email')}</label><input id="e" type="email" value={email} onChange={e => setEmail(e.target.value)} required dir="ltr" />
      <label htmlFor="p">{t('Password (8+ characters, letters and digits)')}</label><PasswordInput id="p" value={password} onChange={setPassword} minLength={8} autoComplete="new-password" />
      <label htmlFor="a">{t('Repeat password')}</label><PasswordInput id="a" value={again} onChange={setAgain} autoComplete="new-password" />
      <PasswordRules password={password} again={again} />
      {err && <div className="error">{err}</div>}
      <p><button className="btn" disabled={!passwordOk(password, again) || !name.trim() || !email}>{t('Create an account')}</button></p>
      <p className="muted">{t('Already have an account?')} <Link to="/login">{t('Log in')}</Link></p>
    </form>
  )
}
