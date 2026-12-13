import { useState } from 'react'
import { useT } from './i18n'

/** Password field with a show/hide toggle. */
export default function PasswordInput(p: { id: string; value: string; onChange: (v: string) => void; minLength?: number; autoComplete?: string }) {
  const t = useT()
  const [show, setShow] = useState(false)
  return (
    <div className="pw">
      <input id={p.id} type={show ? 'text' : 'password'} value={p.value} minLength={p.minLength} autoComplete={p.autoComplete}
        onChange={e => p.onChange(e.target.value)} required dir="ltr" />
      <button type="button" aria-label={show ? t('Hide password') : t('Show password')} onClick={() => setShow(!show)}>
        <span className="icon">{show ? 'visibility_off' : 'visibility'}</span>
      </button>
    </div>
  )
}
