import { useT } from './i18n'
import type { FormField } from './types'

export const CHOICE_TYPES = ['select', 'radio', 'checkbox'] as const
export const optionList = (f: Pick<FormField, 'options'>): string[] =>
  (f.options || '').split(',').map(o => o.trim()).filter(Boolean)

/** One registration question, rendered the same way in the public form and in the builder preview. */
export default function FieldInput({ f, id, value }: { f: FormField; id: string; value?: string }) {
  const t = useT()
  const opts = optionList(f)
  const picked = (value ?? '').split(',').map(x => x.trim())
  const label = <label htmlFor={id}>{f.label}{f.required && ' *'}</label>
  if (f.type === 'select') return (
    <div>{label}
      <select id={id} name={f.key} required={f.required} defaultValue={value ?? ''}>
        <option value="" disabled>{t('Choose…')}</option>
        {opts.map(o => <option key={o}>{o}</option>)}
      </select>
    </div>)
  if (f.type === 'radio' || f.type === 'checkbox') return (
    <fieldset className="choices" style={{ border: 0, padding: 0, margin: '8px 0' }}>
      <legend>{f.label}{f.required && ' *'}</legend>
      {opts.map((o, i) => (
        <label key={o} style={{ display: 'flex', gap: 8, alignItems: 'center', fontWeight: 400 }}>
          <input style={{ width: 'auto' }} type={f.type} name={f.key} value={o} defaultChecked={picked.includes(o)} required={f.required && f.type === 'radio'} id={i === 0 ? id : undefined} />{o}
        </label>
      ))}
    </fieldset>)
  if (f.type === 'textarea') return <div>{label}<textarea id={id} name={f.key} rows={4} defaultValue={value} required={f.required} maxLength={2000} dir="auto" /></div>
  if (f.type === 'file' || f.type === 'image') return (
    <div>{label}<input id={id} name={f.key} type="file" accept={f.type === 'image' ? 'image/*' : '.pdf,image/*'} required={f.required && !value} />{value && <small className="muted">{t('A file is already uploaded. Choose a new one to replace it.')}</small>}</div>)
  return <div>{label}<input id={id} name={f.key} defaultValue={value} type={f.type === 'phone' ? 'tel' : f.type} required={f.required} maxLength={500} dir="auto" /></div>
}
