import { useT } from '../i18n'
import { useState } from 'react'
import { api } from '../api'
import { errorMessage, type MessageResponse } from '../types'

export default function Forgot() {
  const t = useT()
  const [email, setEmail] = useState(''); const [msg, setMsg] = useState(''); const [err, setErr] = useState('')
  async function submit(e: React.FormEvent) {
    e.preventDefault(); setErr('')
    try { setMsg((await api<MessageResponse>('/auth/forgot', { body: { email } })).message) } catch (x) { setErr(errorMessage(x)) }
  }
  return (
    <form className="card" style={{ maxWidth: 420, margin: '40px auto' }} onSubmit={submit}>
      <h1>{t('Reset password')}</h1>
      <label htmlFor="e">{t('Email')}</label><input id="e" type="email" value={email} onChange={e => setEmail(e.target.value)} required />
      {msg && <div className="success">{msg}</div>}{err && <div className="error">{err}</div>}
      <p><button className="btn">{t('Send reset link')}</button></p>
    </form>
  )
}
