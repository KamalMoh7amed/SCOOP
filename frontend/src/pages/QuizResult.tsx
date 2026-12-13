import { useT } from '../i18n'
import { Link } from 'react-router-dom'
import type { QuizState } from '../types'

/** mm:ss for the time an attempt took. */
export const clock = (s?: number | null) => (s == null ? '—' : `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`)

export default function QuizResult({ r }: { r: QuizState }) {
  const t = useT()
  const pct = r.percent == null ? 0 : r.percent
  return (
    <div className="card" style={{ textAlign: 'center' }} data-testid="quiz-result">
      <span className="icon" style={{ fontSize: 48, color: 'var(--ok)' }}>task_alt</span>
      <h1>{t('Quiz finished')}</h1>
      <h2 dir="ltr">{r.score ?? 0} / {r.total} ({Number.isInteger(pct) ? pct : pct.toFixed(1)}%)</h2>
      <div className="row" style={{ justifyContent: 'center' }}>
        <span className="badge Accepted">{t('Correct')}: {r.correct ?? 0}</span>
        <span className="badge Rejected">{t('Wrong')}: {r.wrong ?? 0}</span>
        <span className="badge warn">{t('Unanswered')}: {r.unanswered ?? 0}</span>
      </div>
      <div className="row" style={{ justifyContent: 'center', marginTop: 10 }}>
        <span className="badge"><span className="icon">timer</span> {t('Time taken')}: {clock(r.secondsTaken)}</span>
        {r.rank != null && r.participants != null && <span className="badge Open">{t('Your rank')}: <span dir="ltr">{r.rank} / {r.participants}</span></span>}
      </div>
      <p className="muted" style={{ marginTop: 12 }}>{t('The score adds a speed bonus: the faster you finish with the same answers, the higher your percentage.')}</p>
      {!!r.exitCount && <p className="muted">{t('Full-screen exits recorded')}: {r.exitCount}</p>}
      <p><Link className="btn ghost" to="/account">{t('Back to my account')}</Link></p>
    </div>
  )
}
