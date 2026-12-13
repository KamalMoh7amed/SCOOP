import { useT } from './i18n'

export const passwordRules = (p: string, again?: string) => [
  { ok: p.length >= 8, text: 'At least 8 characters' },
  { ok: /[A-Za-z]/.test(p), text: 'Contains a letter' },
  { ok: /\d/.test(p), text: 'Contains a digit' },
  { ok: p.length > 0 && p.length <= 128, text: 'No more than 128 characters' },
  ...(again === undefined ? [] : [{ ok: p.length > 0 && p === again, text: 'Both passwords match' }]),
]
export const passwordOk = (p: string, again?: string) => passwordRules(p, again).every(r => r.ok)

/** Live checklist: each rule turns green as the password meets it. */
export default function PasswordRules({ password, again }: { password: string; again?: string }) {
  const t = useT()
  return (
    <ul className="rules" aria-live="polite">
      {passwordRules(password, again).map(r => (
        <li key={r.text} className={r.ok ? 'ok' : ''}><span className="icon">{r.ok ? 'check_circle' : 'radio_button_unchecked'}</span>{t(r.text)}</li>
      ))}
    </ul>
  )
}
