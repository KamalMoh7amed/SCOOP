import { useT } from '../i18n'
import { useCallback, useEffect, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { QRCodeSVG } from 'qrcode.react'
import { api } from '../api'
import { errorMessage, type AdminQuiz } from '../types'

const publicLink = (q: AdminQuiz) => (q.publicCode ? `${window.location.origin}/q/${q.publicCode}` : '')

export default function Quizzes() {
  const t = useT()
  const { id } = useParams()
  const [list, setList] = useState<AdminQuiz[]>([]); const [err, setErr] = useState('')
  const [copied, setCopied] = useState(0)
  const load = useCallback(() => api<AdminQuiz[]>(`/events/${id}/quizzes`).then(setList).catch(e => setErr(errorMessage(e))), [id])
  useEffect(() => { load() }, [load])

  const copy = async (q: AdminQuiz) => {
    try { await navigator.clipboard.writeText(publicLink(q)); setCopied(q.id); setTimeout(() => setCopied(0), 1500) } catch { setErr(t('Copy the link from the address bar')) }
  }
  // Old quizzes were created before the public link existed: one call gives them a code.
  const makeLink = async (q: AdminQuiz) => { setErr(''); try { await api(`/quizzes/${q.id}/public-code`, { method: 'POST' }); load() } catch (e) { setErr(errorMessage(e)) } }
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
              <Link className="btn ghost sm" to={`/admin/events/${id}/quizzes/${q.id}`}><span className="icon">edit</span>{t('Edit')}</Link>
              <button className="btn bad sm" onClick={() => del(q)}><span className="icon">delete</span></button>
            </div>
          </div>
          <div className="row spread" style={{ alignItems: 'flex-start', gap: 14, marginTop: 12, flexWrap: 'wrap' }}>
            <div style={{ minWidth: 240, flex: 1 }}>
              <div className="muted" style={{ fontSize: 13 }}>{t('Quiz link')}</div>
              {q.publicCode ? (
                <>
                  <a href={publicLink(q)} target="_blank" rel="noreferrer" dir="ltr" style={{ wordBreak: 'break-all', fontWeight: 600 }}>{publicLink(q)}</a>
                  <div className="muted" style={{ fontSize: 13, marginTop: 6 }}>{t('Print the QR or share the link with the attendees.')}</div>
                  <div className="row" style={{ gap: 6, marginTop: 8, flexWrap: 'wrap' }}>
                    <button className="btn ghost sm" onClick={() => copy(q)}><span className="icon">content_copy</span>{copied === q.id ? t('Copied') : t('Copy link')}</button>
                    <Link className="btn ghost sm" to={`/admin/events/${id}/quizzes/${q.id}/qr`}><span className="icon">fullscreen</span>{t('Projector QR')}</Link>
                    <a className="btn ghost sm" href={publicLink(q)} target="_blank" rel="noreferrer"><span className="icon">open_in_new</span>{t('Open link')}</a>
                  </div>
                </>
              ) : (
                <>
                  <div className="muted" style={{ fontSize: 13, marginTop: 2 }}>{t('This quiz has no public link yet.')}</div>
                  <div className="row" style={{ marginTop: 8 }}>
                    <button className="btn ok sm" onClick={() => makeLink(q)}><span className="icon">link</span>{t('Generate link')}</button>
                  </div>
                </>
              )}
            </div>
            {q.publicCode && <QRCodeSVG value={publicLink(q)} size={132} level="M" style={{ borderRadius: 10, background: '#fff', border: '1px solid var(--line)', padding: 6 }} />}
          </div>
        </div>
      ))}
    </>
  )
}
