import { useT } from '../i18n'
import { useEffect, useState } from 'react'
import { useNavigate, useParams } from 'react-router-dom'
import { api } from '../api'
import { errorMessage, type EventDraft, type EventPackage, type FieldType, type FormField } from '../types'

const TYPES: FieldType[] = ['text', 'email', 'phone', 'number', 'select', 'file', 'image']
const blank: EventDraft = { registrationDeadline: null, capacity: null, name: '', description: '', logoUrl: '', isOpen: true, acceptanceSubject: 'You are accepted', acceptanceBody: 'Congratulations, you were accepted.', fields: [], packages: [] }

export default function EventEditor() {
  const t = useT()
  const { id } = useParams(); const nav = useNavigate()
  const [ev, setEv] = useState<EventDraft>(blank); const [err, setErr] = useState('')
  useEffect(() => { if (id) api<EventDraft>(`/events/${id}/admin`).then(e => setEv({ ...blank, ...e, fields: e.fields.map((f, i) => ({ ...f, order: i })) })) }, [id])
  const set = <K extends keyof EventDraft>(k: K, v: EventDraft[K]) => setEv(e => ({ ...e, [k]: v }))
  const setField = <K extends keyof FormField>(i: number, k: K, v: FormField[K]) => set('fields', ev.fields.map((f, j) => j === i ? { ...f, [k]: v } : f))
  const setPkg = <K extends keyof EventPackage>(i: number, k: K, v: EventPackage[K]) => set('packages', ev.packages.map((p, j) => j === i ? { ...p, [k]: v } : p))

  async function save() {
    setErr('')
    const body = { ...ev, fields: ev.fields.map((f, i) => ({ ...f, order: i, key: f.key || f.label.toLowerCase().replace(/[^a-z0-9]+/g, '_') })), packages: ev.packages.map(p => ({ ...p, price: Number(p.price) || 0 })) }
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
        <label><input type="checkbox" style={{ width: 'auto' }} checked={ev.isOpen} onChange={e => set('isOpen', e.target.checked)} /> {t('Open for registration')}</label>
      </div>
      <div className="card">
        <div className="row spread"><h2>{t('Registration fields')}</h2><button className="btn ghost sm" onClick={() => set('fields', [...ev.fields, { key: '', label: '', type: 'text', options: '', required: true }])}><span className="icon">add</span>{t('Field')}</button></div>
        <p className="muted">{t('Name and email are always collected.')}</p>
        {ev.fields.map((f, i) => (
          <div className="row" key={i} style={{ marginBottom: 8 }}>
            <input style={{ flex: 2 }} placeholder={t('Label')} value={f.label} onChange={e => setField(i, 'label', e.target.value)} />
            <select style={{ flex: 1 }} value={f.type} onChange={e => setField(i, 'type', e.target.value as FieldType)}>{TYPES.map(t => <option key={t}>{t}</option>)}</select>
            {f.type === 'select' && <input style={{ flex: 2 }} placeholder={t('Options, comma separated')} value={f.options || ''} onChange={e => setField(i, 'options', e.target.value)} />}
            <label style={{ margin: 0 }}><input type="checkbox" style={{ width: 'auto' }} checked={f.required} onChange={e => setField(i, 'required', e.target.checked)} /> {t('Required')}</label>
            <button className="btn bad sm" onClick={() => set('fields', ev.fields.filter((_, j) => j !== i))}><span className="icon">close</span></button>
          </div>
        ))}
      </div>
      <div className="card">
        <div className="row spread"><h2>{t('Packages')}</h2><button className="btn ghost sm" onClick={() => set('packages', [...ev.packages, { name: '', description: '', price: 0 }])}><span className="icon">add</span>{t('Package')}</button></div>
        {ev.packages.map((p, i) => (
          <div className="row" key={i} style={{ marginBottom: 8 }}>
            <input style={{ flex: 2 }} placeholder={t('Name')} value={p.name} onChange={e => setPkg(i, 'name', e.target.value)} />
            <input style={{ flex: 3 }} placeholder="Description" value={p.description || ''} onChange={e => setPkg(i, 'description', e.target.value)} />
            <input style={{ flex: 1 }} type="number" placeholder={t('Price')} value={p.price} onChange={e => setPkg(i, 'price', e.target.value)} />
            <button className="btn bad sm" onClick={() => set('packages', ev.packages.filter((_, j) => j !== i))}><span className="icon">close</span></button>
          </div>
        ))}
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
