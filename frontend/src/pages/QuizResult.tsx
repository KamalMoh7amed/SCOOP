import { useT } from '../i18n'
import type { QuizState } from '../types'

export default function QuizResult({ r }: { r: QuizState }) {
  const t = useT()
  return (
    <div className="card" style={{ textAlign: 'center' }} data-testid="quiz-result">
      <span className="icon" style={{ fontSize: 48, color: 'var(--ok)' }}>task_alt</span>
      <h1>{t('Quiz finished')}</h1>
      <h2>{r.score ?? 0} / {r.total} ({r.percent ?? 0}%)</h2>
      <div className="row" style={{ justifyContent: 'center' }}>
        <span className="badge Accepted">{t('Correct')}: {r.correct ?? 0}</span>
        <span className="badge Rejected">{t('Wrong')}: {r.wrong ?? 0}</span>
        <span className="badge warn">{t('Unanswered')}: {r.unanswered ?? 0}</span>
      </div>
      {!!r.exitCount && <p className="muted">{t('Full-screen exits recorded')}: {r.exitCount}</p>}
    </div>
  )
}
