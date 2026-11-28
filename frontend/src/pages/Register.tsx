import { useT } from '../i18n'
import { useEffect, useState } from 'react'
import { useParams } from 'react-router-dom'
import { api } from '../api'
import { errorMessage, type MessageResponse, type PublicEvent } from '../types'

export default function Register() {
  const t = useT()
  const { id } = useParams()
  const [ev, setEv] = useState<PublicEvent | null>(null)
  const [err, setErr] = useState('')
  const [done, setDone] = useState('')
  const [busy, setBusy] = useState(false)
  useEffect(() => { api<PublicEvent>(`/events/${id}`).then(setEv).catch(e => setErr(errorMessage(e))) }, [id])

  async function submit(e: React.FormEvent<HTMLFormElement>) {
    e.preventDefault(); setErr(''); setBusy(true)
    try {
      const r = await api<MessageResponse>(`/events/${id}/register`, { form: new FormData(e.currentTarget) })
      setDone(r.message)
    } catch (x) { setErr(errorMessage(x)) } finally { setBusy(false) }
  }

  if (ev && !ev.isOpen) return <div className="card"><div className="error">{t('Registration is closed')}</div></div>
  if (!ev) return err ? <div className="error">{err}</div> : <p>{t('Loading…')}</p>
  if (done) return <div className="card"><div className="success">{done}</div></div>
  return (
    <form className="card" onSubmit={submit}>
      <div className="row">{ev.logoUrl && <img className="logo" src={ev.logoUrl} alt="" />}<h1>{ev.name}</h1></div>
      <label htmlFor="name">{t('Name')} *</label><input id="name" name="name" required maxLength={120} dir="auto" />
      <label htmlFor="email">{t('Email')} *</label><input id="email" name="email" type="email" required maxLength={200} />
      {ev.fields.map(f => (
        <div key={f.key}>
          <label htmlFor={f.key}>{f.label}{f.required && ' *'}</label>
          {f.type === 'select'
            ? <select id={f.key} name={f.key} required={f.required} defaultValue="">
                <option value="" disabled>{t('Choose…')}</option>
                {(f.options || '').split(',').map((o: string) => <option key={o.trim()}>{o.trim()}</option>)}
              </select>
            : f.type === 'file' || f.type === 'image'
              ? <input id={f.key} name={f.key} type="file" accept={f.type === 'image' ? 'image/*' : '.pdf,image/*'} required={f.required} />
              : <input id={f.key} name={f.key} type={f.type === 'phone' ? 'tel' : f.type} required={f.required} maxLength={500} dir="auto" />}
        </div>
      ))}
      {ev.packages.length > 0 && <>
        <label htmlFor="packageId">{t('Package')} *</label>
        <select id="packageId" name="packageId" required defaultValue="">
          <option value="" disabled>{t('Choose…')}</option>
          {ev.packages.map(p => <option key={p.id} value={p.id}>{p.name} — {p.price}</option>)}
        </select>
        <label htmlFor="paymentMethod">{t('Payment method')}</label>
        <input id="paymentMethod" name="paymentMethod" />
      </>}
      {err && <div className="error">{err}</div>}
      <p><button className="btn" disabled={busy}><span className="icon">send</span>{busy ? t('Sending…') : t('Submit')}</button></p>
    </form>
  )
}
