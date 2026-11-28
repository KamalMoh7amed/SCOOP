import { useCallback, useEffect, useRef, useState } from 'react'
import { useParams } from 'react-router-dom'
import { api } from '../api'

type State = any

export default function Quiz() {
  const { id } = useParams()
  const [st, setSt] = useState<State>(null)
  const [sel, setSel] = useState<number | null>(null)
  const [left, setLeft] = useState(0)
  const [err, setErr] = useState('')
  const [fsOk, setFsOk] = useState(!!document.fullscreenElement)
  const started = useRef(false)
  const qid = st?.question?.id

  const apply = useCallback((s: State) => { setSt(s); setSel(null); setLeft(s.secondsLeft ?? 0) }, [])

  const begin = async () => {
    try { await document.documentElement.requestFullscreen(); setFsOk(true) } catch { /* user denied */ }
    try { apply(await api(`/events/${id}/quiz/start`, { method: 'POST' })); started.current = true } catch (e: any) { setErr(e.message) }
  }

  // anti-cheat: count every time the user leaves fullscreen / tab / window while quiz is running
  useEffect(() => {
    const running = () => started.current && st && !st.finished
    const report = () => { if (running()) api(`/events/${id}/quiz/exit`, { method: 'POST' }).catch(() => {}) }
    const onFs = () => { const inFs = !!document.fullscreenElement; setFsOk(inFs); if (!inFs) report() }
    const onVis = () => { if (document.hidden) report() }
    const block = (e: Event) => { if (running()) e.preventDefault() }
    for (const t of ['copy', 'cut', 'paste', 'contextmenu']) document.addEventListener(t, block)
    document.addEventListener('fullscreenchange', onFs)
    document.addEventListener('visibilitychange', onVis)
    return () => { for (const t of ['copy', 'cut', 'paste', 'contextmenu']) document.removeEventListener(t, block); document.removeEventListener('fullscreenchange', onFs); document.removeEventListener('visibilitychange', onVis) }
  }, [id, st])

  const submit = useCallback(async (choice: number | null) => {
    if (!qid) return
    try {
      const s = choice === null ? await api(`/events/${id}/quiz/state`) : await api(`/events/${id}/quiz/answer`, { body: { questionId: qid, selectedIndex: choice } })
      apply(s)
    } catch (e: any) { setErr(e.message) }
  }, [id, qid, apply])

  useEffect(() => {
    if (!st || st.finished) return
    const t = setInterval(() => setLeft(l => l - 1), 1000)
    return () => clearInterval(t)
  }, [qid, st?.finished])

  // time over: server marks unanswered as wrong and moves on
  useEffect(() => {
    if (st && !st.finished && left <= 0) { const t = setTimeout(() => submit(sel), 2200); return () => clearTimeout(t) }
  }, [left, st, sel, submit])

  if (err) return <div className="error">{err}</div>
  if (!st) return (
    <div className="card" style={{ textAlign: 'center' }}>
      <h1>Quiz</h1>
      <p className="muted">The quiz runs in full screen. Leaving full screen or switching tabs is recorded and shown to the admin. Each question has a time limit; unanswered questions count as wrong.</p>
      <button className="btn" onClick={begin}><span className="icon">fullscreen</span>Start</button>
    </div>
  )
  if (st.finished) {
    if (document.fullscreenElement) document.exitFullscreen().catch(() => {})
    return <div className="card" style={{ textAlign: 'center' }}><h1>Done</h1><h2>{st.score} / {st.total}</h2></div>
  }
  const q = st.question
  return (
    <div className="quiz"><div className="box card">
      {!fsOk && <div className="error"><span className="icon">warning</span> You left full screen. This was recorded. <button className="btn sm" onClick={() => document.documentElement.requestFullscreen()}>Return</button></div>}
      <div className="row spread"><span className="badge">Question {st.index + 1} / {st.total}</span><span className="badge warn"><span className="icon">timer</span> {Math.max(left, 0)}s</span></div>
      <div className={`timer ${left <= 5 ? 'low' : ''}`}><div style={{ width: `${Math.max(0, (left / q.seconds) * 100)}%` }} /></div>
      <h2>{q.text}</h2>
      {q.options.map((o: string, i: number) => (
        <button key={i} className={`opt ${sel === i ? 'sel' : ''}`} disabled={left <= 0} onClick={() => setSel(i)}>{o}</button>
      ))}
      <button className="btn" disabled={sel === null || left <= 0} onClick={() => submit(sel)}>Next<span className="icon">arrow_forward</span></button>
    </div></div>
  )
}
