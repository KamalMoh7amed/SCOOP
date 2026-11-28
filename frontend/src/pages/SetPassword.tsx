import { useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { api, type Auth } from '../api'

export default function SetPassword({ onLogin }: { onLogin: (a: Auth) => void }) {
  const [sp] = useSearchParams()
  const [password, setPassword] = useState(''); const [again, setAgain] = useState(''); const [err, setErr] = useState('')
  async function submit(e: React.FormEvent) {
    e.preventDefault(); setErr('')
    if (!/[A-Za-z]/.test(password) || !/\d/.test(password)) return setErr('Password needs a letter and a digit')
    if (password !== again) return setErr('Passwords do not match')
    try { onLogin(await api('/auth/set-password', { body: { token: sp.get('token'), password } })) } catch (x: any) { setErr(x.message) }
  }
  return (
    <form className="card" style={{ maxWidth: 420, margin: '40px auto' }} onSubmit={submit}>
      <h1>Create your password</h1>
      <label htmlFor="p">Password (8+ characters, letters and digits)</label><input id="p" type="password" minLength={8} value={password} onChange={e => setPassword(e.target.value)} required />
      <label htmlFor="a">Repeat password</label><input id="a" type="password" value={again} onChange={e => setAgain(e.target.value)} required />
      {err && <div className="error">{err}</div>}
      <p><button className="btn">Save and continue</button></p>
    </form>
  )
}
