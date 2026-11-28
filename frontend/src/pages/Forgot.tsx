import { useState } from 'react'
import { api } from '../api'

export default function Forgot() {
  const [email, setEmail] = useState(''); const [msg, setMsg] = useState(''); const [err, setErr] = useState('')
  async function submit(e: React.FormEvent) {
    e.preventDefault(); setErr('')
    try { setMsg((await api('/auth/forgot', { body: { email } })).message) } catch (x: any) { setErr(x.message) }
  }
  return (
    <form className="card" style={{ maxWidth: 420, margin: '40px auto' }} onSubmit={submit}>
      <h1>Reset password</h1>
      <label htmlFor="e">Email</label><input id="e" type="email" value={email} onChange={e => setEmail(e.target.value)} required />
      {msg && <div className="success">{msg}</div>}{err && <div className="error">{err}</div>}
      <p><button className="btn">Send reset link</button></p>
    </form>
  )
}
