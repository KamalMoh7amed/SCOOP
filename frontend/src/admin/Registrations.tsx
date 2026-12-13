import { useT } from '../i18n'
import { useCallback, useEffect, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { api, download, getApiBase, getAuth } from '../api'
import { errorMessage, type PublicEvent, type RegistrationRow } from '../types'

// Uploaded files need the admin token, so previews fetch them as blobs.
async function blobUrl(path: string): Promise<string> {
  const auth = getAuth()
  const res = await fetch(`${getApiBase()}/api${path}`, { headers: auth ? { Authorization: `Bearer ${auth.token}` } : {} })
  if (!res.ok) throw new Error('load failed')
  return URL.createObjectURL(await res.blob())
}

function ImagePreview({ rid, k, alt }: { rid: number; k: string; alt: string }) {
  const [url, setUrl] = useState<string | null>(null)
  useEffect(() => {
    let u: string | null = null, dead = false
    blobUrl(`/registrations/${rid}/files/${k}`).then(x => { if (dead) URL.revokeObjectURL(x); else { u = x; setUrl(x) } }).catch(() => {})
    return () => { dead = true; if (u) URL.revokeObjectURL(u) }
  }, [rid, k])
  return url ? <a href={url} target="_blank" rel="noreferrer"><img className="thumb" src={url} alt={alt} /></a> : <span className="muted">…</span>
}

export default function Registrations() {
  const t = useT()
  const { id } = useParams()
  const [rows, setRows] = useState<RegistrationRow[]>([])
  const [ev, setEv] = useState<PublicEvent | null>(null)
  const [n, setN] = useState(50)
  const [msg, setMsg] = useState(''); const [err, setErr] = useState('')
  const [busy, setBusy] = useState(false)
  const [sel, setSel] = useState<RegistrationRow | null>(null)
  const [infoOpen, setInfoOpen] = useState(false)
  const [info, setInfo] = useState({ date: '', place: '', message: '' })
  const [allInfo, setAllInfo] = useState({ date: '', place: '', message: '' })

  const load = useCallback(async () => {
    const rs = await api<RegistrationRow[]>(`/events/${id}/registrations`)
    setRows(rs); setSel(s => (s ? rs.find(r => r.id === s.id) ?? null : null))
  }, [id])
  useEffect(() => {
    load().catch(e => setErr(errorMessage(e)))
    api<PublicEvent>(`/events/${id}`).then(setEv).catch(() => {})
  }, [id, load])

  const fields = ev?.fields ?? []
  const packages = ev?.packages ?? []
  const pending = rows.filter(r => r.status === 'Pending').length
  const accepted = rows.filter(r => r.status === 'Accepted').length
  const pkgName = (pid?: number | null) => packages.find(p => p.id === pid)?.name
  const pkgDesc = (pid?: number | null) => packages.find(p => p.id === pid)?.description

  const run = async (fn: () => Promise<void>) => { setErr(''); setMsg(''); setBusy(true); try { await fn(); await load() } catch (e) { setErr(errorMessage(e)) } finally { setBusy(false) } }
  const act = (rid: number, what: 'accept' | 'reject' | 'resend' | 'wait' | 'unaccept') => run(async () => { await api(`/registrations/${rid}/${what}`, { method: 'POST' }) })
  const byRule = (mode: 'all' | 'first_n') => run(async () => {
    if (mode === 'all' && !window.confirm(t('Accept every pending registration?'))) return
    const r = await api<{ accepted: number }>(`/events/${id}/accept-by-rule`, { body: mode === 'all' ? { mode } : { mode, n } })
    setMsg(`${r.accepted} ${t('accepted')}`)
  })
  const unacceptAll = () => run(async () => {
    if (!window.confirm(t('Un-accept every accepted registration? They go back to pending and nothing is deleted.'))) return
    const r = await api<{ unaccepted: number }>(`/events/${id}/unaccept-all`, { method: 'POST' })
    setMsg(`${r.unaccepted} ${t('un-accepted')}`)
  })
  const sendAll = () => run(async () => {
    const r = await api<{ total: number; sent: number; failed: number }>(`/events/${id}/send-info-all`, { body: allInfo })
    setMsg(`${t('Emails sent')}: ${r.sent}/${r.total}${r.failed ? ` · ${t('Failed')}: ${r.failed}` : ''}`)
  })
  const openRow = (r: RegistrationRow) => { setSel(r); setInfoOpen(false); setInfo({ date: r.infoDate ?? '', place: r.infoPlace ?? '', message: r.infoMessage ?? '' }) }
  const sendInfo = () => run(async () => { await api(`/registrations/${sel!.id}/info`, { body: info }); setMsg(t('Email sent')); setInfoOpen(false) })
  const [payNote, setPayNote] = useState('')
  const payAct = (rid: number, state: 'Confirmed' | 'Unpaid' | 'CashAtDoor') => run(async () => {
    await api(`/registrations/${rid}/payment/state`, { body: { state, note: payNote } })
    setMsg(t(state))
  })

  const phoneField = (r: RegistrationRow) => fields.find(f => f.type === 'phone' && r.data?.[f.key])
  const fmtDate = (iso?: string) => iso ? new Date(iso).toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'short' }) : ''

  return (
    <>
      <div className="row spread">
        <h1>{t('Registrations')}</h1>
        <span className="row" style={{ gap: 8 }}>
          <Link className="btn ghost" to={`/admin/events/${id}/attendance`}><span className="icon">how_to_reg</span>{t('Attendance')}</Link>
          <button className="btn ghost" onClick={() => download(`/events/${id}/attendance.html`, `attendance-${id}.html`).catch(e => setErr(errorMessage(e)))}><span className="icon">check</span>{t('Attendance list')}</button>
          <button className="btn ghost" onClick={() => download(`/events/${id}/registrations.csv`, `registrations-${id}.csv`).catch(e => setErr(errorMessage(e)))}><span className="icon">download</span>{t('Export CSV')}</button>
        </span>
      </div>
      <p className="muted" style={{ marginTop: 0 }}>{pending} {t('Pending')} · {accepted} {t('Accepted')} · {rows.length - pending - accepted} {t('other')} · {t('Click a row to see the full registration.')}</p>

      <div className="card">
        <h2>{t('Bulk accept')}</h2>
        <div className="row">
          <button className="btn ok" disabled={busy || !pending} onClick={() => byRule('all')}><span className="icon">done_all</span>{t('Accept all pending')}</button>
          <span className="row" style={{ gap: 8 }}>
            <input style={{ width: 90 }} type="number" min={1} value={n} onChange={e => setN(Math.max(1, +e.target.value || 1))} aria-label="N" />
            <button className="btn" disabled={busy || !pending} onClick={() => byRule('first_n')}><span className="icon">filter_1</span>{t('Accept first N')}</button>
          </span>
          <span className="muted">{t('in application order')}</span>
        </div>
      </div>

      <div className="card">
        <h2>{t('Bulk un-accept')}</h2>
        <div className="row">
          <button className="btn bad" disabled={busy || !accepted} onClick={unacceptAll}>{t('Un-accept all accepted')} ({accepted})</button>
          <span className="muted">{t('They go back to pending. Nothing is deleted and no email is sent.')}</span>
        </div>
      </div>

      <div className="card">
        <h2>{t('Send details to every accepted attendee')}</h2>
        <label htmlFor="adt">{t('Date / time')}</label><input id="adt" dir="auto" value={allInfo.date} onChange={e => setAllInfo({ ...allInfo, date: e.target.value })} />
        <label htmlFor="apl">{t('Place / hall')}</label><input id="apl" dir="auto" value={allInfo.place} onChange={e => setAllInfo({ ...allInfo, place: e.target.value })} />
        <label htmlFor="ams">{t('Note')}</label><textarea id="ams" rows={2} dir="auto" value={allInfo.message} onChange={e => setAllInfo({ ...allInfo, message: e.target.value })} />
        <p className="muted">{t('Every accepted attendee gets one email with these details and a QR ticket, and sees them in their account.')}</p>
        <button className="btn gold" disabled={busy || !accepted} onClick={sendAll}><span className="icon">forward_to_inbox</span>{t('Send to all')} ({accepted})</button>
      </div>

      {msg && <div className="success">{msg}</div>}{err && <div className="error">{err}</div>}

      <div className="card" style={{ padding: '6px 0' }}>
        {rows.length === 0 && <p className="muted" style={{ padding: '0 16px' }}>{t('No registrations yet.')}</p>}
        {rows.map(r => (
          <div key={r.id} className="reg-row" onClick={() => openRow(r)} role="button" tabIndex={0} onKeyDown={e => e.key === 'Enter' && openRow(r)}>
            <span className={`badge lg ${r.status}`}>{t(r.status)}</span>
            <strong dir="auto" style={{ fontSize: 16 }}>{r.name}</strong>
            <span className="muted" style={{ overflow: 'hidden', textOverflow: 'ellipsis' }}>{r.email}</span>
            {r.status === 'Accepted' && !r.emailSent && <span className="badge Rejected" title={r.emailError || ''}>{t('email failed')}</span>}
            {r.paymentStatus !== 'NotRequired' && <span className={`badge ${r.paymentStatus}`}>{t(r.paymentStatus)}</span>}
            <span className="icon flip muted" style={{ marginInlineStart: 'auto' }}>arrow_forward</span>
          </div>
        ))}
      </div>

      {sel && (
        <div className="modal-shade" onClick={() => setSel(null)}>
          <div className="modal-card" onClick={e => e.stopPropagation()}>
            <div className="row spread">
              <h2 dir="auto" style={{ margin: 0 }}>{sel.name}</h2>
              <span className="row" style={{ gap: 8 }}>
                <span className={`badge lg ${sel.status}`}>{t(sel.status)}</span>
                <button className="btn ghost sm" onClick={() => setSel(null)} aria-label={t('Close')}><span className="icon">close</span></button>
              </span>
            </div>
            <p className="muted" style={{ margin: '4px 0 12px' }}>{sel.email}{fmtDate(sel.createdAt) && ` · ${t('Registered')}: ${fmtDate(sel.createdAt)}`}</p>

            <div className="answers">
              {phoneField(sel) && <div className="a"><b>{t('Phone')}</b><span dir="ltr">{sel.data![phoneField(sel)!.key]}</span></div>}
              {pkgName(sel.packageId) && <div className="a"><b>{t('Package')}</b><span dir="auto">{pkgName(sel.packageId)}{pkgDesc(sel.packageId) ? ` — ${pkgDesc(sel.packageId)}` : ''}</span></div>}
              {sel.paymentMethod && <div className="a"><b>{t('Payment method')}</b><span dir="auto">{sel.paymentMethod}</span></div>}
              {sel.ticketCode && <div className="a"><b>{t('Ticket code')}</b><span dir="ltr">{sel.ticketCode}</span></div>}
              {sel.quiz && <div className="a"><b>{t('Quiz')}</b><span>{sel.quiz.exitCount} {t('Quiz exits')} · {sel.quiz.finished ? `${t('Score')} ${sel.quiz.score}` : t('InProgress')}</span></div>}
              {sel.paymentStatus !== 'NotRequired' && <div className="a"><b>{t('Payment')}</b><span>{t(sel.paymentStatus)} · {sel.paymentAmount} {t('EGP')}</span></div>}
            </div>

            <h2>{t('Answers')}</h2>
            <div className="answers">
              {fields.filter(f => f.type !== 'file' && f.type !== 'image').map(f => (
                <div className="a" key={f.key}><b dir="auto">{f.label}</b><span dir="auto">{sel.data?.[f.key] || '—'}</span></div>
              ))}
              {fields.filter(f => f.type === 'file' || f.type === 'image').filter(f => sel.data?.[f.key]).map(f => (
                <div className="a" key={f.key} style={{ display: 'block' }}>
                  <b dir="auto" style={{ display: 'block', marginBottom: 4 }}>{f.label}</b>
                  {f.type === 'image'
                    ? <ImagePreview rid={sel.id} k={f.key} alt={f.label} />
                    : <button className="btn ghost sm" onClick={() => download(`/registrations/${sel.id}/files/${f.key}`, `${sel.name}-${f.key}`).catch(e => setErr(errorMessage(e)))}><span className="icon">attach_file</span>{t('Download file')}</button>}
                </div>
              ))}
            </div>

            {sel.status === 'Accepted' && (
              <p className="muted" style={{ margin: '8px 0' }}>
                {sel.emailSent ? <span className="badge Accepted"><span className="icon" style={{ fontSize: 16 }}>mark_email_read</span> {t('Email sent')}</span>
                  : <span className="badge Rejected" title={sel.emailError || ''}>{t('email failed')}{sel.emailError ? `: ${sel.emailError}` : ''}</span>}
              </p>
            )}

            {sel.paymentStatus !== 'NotRequired' && (
              <div style={{ marginTop: 12, borderTop: '1px solid var(--line)', paddingTop: 8 }}>
                <div className="row spread">
                  <b>{t('Payment status')}: <span className={`badge ${sel.paymentStatus}`}>{t(sel.paymentStatus)}</span></b>
                  <span className="muted">{sel.paymentAmount} {t('EGP')}</span>
                </div>
                {sel.paymentMethod && <p className="muted" style={{ margin: '6px 0' }}>{t('Plans to pay by')}: <b dir="auto">{sel.paymentMethod}</b></p>}
                <input dir="auto" placeholder={t('Note (optional)')} defaultValue={sel.paymentNote ?? ''} onChange={e => setPayNote(e.target.value)} style={{ marginBottom: 8 }} />
                <div className="row">
                  {sel.paymentStatus !== 'Confirmed' && <button className="btn ok sm" disabled={busy} onClick={() => payAct(sel.id, 'Confirmed')}><span className="icon">check</span>{t('Mark as paid')}</button>}
                  {sel.paymentStatus !== 'CashAtDoor' && <button className="btn gold sm" disabled={busy} onClick={() => payAct(sel.id, 'CashAtDoor')}>{t('Cash at the event')}</button>}
                  {sel.paymentStatus !== 'Unpaid' && <button className="btn ghost sm" disabled={busy} onClick={() => payAct(sel.id, 'Unpaid')}><span className="icon">arrow_back</span>{t('Mark as unpaid')}</button>}
                </div>
              </div>
            )}

            <div className="row" style={{ marginTop: 12 }}>
              {(sel.status === 'Pending' || sel.status === 'Waiting' || sel.status === 'Rejected') &&
                <button className="btn ok sm" disabled={busy} onClick={() => act(sel.id, 'accept')}><span className="icon">check</span>{t('Accept')}</button>}
              {sel.status === 'Pending' &&
                <button className="btn gold sm" disabled={busy} onClick={() => act(sel.id, 'wait')}><span className="icon">hourglass_top</span>{t('Waiting')}</button>}
              {(sel.status === 'Pending' || sel.status === 'Waiting') &&
                <button className="btn bad sm" disabled={busy} onClick={() => act(sel.id, 'reject')}><span className="icon">close</span>{t('Rejected')}</button>}
              {sel.status === 'Accepted' && <>
                <button className="btn bad sm" disabled={busy} onClick={() => { if (window.confirm(t('Un-accept this registration? It goes back to pending and nothing is deleted.'))) act(sel.id, 'unaccept') }}>{t('Un-accept')}</button>
                <button className="btn gold sm" disabled={busy} onClick={() => setInfoOpen(o => !o)}><span className="icon">mail</span>{t('Send details')}</button>
                <button className="btn ghost sm" disabled={busy} onClick={() => act(sel.id, 'resend')}><span className="icon">forward_to_inbox</span>{t('Resend email')}</button>
              </>}
            </div>

            {infoOpen && sel.status === 'Accepted' && (
              <div style={{ marginTop: 12, borderTop: '1px solid var(--line)', paddingTop: 8 }}>
                <label htmlFor="idt">{t('Date / time')}</label><input id="idt" dir="auto" value={info.date} onChange={e => setInfo({ ...info, date: e.target.value })} />
                <label htmlFor="ipl">{t('Place / hall')}</label><input id="ipl" dir="auto" value={info.place} onChange={e => setInfo({ ...info, place: e.target.value })} />
                <label htmlFor="ims">{t('Note')}</label><textarea id="ims" rows={2} dir="auto" value={info.message} onChange={e => setInfo({ ...info, message: e.target.value })} />
                <div className="row" style={{ marginTop: 8 }}><button className="btn sm" disabled={busy} onClick={sendInfo}><span className="icon">send</span>{t('Send email')}</button></div>
              </div>
            )}
          </div>
        </div>
      )}
    </>
  )
}
