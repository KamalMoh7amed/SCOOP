import { useT } from '../i18n'
import { useEffect, useState } from 'react'
import { useNavigate, useParams } from 'react-router-dom'
import { api, getApiBase } from '../api'
import FieldInput from '../FieldInput'
import { errorMessage, type EventDraft, type EventPackage, type FieldType, type FormField } from '../types'

const TYPES: { value: FieldType; label: string }[] = [
  { value: 'text', label: 'Short answer' }, { value: 'textarea', label: 'Long answer' }, { value: 'email', label: 'Email' },
  { value: 'phone', label: 'Phone' }, { value: 'number', label: 'Number' }, { value: 'date', label: 'Date' },
  { value: 'select', label: 'Dropdown' }, { value: 'radio', label: 'Multiple choice' }, { value: 'checkbox', label: 'Checkboxes' },
  { value: 'file', label: 'File upload (PDF or image)' }, { value: 'image', label: 'Image upload' },
]
const newKey = () => `f_${Date.now().toString(36)}${Math.random().toString(36).slice(2, 5)}`
/** Server sends UTC without a zone suffix; show it in the admin's local time for the datetime-local input. */
const toLocalInput = (v?: string | null) => {
  if (!v) return ''
  const d = new Date(/Z|[+-]\d\d:\d\d$/.test(v) ? v : v + 'Z')
  const p = (n: number) => String(n).padStart(2, '0')
  return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())}T${p(d.getHours())}:${p(d.getMinutes())}`
}
const blank: EventDraft = { registrationDeadline: null, capacity: null, name: '', description: '', logoUrl: '', isOpen: true, acceptanceSubject: 'You are accepted', acceptanceBody: 'Congratulations, you were accepted.', paymentEnabled: false, instaPayEnabled: false, walletEnabled: false, instaPayHandle: null, walletNumber: null, paymentInstructions: null, fields: [], packages: [] }

export default function EventEditor() {
  const t = useT()
  const { id } = useParams(); const nav = useNavigate()
  const [ev, setEv] = useState<EventDraft>(blank); const [err, setErr] = useState(''); const [preview, setPreview] = useState(false); const [sponsorV, setSponsorV] = useState(0)
  useEffect(() => { if (id) api<EventDraft>(`/events/${id}/admin`).then(e => setEv({ ...blank, ...e, fields: e.fields.map((f, i) => ({ ...f, order: i })) })) }, [id])
  const set = <K extends keyof EventDraft>(k: K, v: EventDraft[K]) => setEv(e => ({ ...e, [k]: v }))
  const setField = <K extends keyof FormField>(i: number, k: K, v: FormField[K]) => set('fields', ev.fields.map((f, j) => j === i ? { ...f, [k]: v } : f))
  const setPkg = <K extends keyof EventPackage>(i: number, k: K, v: EventPackage[K]) => set('packages', ev.packages.map((p, j) => j === i ? { ...p, [k]: v } : p))

  const move = (i: number, d: number) => {
    const j = i + d; if (j < 0 || j >= ev.fields.length) return
    const next = [...ev.fields]; [next[i], next[j]] = [next[j], next[i]]; set('fields', next)
  }
  const duplicate = (i: number) => set('fields', [...ev.fields.slice(0, i + 1), { ...ev.fields[i], key: newKey() }, ...ev.fields.slice(i + 1)])

  async function save() {
    setErr('')
    const body = { ...ev, fields: ev.fields.map((f, i) => ({ ...f, order: i, key: f.key || newKey() })), packages: ev.packages.map(p => ({ ...p, price: Number(p.price) || 0 })) }
    try {
      if (id) await api(`/events/${id}`, { method: 'PUT', body }); else await api('/events', { body })
      nav('/admin')
    } catch (e) { setErr(errorMessage(e)) }
  }

  return (
    <>
      <h1>{id ? t('Edit event') : t('New event')}</h1>
      <div className="card">
        <label>{t('Name')}</label><input value={ev.name} onChange={e => set('name', e.target.value)} />
        <label>{t('Description')}</label><textarea rows={3} value={ev.description || ''} onChange={e => set('description', e.target.value)} />
        <label>{t('Logo URL')}</label><input value={ev.logoUrl || ''} onChange={e => set('logoUrl', e.target.value)} />
        <div className="row">
          <div style={{ flex: 1 }}><label>{t('Registration deadline (optional)')}</label><input type="datetime-local" value={(ev.registrationDeadline || '').slice(0, 16)} onChange={e => set('registrationDeadline', e.target.value ? new Date(e.target.value).toISOString() : null)} /></div>
          <div style={{ flex: 1 }}><label>{t('Capacity (optional)')}</label><input type="number" min={1} value={ev.capacity ?? ''} onChange={e => set('capacity', e.target.value ? +e.target.value : null)} /></div>
        </div>
        <div className="row">
          <div style={{ flex: 1 }}><label>{t('Event date and time (reminder email is sent 24 hours before)')}</label><input type="datetime-local" value={toLocalInput(ev.startsAt)} onChange={e => set('startsAt', e.target.value ? new Date(e.target.value).toISOString() : null)} /></div>
          <div style={{ flex: 1 }}><label>{t('Place / hall')}</label><input dir="auto" value={ev.place || ''} onChange={e => set('place', e.target.value)} /></div>
        </div>
        <label><input type="checkbox" style={{ width: 'auto' }} checked={ev.isOpen} onChange={e => set('isOpen', e.target.checked)} /> {t('Open for registration')}</label>
      </div>
      <div className="card">
        <div className="row spread"><h2>{t('Registration fields')}</h2><div className="row"><button className="btn ghost sm" onClick={() => setPreview(p => !p)}><span className="icon">visibility</span>{preview ? t('Edit') : t('Preview')}</button><button className="btn ghost sm" onClick={() => set('fields', [...ev.fields, { key: newKey(), label: '', type: 'text', options: '', required: true }])}><span className="icon">add</span>{t('Field')}</button></div></div>
        <p className="muted">{t('Name and email are always collected.')}</p>
        {preview
          ? <div><label>{t('Name')} *</label><input disabled /><label>{t('Email')} *</label><input disabled />{ev.fields.map((f, i) => <FieldInput key={f.key || i} f={f} id={`p${i}`} />)}</div>
          : ev.fields.map((f, i) => (
          <div className="row" key={f.key || i} style={{ marginBottom: 8 }}>
            <input style={{ flex: 2 }} placeholder={t('Question')} value={f.label} onChange={e => setField(i, 'label', e.target.value)} />
            <select style={{ flex: 1 }} value={f.type} onChange={e => setField(i, 'type', e.target.value as FieldType)}>{TYPES.map(o => <option key={o.value} value={o.value}>{t(o.label)}</option>)}</select>
            {(f.type === 'select' || f.type === 'radio' || f.type === 'checkbox') && <input style={{ flex: 2 }} placeholder={t('Options, comma separated')} value={f.options || ''} onChange={e => setField(i, 'options', e.target.value)} />}
            <label style={{ margin: 0 }}><input type="checkbox" style={{ width: 'auto' }} checked={f.required} onChange={e => setField(i, 'required', e.target.checked)} /> {t('Required')}</label>
            <button className="btn ghost sm" aria-label="Move up" disabled={i === 0} onClick={() => move(i, -1)}><span className="icon">arrow_upward</span></button>
            <button className="btn ghost sm" aria-label="Move down" disabled={i === ev.fields.length - 1} onClick={() => move(i, 1)}><span className="icon">arrow_downward</span></button>
            <button className="btn ghost sm" aria-label="Duplicate" onClick={() => duplicate(i)}><span className="icon">content_copy</span></button>
            <button className="btn bad sm" aria-label="Delete" onClick={() => set('fields', ev.fields.filter((_, j) => j !== i))}><span className="icon">close</span></button>
          </div>
        ))}
      </div>
      <div className="card">
        <p className="muted">{t('For each package: the name, a short description the registrant sees, and the price.')}</p>
        <div className="row spread"><h2>{t('Packages')}</h2><button className="btn ghost sm" onClick={() => set('packages', [...ev.packages, { name: '', description: '', price: 0 }])}><span className="icon">add</span>{t('Package')}</button></div>
        {ev.packages.map((p, i) => (
          <div className="row" key={i} style={{ marginBottom: 8 }}>
            <input style={{ flex: 2 }} placeholder={t('Name')} value={p.name} onChange={e => setPkg(i, 'name', e.target.value)} />
            <input style={{ flex: 3 }} placeholder={t('Description')} dir="auto" value={p.description || ''} onChange={e => setPkg(i, 'description', e.target.value)} />
            <input style={{ flex: 1 }} type="number" placeholder={t('Price')} value={p.price} onChange={e => setPkg(i, 'price', e.target.value)} />
            <button className="btn bad sm" onClick={() => set('packages', ev.packages.filter((_, j) => j !== i))}><span className="icon">close</span></button>
          </div>
        ))}
      </div>
      <div className="card">
        <h2>{t('Ticket and LinkedIn post')}</h2>
        <label><input type="checkbox" style={{ width: 'auto' }} checked={!!ev.ticketEnabled} onChange={e => set('ticketEnabled', e.target.checked)} /> {t('Give each attendee a ticket card with their photo')}</label>
        {ev.ticketEnabled && <>
          <label htmlFor="ttag">{t('Line under the SCOPE logo on the ticket')}</label>
          <input id="ttag" dir="auto" value={ev.ticketTagline || ''} placeholder="Suez Community of Oil Professionals and Engineers" onChange={e => set('ticketTagline', e.target.value)} />
          <label htmlFor="tpost">{t('Post text the attendee shares (written into the ticket image and offered for copying)')}</label>
          <textarea id="tpost" rows={4} dir="auto" value={ev.ticketPostText || ''} onChange={e => set('ticketPostText', e.target.value)} />
          <label>{t('Sponsor logo on the ticket')}</label>
          {!id ? <p className="muted">{t('Save the event first, then upload the sponsor logo.')}</p> : <div className="row">
            {ev.ticketSponsor && <img className="thumb" style={{ height: 48, width: 'auto' }} src={`${getApiBase()}/api/events/${id}/sponsor-logo?v=${sponsorV}`} alt="" />}
            <input type="file" accept="image/png,image/jpeg,image/webp" style={{ width: 'auto' }} onChange={async e => {
              const f = e.target.files?.[0]; if (!f) return
              const fd = new FormData(); fd.append('file', f)
              try { await api(`/events/${id}/sponsor-logo`, { method: 'POST', form: fd }); set('ticketSponsor', true); setSponsorV(v => v + 1) } catch (x) { setErr(errorMessage(x)) }
            }} />
            {ev.ticketSponsor && <button className="btn bad sm" onClick={async () => { try { await api(`/events/${id}/sponsor-logo`, { method: 'DELETE' }); set('ticketSponsor', false) } catch (x) { setErr(errorMessage(x)) } }}><span className="icon">close</span></button>}
          </div>}
          <p className="muted">{t('Registrants add their photo on the form. After they are accepted, the finished ticket is in My account, with a download button and a copy button for this text.')}</p>
        </>}
      </div>
      <div className="card">
        <h2>{t('Payment settings')}</h2>
        <label><input type="checkbox" style={{ width: 'auto' }} checked={!!ev.paymentEnabled} onChange={e => set('paymentEnabled', e.target.checked)} /> {t('Ask registrants how they plan to pay')}</label>
        {ev.paymentEnabled && <>
          <label>{t('Payment methods offered')}</label>
          {(ev.paymentMethods ?? []).map((m, i) => (
            <div className="row" key={m.key || i} style={{ marginBottom: 8 }}>
              <label style={{ margin: 0 }}><input type="checkbox" style={{ width: 'auto' }} checked={m.enabled} onChange={e => set('paymentMethods', (ev.paymentMethods ?? []).map((x, j) => j === i ? { ...x, enabled: e.target.checked } : x))} /> {t('On')}</label>
              <input style={{ flex: 1 }} dir="auto" value={m.label} onChange={e => set('paymentMethods', (ev.paymentMethods ?? []).map((x, j) => j === i ? { ...x, label: e.target.value } : x))} />
              <button className="btn bad sm" onClick={() => set('paymentMethods', (ev.paymentMethods ?? []).filter((_, j) => j !== i))}><span className="icon">close</span></button>
            </div>
          ))}
          <button className="btn ghost sm" onClick={() => set('paymentMethods', [...(ev.paymentMethods ?? []), { key: newKey(), label: '', enabled: true }])}><span className="icon">add</span>{t('Add a method')}</button>
        </>}
        <p className="muted">{t('Nothing is paid on the site. Registrants only pick how they plan to pay (the amount comes from the package price). Your team contacts them, then you mark each registration as paid, unpaid or cash at the event.')}</p>
      </div>
      <div className="card">
        <h2>{t('Acceptance email')}</h2>
        <label>{t('Subject')}</label><input value={ev.acceptanceSubject} onChange={e => set('acceptanceSubject', e.target.value)} />
        <label>{t('Message (the event logo is added automatically)')}</label><textarea rows={4} value={ev.acceptanceBody} onChange={e => set('acceptanceBody', e.target.value)} />
      </div>
      {err && <div className="error">{err}</div>}
      <button className="btn" onClick={save}><span className="icon">save</span>{t('Save')}</button>
    </>
  )
}
