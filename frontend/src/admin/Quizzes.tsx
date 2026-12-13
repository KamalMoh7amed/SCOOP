import { useT } from '../i18n'
import { useCallback, useEffect, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { api } from '../api'
import { errorMessage, type AdminQuiz } from '../types'

export default function Quizzes() {
  const t = useT()
  const { id } = useParams()
  const [list, setList] = useState<AdminQuiz[]>([]); const [err, setErr] = useState('')
  const load = useCallback(() => api<AdminQuiz[]>(`/events/${id}/quizzes`).then(setList).catch(e => setErr(errorMessage(e))), [id])
  useEffect(() => { load() }, [load])
  const togglePublish = async (q: AdminQuiz) => { setErr(''); try { await api(`/quizzes/${q.id}/publish`, { body: { publish: !q.resultsPublished } }); load() } catch (e) { setErr(errorMessage(e)) } }
  const toggle = async (q: AdminQuiz) => { setErr(''); try { await api(`/quizzes/${q.id}/open`, { body: { open: !q.isOpen } }); load() } catch (e) { setErr(errorMessage(e)) } }
  const del = async (q: AdminQuiz) => { if (confirm(t('Delete this quiz and its results?'))) { await api(`/quizzes/${q.id}`, { method: 'DELETE' }); load() } }
  return (
    <>
      <div className="row spread"><h1>{t('Quizzes')}</h1><Link className="btn" to={`/admin/events/${id}/quizzes/new`}><span className="icon">add</span>{t('New quiz')}</Link></div>
      {err && <div className="error">{err}</div>}
      {list.length === 0 && <p className="muted">{t('No quizzes yet. Each quiz is one topic or section; attendees only see it while it is open.')}</p>}
      {list.map(q => (
        <div className="card row spread" key={q.id}>
          <div><strong dir="auto">{q.title}</strong><div className="muted">{q.questions.length} {t('questions')} · <span className={`badge ${q.isOpen ? 'Open' : ''}`}>{q.isOpen ? t('Open') : t('Closed')}</span> · <span className={`badge ${q.resultsPublished ? 'Open' : ''}`}>{q.resultsPublished ? t('Results published') : t('Results hidden')}</span></div></div>
          <div className="row">
            <button className={`btn sm ${q.isOpen ? 'bad' : 'ok'}`} onClick={() => toggle(q)}><span className="icon">{q.isOpen ? 'lock' : 'lock_open'}</span>{q.isOpen ? t('Close') : t('Open')}</button>
            <button className={`btn sm ${q.resultsPublished ? 'bad' : 'ok'}`} onClick={() => togglePublish(q)}><span className="icon">{q.resultsPublished ? 'visibility_off' : 'visibility'}</span>{q.resultsPublished ? t('Unpublish results') : t('Publish results')}</button>
            <Link className="btn ghost sm" to={`/admin/quizzes/${q.id}/results`}><span className="icon">leaderboard</span>{t('Results')}</Link>
            {!q.hasAttempts && <Link className="btn ghost sm" to={`/admin/events/${id}/quizzes/${q.id}`}><span className="icon">edit</span>{t('Edit')}</Link>}
            <button className="btn bad sm" onClick={() => del(q)}><span className="icon">delete</span></button>
          </div>
        </div>
      ))}
    </>
  )
}
