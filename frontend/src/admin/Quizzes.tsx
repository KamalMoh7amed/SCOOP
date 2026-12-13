import { useT } from '../i18n'
import { useCallback, useEffect, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { api, getApiBase, getAuth } from '../api'
import { errorMessage, type AdminQuiz } from '../types'

const publicLink = (q: AdminQuiz) => (q.publicCode ? `${window.location.origin}/q/${q.publicCode}` : '')

export default function Quizzes() {
  const t = useT()
  const { id } = useParams()
  const [list, setList] = useState<AdminQuiz[]>([]); const [err, setErr] = useState('')
  const [qr, setQr] = useState<Record<number, string>>({}); const [copied, setCopied] = useState(0)
  const load = useCallback(() => api<AdminQuiz[]>(`/events/${id}/quizzes`).then(setList).catch(e => setErr(errorMessage(e))), [id])
  useEffect(() => { load() }, [load])

  // The QR is drawn by the server (it owns the link), so it is fetched with the admin token
  // and shown from a blob URL instead of a plain <img src>.
  useEffect(() => {
    let alive = true
    const made: string[] = []
    list.filter(q => q.publicCode).forEach(q => {
      const auth = getAuth()
      fetch(`${getApiBase()}/api/quizzes/${q.id}/qr.png?baseUrl=${encodeURIComponent(window.location.origin)}`, { headers: auth ? { Authorization: `Bearer ${auth.token}` } : {} })
        .then(r => (r.ok ? r.blob() : null))
        .then(b => {
          if (!b || !alive) return
          const url = URL.createObjectURL(b); made.push(url)
          setQr(prev => ({ ...prev, [q.id]: url }))
        })
        .catch(() => {})
    })
    return () => { alive = false; made.forEach(u => URL.revokeObjectURL(u)) }
  }, [list])

  const copy = async (q: AdminQuiz) => {
    try { await navigator.clipboard.writeText(publicLink(q)); setCopied(q.id); setTimeout(() => setCopied(0), 1500) } catch { setErr(t('Copy the link from the address bar')) }
  }
  const togglePublish = async (q: AdminQuiz) => { setErr(''); try { await api(`/quizzes/${q.id}/publish`, { body: { publish: !q.resultsPublished } }); load() } catch (e) { setErr(errorMessage(e)) } }
  const toggle = async (q: AdminQuiz) => { setErr(''); try { await api(`/quizzes/${q.id}/open`, { body: { open: !q.isOpen } }); load() } catch (e) { setErr(errorMessage(e)) } }
  const del = async (q: AdminQuiz) => { if (confirm(t('Delete this quiz and its results?'))) { await api(`/quizzes/${q.id}`, { method: 'DELETE' }); load() } }
  return (
    <>
      <div className="row spread"><h1>{t('Quizzes')}</h1><Link className="btn" to={`/admin/events/${id}/quizzes/new`}><span className="icon">add</span>{t('New quiz')}</Link></div>
      {err && <div className="error">{err}</div>}
      {list.length === 0 && <p className="muted">{t('No quizzes yet. Each quiz is one topic or section; attendees only see it while it is open.')}</p>}
      {list.map(q => (
        <div className="card" key={q.id}>
          <div className="row spread">
            <div><strong dir="auto">{q.title}</strong><div className="muted">{q.questions.length} {t('questions')} · <span className={`badge ${q.isOpen ? 'Open' : ''}`}>{q.isOpen ? t('Open') : t('Closed')}</span> · <span className={`badge ${q.resultsPublished ? 'Open' : ''}`}>{q.resultsPublished ? t('Results published') : t('Results hidden')}</span></div></div>
            <div className="row">
              <button className={`btn sm ${q.isOpen ? 'bad' : 'ok'}`} onClick={() => toggle(q)}><span className="icon">{q.isOpen ? 'lock' : 'lock_open'}</span>{q.isOpen ? t('Close') : t('Open')}</button>
              <button className={`btn sm ${q.resultsPublished ? 'bad' : 'ok'}`} onClick={() => togglePublish(q)}><span className="icon">{q.resultsPublished ? 'visibility_off' : 'visibility'}</span>{q.resultsPublished ? t('Unpublish results') : t('Publish results')}</button>
              <Link className="btn ghost sm" to={`/admin/quizzes/${q.id}/results`}><span className="icon">leaderboard</span>{t('Results')}</Link>
              {!q.hasAttempts && <Link className="btn ghost sm" to={`/admin/events/${id}/quizzes/${q.id}`}><span className="icon">edit</span>{t('Edit')}</Link>}
              <button className="btn bad sm" onClick={() => del(q)}><span className="icon">delete</span></button>
            </div>
          </div>
          {q.publicCode && (
            <div className="row spread" style={{ alignItems: 'flex-start', gap: 14, marginTop: 12, flexWrap: 'wrap' }}>
              <div style={{ minWidth: 240, flex: 1 }}>
                <div className="muted" style={{ fontSize: 13 }}>{t('Quiz link')}</div>
                <a href={publicLink(q)} target="_blank" rel="noreferrer" dir="ltr" style={{ wordBreak: 'break-all', fontWeight: 600 }}>{publicLink(q)}</a>
                <div className="muted" style={{ fontSize: 13, marginTop: 6 }}>{t('Print the QR or share the link with the attendees.')}</div>
                <div className="row" style={{ gap: 6, marginTop: 8, flexWrap: 'wrap' }}>
                  <button className="btn ghost sm" onClick={() => copy(q)}><span className="icon">content_copy</span>{copied === q.id ? t('Copied') : t('Copy link')}</button>
                  <a className="btn ghost sm" href={publicLink(q)} target="_blank" rel="noreferrer"><span className="icon">open_in_new</span>{t('Open link')}</a>
                  {qr[q.id] && <a className="btn ghost sm" href={qr[q.id]} download={`quiz-${q.publicCode}.png`}><span className="icon">download</span>{t('QR')}</a>}
                </div>
              </div>
              {qr[q.id] && <img src={qr[q.id]} alt={`QR ${q.publicCode}`} width={132} height={132} style={{ borderRadius: 10, background: '#fff', border: '1px solid var(--line)' }} />}
            </div>
          )}
        </div>
      ))}
    </>
  )
}
