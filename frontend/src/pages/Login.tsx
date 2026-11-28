import { useState } from 'react'
import { Link } from 'react-router-dom'
import { api, type Auth } from '../api'

export default function Login({ onLogin }: { onLogin: (a: Auth) => void }) {
  const [email, setEmail] = useState(''); const [password, setPassword] = useState(''); const [err, setErr] = useState('')
  async function submit(e: React.FormEvent) {
    e.preventDefault(); setErr('')
    try { onLogin(await api('/auth/login', { body: { email, password } })) } catch (x: any) { setErr(x.message) }
  }
  return (
    <form className="card" style={{ maxWidth: 420, margin: '40px auto' }} onSubmit={submit}>
      <h1>Log in</h1>
      <label htmlFor="e">Email</label><input id="e" type="email" value={email} onChange={e => setEmail(e.target.value)} required />
      <label htmlFor="p">Password</label><input id="p" type="password" value={password} onChange={e => setPassword(e.target.value)} required />
      {err && <div className="error">{err}</div>}
      <p><button className="btn">Log in</button></p>
      <p><Link to="/forgot">Forgot your password?</Link></p>
    </form>
  )
}
