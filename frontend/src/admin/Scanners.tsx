import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { useT } from '../i18n'
import { api } from '../api'
import { errorMessage } from '../types'

interface Scanner { id: number; name: string; email: string }

/** Scanner accounts: each person at the door or the lunch counter signs in on their own phone. */
export default function Scanners() {
  const t = useT()
  const [list, setList] = useState<Scanner[]>([])
  const [name, setName] = useState('')
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [show, setShow] = useState(false)
  const [busy, setBusy] = useState(false)
  const [msg, setMsg] = useState('')
  const [err, setErr] = useState('')

  const load = () => api<Scanner[]>('/admin/scanners').then(setList).catch(e => setErr(errorMessage(e)))
  useEffect(() => { load() }, [])

  async function create(e: React.FormEvent) {
    e.preventDefault()
    setErr(''); setMsg(''); setBusy(true)
    try {
      await api<Scanner>('/admin/scanners', { body: { name, email, password } })
      setMsg(`${t('Scanner account created')}: ${name}`)
      setName(''); setEmail(''); setPassword('')
      await load()
    } catch (e) {
      setErr(errorMessage(e))
    } finally { setBusy(false) }
  }

  async function remove(s: Scanner) {
    if (!confirm(`${t('Remove this scanner account?')} ${s.name}`)) return
    setErr(''); setMsg('')
    try {
      await api(`/admin/scanners/${s.id}`, { method: 'DELETE' })
      setMsg(`${t('Removed')}: ${s.name}`)
      await load()
    } catch (e) { setErr(errorMessage(e)) }
  }

  return (
    <div>
      <div className="row spread">
        <h1 style={{ margin: 0 }}>{t('Scanner accounts')}</h1>
        <Link className="btn ghost" to="/admin"><span className="icon">arrow_back</span>{t('Events')}</Link>
      </div>

      <p className="muted" style={{ marginTop: 4 }}>
        {t('Each scanner signs in on their own phone at /scan with the email and password you set here. They can scan entry and lunch, and they cannot see registrations or results.')}
      </p>

      <div className="scangrid">
        <section className="card">
          <h2 style={{ marginTop: 0 }}>{t('Add a scanner')}</h2>
          <form onSubmit={create}>
            <label htmlFor="scname">{t('Name')}</label>
            <input id="scname" value={name} onChange={e => setName(e.target.value)} required dir="auto" placeholder={t('For example: Door 1 — Ahmed')} />
            <label htmlFor="scemail">{t('Email')}</label>
            <input id="scemail" type="email" value={email} onChange={e => setEmail(e.target.value)} required dir="ltr" autoComplete="off" />
            <label htmlFor="scpass">{t('Password (8+ characters, letters and digits)')}</label>
            <div className="row">
              <input id="scpass" type={show ? 'text' : 'password'} value={password} onChange={e => setPassword(e.target.value)} required dir="ltr" autoComplete="new-password" style={{ flex: 1 }} />
              <button type="button" className="btn ghost sm" onClick={() => setShow(v => !v)}>{show ? t('Hide password') : t('Show password')}</button>
            </div>
            <p className="muted" style={{ fontSize: 13 }}>{t('Write the password down and give it to the person. They can change it later from their account page.')}</p>
            <button className="btn gold" disabled={busy}>{busy ? t('Saving…') : t('Create scanner account')}</button>
          </form>
          {msg && <p className="ok-msg">{msg}</p>}
          {err && <div className="error" style={{ marginTop: 10 }}>{err}</div>}
        </section>

        <section className="card">
          <h2 style={{ marginTop: 0 }}>{t('Scanner accounts')}</h2>
          {list.length === 0 && <p className="muted">{t('No scanner accounts yet.')}</p>}
          {list.map(s => (
            <div className="row spread" key={s.id} style={{ padding: '10px 0', borderBottom: '1px solid var(--line)' }}>
              <div>
                <strong dir="auto">{s.name}</strong>
                <div className="muted" dir="ltr" style={{ fontSize: 13 }}>{s.email}</div>
              </div>
              <div className="row" style={{ gap: 6 }}>
                <Link className="btn ghost sm" to="/scan">{t('Open scanner')}</Link>
                <button className="btn bad sm" onClick={() => remove(s)}><span className="icon">delete</span></button>
              </div>
            </div>
          ))}
        </section>
      </div>
    </div>
  )
}
