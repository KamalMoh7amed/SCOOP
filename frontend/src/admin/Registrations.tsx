import { useT } from '../i18n'
import { useCallback, useEffect, useState } from 'react'
import { useParams } from 'react-router-dom'
import { api, download } from '../api'
import { errorMessage, type FormField, type PublicEvent, type RegistrationRow } from '../types'

export default function Registrations() {
  const t = useT()
  const { id } = useParams()
  const [rows, setRows] = useState<RegistrationRow[]>([]); const [fields, setFields] = useState<FormField[]>([])
  const [mode, setMode] = useState('first_n'); const [n, setN] = useState(100); const [key, setKey] = useState(''); const [value, setValue] = useState('')
  const [msg, setMsg] = useState(''); const [err, setErr] = useState('')
  const load = useCallback(() => api<RegistrationRow[]>(`/events/${id}/registrations`).then(setRows), [id])
  useEffect(() => { load(); api<PublicEvent>(`/events/${id}`).then(e => setFields(e.fields)) }, [id, load])
  const act = async (rid: number, what: 'accept' | 'reject' | 'resend') => { setErr(''); try { await api(`/registrations/${rid}/${what}`, { method: 'POST' }); load() } catch (e) { setErr(errorMessage(e)) } }
  const byRule = async () => {
    setErr(''); setMsg('')
    try { const r = await api<{ accepted: number }>(`/events/${id}/accept-by-rule`, { body: { mode, n, key, value } }); setMsg(`${r.accepted} accepted`); load() } catch (e) { setErr(errorMessage(e)) }
  }
  return (
    <>
      <div className="row spread"><h1>{t('Registrations')}</h1><button className="btn ghost" onClick={() => download(`/events/${id}/registrations.csv`, `registrations-${id}.csv`).catch(e => setErr(errorMessage(e)))}><span className="icon">download</span>{t('Export CSV')}</button></div>
      <div className="card row">
        <strong>{t('Accept pending by rule:')}</strong>
        <select style={{ width: 'auto' }} value={mode} onChange={e => setMode(e.target.value)}>
          <option value="first_n">{t('First N')}</option><option value="field_equals">{t('Field equals')}</option><option value="all">{t('All')}</option>
        </select>
        {mode === 'first_n' && <input style={{ width: 90 }} type="number" value={n} onChange={e => setN(+e.target.value)} />}
        {mode === 'field_equals' && <>
          <select style={{ width: 'auto' }} value={key} onChange={e => setKey(e.target.value)}><option value="">Field…</option>{fields.map(f => <option key={f.key} value={f.key}>{f.label}</option>)}</select>
          <input style={{ width: 160 }} placeholder={t('Value')} value={value} onChange={e => setValue(e.target.value)} />
        </>}
        <button className="btn sm" onClick={byRule}><span className="icon">done_all</span>{t('Accept')}</button>
      </div>
      {msg && <div className="success">{msg}</div>}{err && <div className="error">{err}</div>}
      <div className="card" style={{ overflowX: 'auto' }}>
        <table>
          <thead><tr><th>{t('Name')}</th><th>{t('Email')}</th><th>{t('Status')}</th><th>{t('Quiz exits')}</th><th>{t('Details')}</th><th /></tr></thead>
          <tbody>
            {rows.map(r => (
              <tr key={r.id}>
                <td style={{ whiteSpace: 'nowrap' }} dir="auto">{r.name}</td><td>{r.email}</td>
                <td><span className={`badge ${r.status}`}>{t(r.status)}</span>{r.status === 'Accepted' && (r.emailSent ? <span className="badge" title="Email sent"><span className="icon" style={{ fontSize: 16 }}>mark_email_read</span></span> : <span className="badge Rejected" title={r.emailError || 'Email not sent'}>{t('email failed')}</span>)}</td>
                <td>{r.quiz ? <span className={`badge ${r.quiz.exitCount > 0 ? 'warn' : ''}`}>{r.quiz.exitCount} exits · {r.quiz.finished ? `score ${r.quiz.score}` : 'in progress'}</span> : '—'}</td>
                <td className="muted">{Object.entries(r.data || {}).map(([k, v]) => {
                  const f = fields.find(x => x.key === k)
                  return f && (f.type === 'file' || f.type === 'image')
                    ? <button key={k} className="btn ghost sm" onClick={() => download(`/registrations/${r.id}/files/${k}`, `${r.name}-${k}`).catch(e => setErr(errorMessage(e)))}><span className="icon">attach_file</span>{f.label}</button>
                    : <span key={k}>{f?.label ?? k}: {String(v)} · </span>
                })}</td>
                <td className="actions">
                  {r.status === 'Pending' && <>
                    <button className="btn ok sm" onClick={() => act(r.id, 'accept')}><span className="icon">check</span></button>
                    <button className="btn bad sm" onClick={() => act(r.id, 'reject')}><span className="icon">close</span></button>
                  </>}
                  {r.status === 'Accepted' && <button className="btn ghost sm" title="Resend email" onClick={() => act(r.id, 'resend')}><span className="icon">forward_to_inbox</span></button>}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </>
  )
}
