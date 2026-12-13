import { useT } from '../i18n'
import { useEffect, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { api, type Auth } from '../api'
import { errorMessage } from '../types'
import PasswordInput from '../PasswordInput'
import PasswordRules, { passwordOk } from '../PasswordRules'

/** Finish the account from the emailed link: the email is fixed, only a password is asked, then the user is signed in. */
export default function SetPassword({ onLogin }: { onLogin: (a: Auth) => void }) {
  const t = useT()
  const [sp] = useSearchParams()
  const token = sp.get('token') ?? ''
  const [info, setInfo] = useState<{ name: string; email: string } | null | undefined>(undefined)
  const [password, setPassword] = useState(''); const [again, setAgain] = useState(''); const [err, setErr] = useState('')
  const [mail, setMail] = useState(''); const [sent, setSent] = useState('')
  useEffect(() => {
    api<{ name: string; email: string }>(`/auth/setup-info?token=${encodeURIComponent(token)}`).then(setInfo).catch(() => setInfo(null))
  }, [token])
  async function submit(e: React.FormEvent) {
    e.preventDefault(); setErr('')
    if (!/[A-Za-z]/.test(password) || !/\d/.test(password)) return setErr(t('Password needs a letter and a digit'))
    if (password !== again) return setErr(t('Passwords do not match'))
    try { onLogin(await api<Auth>('/auth/set-password', { body: { token, password } })) } catch (x) { setErr(errorMessage(x)) }
  }
  async function resend(e: React.FormEvent) {
    e.preventDefault(); setErr('')
    try { const r = await api<{ message: string }>('/auth/resend-link', { body: { email: mail } }); setSent(r.message) } catch (x) { setErr(errorMessage(x)) }
  }
  if (info === undefined) return <p>{t('Loading…')}</p>
  if (info === null) return (
    <form className="card" style={{ maxWidth: 420, margin: '40px auto' }} onSubmit={resend}>
      <h1>{t('This link has expired or was already used')}</h1>
      <p className="muted">{t('Enter your email and we will send a new link if you have an accepted registration.')}</p>
      <label htmlFor="rm">{t('Email')}</label><input id="rm" type="email" value={mail} onChange={e => setMail(e.target.value)} required dir="ltr" />
      {sent && <div className="success">{t('If this email has an accepted registration, a new link was sent.')}</div>}
      {err && <div className="error">{err}</div>}
      <p><button className="btn">{t('Send a new link')}</button></p>
    </form>
  )
  return (
    <form className="card" style={{ maxWidth: 420, margin: '40px auto' }} onSubmit={submit}>
      <h1>{t('Finish your account')}</h1>
      <label htmlFor="e">{t('Email')}</label><input id="e" value={info.email} disabled dir="ltr" />
      <label htmlFor="p">{t('Password (8+ characters, letters and digits)')}</label><PasswordInput id="p" minLength={8} value={password} onChange={setPassword} autoComplete="new-password" />
      <label htmlFor="a">{t('Repeat password')}</label><PasswordInput id="a" value={again} onChange={setAgain} autoComplete="new-password" />
      <PasswordRules password={password} again={again} />
      {err && <div className="error">{err}</div>}
      <p><button className="btn" disabled={!passwordOk(password, again)}>{t('Save and continue')}</button></p>
    </form>
  )
}
