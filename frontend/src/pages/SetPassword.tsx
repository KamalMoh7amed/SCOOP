import { useT } from '../i18n'
import { useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { api, type Auth } from '../api'
import { errorMessage } from '../types'

export default function SetPassword({ onLogin }: { onLogin: (a: Auth) => void }) {
  const t = useT()
  const [sp] = useSearchParams()
  const [password, setPassword] = useState(''); const [again, setAgain] = useState(''); const [err, setErr] = useState('')
  async function submit(e: React.FormEvent) {
    e.preventDefault(); setErr('')
    if (!/[A-Za-z]/.test(password) || !/\d/.test(password)) return setErr(t('Password needs a letter and a digit'))
    if (password !== again) return setErr(t('Passwords do not match'))
    try { onLogin(await api<Auth>('/auth/set-password', { body: { token: sp.get('token'), password } })) } catch (x) { setErr(errorMessage(x)) }
  }
  return (
    <form className="card" style={{ maxWidth: 420, margin: '40px auto' }} onSubmit={submit}>
      <h1>{t('Create your password')}</h1>
      <label htmlFor="p">{t('Password (8+ characters, letters and digits)')}</label><input id="p" type="password" minLength={8} value={password} onChange={e => setPassword(e.target.value)} required />
      <label htmlFor="a">{t('Repeat password')}</label><input id="a" type="password" value={again} onChange={e => setAgain(e.target.value)} required />
      {err && <div className="error">{err}</div>}
      <p><button className="btn">{t('Save and continue')}</button></p>
    </form>
  )
}
