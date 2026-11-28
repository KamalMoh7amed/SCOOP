export type Result = { score: number; total: number; correct: number; wrong: number; unanswered: number; percent: number; exitCount?: number }

export default function QuizResult({ r }: { r: Result }) {
  return (
    <div className="card" style={{ textAlign: 'center' }} data-testid="quiz-result">
      <span className="icon" style={{ fontSize: 48, color: 'var(--ok)' }}>task_alt</span>
      <h1>Quiz finished</h1>
      <h2>{r.score} / {r.total} ({r.percent}%)</h2>
      <div className="row" style={{ justifyContent: 'center' }}>
        <span className="badge Accepted">Correct: {r.correct}</span>
        <span className="badge Rejected">Wrong: {r.wrong}</span>
        <span className="badge warn">Unanswered: {r.unanswered}</span>
      </div>
      {!!r.exitCount && <p className="muted">Full-screen exits recorded: {r.exitCount}</p>}
    </div>
  )
}
