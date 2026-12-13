import { useT } from '../i18n'
import { useEffect, useState } from 'react'
import { useParams } from 'react-router-dom'
import { api, download } from '../api'
import { errorMessage, type QuizResults as R } from '../types'

const clock = (s: number | null) => (s == null ? '—' : `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`)
const when = (iso: string | null) => (iso ? new Date(/Z|[+-]\d\d:\d\d$/.test(iso) ? iso : iso + 'Z').toLocaleString(undefined, { dateStyle: 'short', timeStyle: 'short' }) : '—')

export default function QuizResults() {
  const t = useT()
  const { qid } = useParams()
  const [r, setR] = useState<R | null>(null); const [err, setErr] = useState('')
  useEffect(() => { api<R>(`/quizzes/${qid}/results`).then(setR).catch(e => setErr(errorMessage(e))) }, [qid])
  return (
    <>
      <div className="row spread"><h1 dir="auto">{t('Results')}{r ? `: ${r.title}` : ''}</h1>
        <button className="btn ghost" onClick={() => download(`/quizzes/${qid}/results.csv`, `quiz-${qid}-results.csv`).catch(e => setErr(errorMessage(e)))}><span className="icon">download</span>{t('Export CSV')}</button></div>
      {err && <div className="error">{err}</div>}
      {r && <p className="muted" style={{ marginTop: 0 }}>
        {t('Finished')}: {r.finishedCount} / {r.rows.length} · {r.questionCount} {t('Questions')} · {r.resultsPublished ? t('Results published') : t('Results hidden')}
        <br />{t('Ranking: highest percentage first, then the faster finisher. The percentage adds a speed bonus of up to half a question, so the same answers finished faster score higher.')}
      </p>}
      <div className="card" style={{ overflowX: 'auto' }}>
        <table>
          <thead><tr><th>#</th><th>{t('Name')}</th><th>{t('Email')}</th><th>{t('Status')}</th><th>{t('Score')}</th><th>%</th><th>{t('Time')}</th><th>{t('Quiz exits')}</th><th>{t('Left at')}</th></tr></thead>
          <tbody>
            {r?.rows.map((x, i) => (
              <tr key={i}>
                <td className="rank">{x.rank ?? '—'}</td>
                <td dir="auto">{x.name}</td><td dir="ltr">{x.email}</td>
                <td><span className={`badge ${x.state === 'Finished' ? 'Accepted' : x.state === 'Exited' ? 'Rejected' : x.state === 'InProgress' ? 'warn' : ''}`}>{t(x.state)}</span></td>
                <td dir="ltr">{x.score === null ? '—' : `${x.score} / ${x.total}`}</td>
                <td>{x.percent === null ? '—' : `${x.percent}%`}</td>
                <td dir="ltr">{clock(x.secondsTaken)}</td><td>{x.exitCount}</td>
                <td>{when(x.leftAt)}</td>
              </tr>
            ))}
          </tbody>
        </table>
        {r?.rows.length === 0 && <p className="muted">{t('No accepted attendees yet.')}</p>}
        {r?.rows.length === 0 ? null : r?.finishedCount === 0 && <p className="muted">{t('No one has finished this quiz yet.')}</p>}
      </div>
    </>
  )
}
