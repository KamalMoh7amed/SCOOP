import { useT } from '../i18n'
import { useEffect, useState, type FormEvent } from 'react'
import { Link } from 'react-router-dom'
import { api, getAuth, setAuth, ticketUrl } from '../api'
import PasswordInput from '../PasswordInput'
import PasswordRules, { passwordOk } from '../PasswordRules'
import { errorMessage, type MyEventRow, type Profile } from '../types'

/** Account page: profile editing, password change, then the events the user registered for. */
export default function MyEvents() {
  const t = useT()
  const auth = getAuth()
  const [events, setEvents] = useState<MyEventRow[] | null>(null)
  const [profile, setProfile] = useState<Profile | null>(null)
  const [editing, setEditing] = useState(false)
  const [name, setName] = useState('')
  const [email, setEmail] = useState('')
  const [saving, setSaving] = useState(false)
  const [msg, setMsg] = useState('')
  const [err, setErr] = useState('')
  const [cur, setCur] = useState('')
  const [pw, setPw] = useState('')
  const [pw2, setPw2] = useState('')
  const [pwSaving, setPwSaving] = useState(false)
  const [pwMsg, setPwMsg] = useState('')
  const [pwErr, setPwErr] = useState('')

  useEffect(() => {
    api<MyEventRow[]>('/me/events').then(setEvents)
    api<Profile>('/me').then(p => { setProfile(p); setName(p.name); setEmail(p.email) })
  }, [])

  const saveProfile = async (ev: FormEvent) => {
    ev.preventDefault()
    setSaving(true); setErr(''); setMsg('')
    try {
      const p = await api<Profile>('/me', { method: 'PUT', body: { name, email } })
      setProfile(p)
      if (auth) setAuth({ ...auth, name: p.name, email: p.email })
      setEditing(false); setMsg(t('Profile updated'))
    } catch (e) { setErr(errorMessage(e)) } finally { setSaving(false) }
  }

  const savePassword = async (ev: FormEvent) => {
    ev.preventDefault()
    setPwSaving(true); setPwErr(''); setPwMsg('')
    try {
      await api('/me/password', { body: { currentPassword: cur, newPassword: pw } })
      setCur(''); setPw(''); setPw2(''); setPwMsg(t('Password changed'))
    } catch (e) { setPwErr(errorMessage(e)) } finally { setPwSaving(false) }
  }

  return (
    <>
      <div className="hero"><div><h1>{t('My account')}</h1><p dir="auto">{profile?.name ?? auth?.name} · {profile?.email ?? auth?.email}</p></div></div>

      <h2>{t('Profile')}</h2>
      <div className="card">
        {msg && <div className="ok-msg">{msg}</div>}
        {err && <div className="error">{err}</div>}
        {editing ? (
          <form onSubmit={saveProfile}>
            <label htmlFor="pf-name">{t('Name')}</label>
            <input id="pf-name" value={name} onChange={e => setName(e.target.value)} required maxLength={120} dir="auto" />
            <label htmlFor="pf-email">{t('Email')}</label>
            <input id="pf-email" type="email" value={email} onChange={e => setEmail(e.target.value)} required dir="ltr" />
            <p className="row">
              <button className="btn" disabled={saving}>{saving ? t('Saving…') : t('Save')}</button>
              <button type="button" className="btn ghost" onClick={() => { setEditing(false); setName(profile?.name ?? ''); setEmail(profile?.email ?? '') }}>{t('Cancel')}</button>
            </p>
          </form>
        ) : (
          <div className="row spread">
            <div><strong dir="auto">{profile?.name}</strong><div className="muted" dir="ltr">{profile?.email}</div></div>
            <button className="btn ghost sm" onClick={() => setEditing(true)}><span className="icon">edit</span>{t('Edit profile')}</button>
          </div>
        )}
        <details style={{ marginTop: 16 }}>
        <summary style={{ cursor: 'pointer', fontWeight: 600 }}>{t('Change password')}</summary>
        {pwMsg && <div className="ok-msg">{pwMsg}</div>}
        {pwErr && <div className="error">{pwErr}</div>}
        <form onSubmit={savePassword}>
          <label htmlFor="pw-cur">{t('Current password')}</label>
          <PasswordInput id="pw-cur" value={cur} onChange={setCur} autoComplete="current-password" />
          <label htmlFor="pw-new">{t('New password')}</label>
          <PasswordInput id="pw-new" value={pw} onChange={setPw} autoComplete="new-password" />
          <label htmlFor="pw-new2">{t('Repeat password')}</label>
          <PasswordInput id="pw-new2" value={pw2} onChange={setPw2} autoComplete="new-password" />
          <PasswordRules password={pw} again={pw2} />
          <p><button className="btn" disabled={pwSaving || !passwordOk(pw, pw2) || !cur}>{pwSaving ? t('Saving…') : t('Change password')}</button></p>
        </form>
        </details>
      </div>

      <h2>{t('My events')}</h2>
      {events?.length === 0 && <p className="muted">{t('You have not registered for any event yet.')} <Link to="/">{t('Browse events')}</Link></p>}
      <div className="grid">
        {events?.map(e => (
          <div className="card" key={e.eventId}>
            <div className="row">{e.logoUrl && <img className="logo" src={e.logoUrl} alt="" />}<h2 style={{ margin: 0 }}>{e.name}</h2></div>
            {e.description && <p dir="auto" className="muted">{e.description}</p>}
            {e.packageName && <p className="muted" dir="auto" style={{ margin: '0 0 6px' }}><b>{t('Package')}:</b> {e.packageName}{e.packageDescription ? ` — ${e.packageDescription}` : ''}</p>}
            <p><span className={`badge ${e.status}`}>{t(e.status)}</span>{e.paymentStatus !== 'NotRequired' && <> <span className={`badge ${e.paymentStatus}`}>{t(e.paymentStatus)}</span> <span className="muted">{e.paymentAmount} {t('EGP')}</span></>}</p>
            {e.status === 'Accepted' && (e.infoDate || e.infoPlace || e.infoMessage || e.ticketCode) && (
              <div className="ticket">
                {e.ticketCode && <img src={ticketUrl(e.ticketCode)} alt="QR" />}
                <dl>
                  {e.ticketCode && <><dt>{t('Ticket code')}</dt><dd dir="ltr">{e.ticketCode}</dd></>}
                  {e.infoDate && <><dt>{t('Date / time')}</dt><dd dir="auto">{e.infoDate}</dd></>}
                  {e.infoPlace && <><dt>{t('Place / hall')}</dt><dd dir="auto">{e.infoPlace}</dd></>}
                  {e.infoMessage && <><dt>{t('Note')}</dt><dd dir="auto">{e.infoMessage}</dd></>}
                </dl>
              </div>
            )}
            {e.status !== 'Rejected' && e.ticketEnabled && e.ticketCode && <p><Link className="btn gold sm" to={`/ticket/${e.ticketCode}`}><span className="icon">badge</span>{t('My ticket and share')}</Link></p>}
            {e.status !== 'Rejected' && <p><Link className="btn ghost sm" to={`/events/${e.eventId}/register`}><span className="icon">edit</span>{t('Edit registration')}</Link></p>}
            {e.quizzes.map(q => (
              <div key={q.id}>
                <p>
                  {q.state === 'Finished'
                    ? <Link className="btn ghost" to={`/quizzes/${q.id}`}><span className="icon">task_alt</span>{q.title}</Link>
                    : <Link className="btn gold" to={`/quizzes/${q.id}`}><span className="icon">quiz</span>{q.title} · {q.state === 'InProgress' ? t('Continue') : q.state === 'Exited' ? t('Exited') : t('Open quiz')}</Link>}
                </p>
                {q.state === 'Finished' && (
                  q.percent != null
                    ? <p className="muted">{t('Result')}: <span dir="ltr">{q.score} · {q.percent}%{q.rank != null && q.participants != null ? ` · ${q.rank} / ${q.participants}` : ''}</span>{q.rank != null ? ` · ${t('Your rank')}` : ''}</p>
                    : <p className="muted">{t('Your result is under review by the admin.')}</p>
                )}
              </div>
            ))}
          </div>
        ))}
      </div>
    </>
  )
}
