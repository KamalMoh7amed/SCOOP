import { useT } from '../i18n'
import { useCallback, useEffect, useRef, useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { api, getApiBase, getAuth } from '../api'
import { errorMessage, type QuizState } from '../types'
import QuizResult from './QuizResult'

export default function Quiz() {
  const { id } = useParams()
  const nav = useNavigate()
  const t = useT()
  const [st, setSt] = useState<QuizState | null>(null)
  const [sel, setSel] = useState<number | null>(null)
  const [left, setLeft] = useState(0)
  const [err, setErr] = useState('')
  const [fsOk, setFsOk] = useState(!!document.fullscreenElement)
  const started = useRef(false)
  const qid = st?.question?.id
  const running = st !== null && !st.finished && !st.exited

  const apply = useCallback((s: QuizState) => { setSt(s); setSel(null); setLeft(s.secondsLeft ?? 0) }, [])

  const begin = async () => {
    try { await document.documentElement.requestFullscreen(); setFsOk(true) } catch { /* user denied */ }
    try { apply(await api<QuizState>(`/quizzes/${id}/start`, { method: 'POST' })); started.current = true } catch (e) { setErr(errorMessage(e)) }
  }

  // anti-cheat: count every time the user leaves fullscreen / tab / window while quiz is running
  useEffect(() => {
    const running = () => started.current && st && !st.finished && !st.exited
    const report = () => { if (running()) api(`/quizzes/${id}/exit`, { method: 'POST' }).catch(() => {}) }
    const onFs = () => { const inFs = !!document.fullscreenElement; setFsOk(inFs); if (!inFs) report() }
    const onVis = () => { if (document.hidden) report() }
    const block = (e: Event) => { if (running()) e.preventDefault() }
    for (const t of ['copy', 'cut', 'paste', 'contextmenu']) document.addEventListener(t, block)
    document.addEventListener('fullscreenchange', onFs)
    document.addEventListener('visibilitychange', onVis)
    return () => { for (const t of ['copy', 'cut', 'paste', 'contextmenu']) document.removeEventListener(t, block); document.removeEventListener('fullscreenchange', onFs); document.removeEventListener('visibilitychange', onVis) }
  }, [id, st])

  // Leaving the page (back button, closing the tab, switching app) is recorded as leaving the quiz:
  // the attempt then shows as "Exited" with the time, and is not treated as a submission.
  const runningRef = useRef(false)
  runningRef.current = running
  useEffect(() => {
    const leave = () => {
      if (!runningRef.current) return
      runningRef.current = false
      const auth = getAuth()
      try {
        fetch(`${getApiBase()}/api/quizzes/${id}/leave`, {
          method: 'POST', keepalive: true, headers: auth ? { Authorization: `Bearer ${auth.token}` } : {},
        }).catch(() => {})
      } catch { /* the browser is closing */ }
    }
    window.addEventListener('pagehide', leave)
    return () => { window.removeEventListener('pagehide', leave); leave() }
  }, [id])

  const leaveNow = async () => {
    if (!window.confirm(t('Leaving now is recorded and your attempt is not counted as a submission. Leave the quiz?'))) return
    runningRef.current = false
    try { await api(`/quizzes/${id}/leave`, { method: 'POST' }) } catch { /* already left */ }
    if (document.fullscreenElement) document.exitFullscreen().catch(() => {})
    nav('/account')
  }

  const timedOut = useRef(false)
  const submit = useCallback(async (choice: number | null) => {
    if (!qid || timedOut.current) return
    timedOut.current = true
    try {
      apply(await api<QuizState>(`/quizzes/${id}/answer`, { body: { questionId: qid, selectedIndex: choice } }))
    } catch (e) { setErr(errorMessage(e)) } finally { timedOut.current = false }
  }, [id, qid, apply])

  useEffect(() => {
    if (!running) return
    const t = setInterval(() => setLeft(l => (l > 0 ? l - 1 : 0)), 1000)
    return () => clearInterval(t)
  }, [qid, running])

  // time over: submit the current selection (or no answer = wrong) once; the server marks it and advances
  useEffect(() => {
    if (st && !st.finished && !st.exited && left === 0) { const t = setTimeout(() => submit(sel), 1200); return () => clearTimeout(t) }
  }, [left, st, sel, submit])

  if (err) return <div className="error">{err}</div>
  if (!st) return (
    <div className="card" style={{ textAlign: 'center' }}>
      <h1>{t('Quiz')}</h1>
      <p className="muted">{t('The quiz runs in full screen. Leaving full screen or switching tabs is recorded and shown to the admin. Each question has a time limit; unanswered questions count as wrong.')}</p>
      <p className="muted">{t('The score adds a speed bonus: the faster you finish with the same answers, the higher your percentage.')}</p>
      <button className="btn" onClick={begin}><span className="icon">fullscreen</span>{t('Start')}</button>
    </div>
  )
  if (st.exited) {
    if (document.fullscreenElement) document.exitFullscreen().catch(() => {})
    return (
      <div className="card" style={{ textAlign: 'center' }}>
        <span className="icon" style={{ fontSize: 48, color: 'var(--gold)' }}>logout</span>
        <h1>{t('You left the quiz')}</h1>
        <p className="muted">{t('Your attempt was recorded as left. It is not counted as a submission.')}</p>
        <div className="row" style={{ justifyContent: 'center' }}>
          <button className="btn" onClick={begin}><span className="icon">quiz</span>{t('Back to the quiz')}</button>
          <Link className="btn ghost" to="/account">{t('Back to my account')}</Link>
        </div>
      </div>
    )
  }
  if (st.finished) {
    if (document.fullscreenElement) document.exitFullscreen().catch(() => {})
    return <QuizResult r={st} />
  }
  const q = st.question!
  return (
    <div className="quiz"><div className="box card">
      {!fsOk && <div className="error"><span className="icon">warning</span> {t('You left full screen. This was recorded.')} <button className="btn sm" onClick={() => document.documentElement.requestFullscreen()}>{t('Return')}</button></div>}
      <div className="row spread"><span className="badge">{t('Question')} {(st.index ?? 0) + 1} / {st.total}</span><span className="badge warn"><span className="icon">timer</span> {Math.max(left, 0)}s</span></div>
      <div className={`timer ${left <= 5 ? 'low' : ''}`}><div style={{ width: `${Math.max(0, (left / q.seconds) * 100)}%` }} /></div>
      <h2>{q.text}</h2>
      {q.imageUrl && <img className="qimg" src={`${getApiBase()}${q.imageUrl}`} alt="" />}
      {q.options.map((o, i) => (
        <button key={i} className={`opt ${sel === i ? 'sel' : ''}`} disabled={left <= 0} onClick={() => setSel(i)}>{o}</button>
      ))}
      <div className="row spread">
        <button className="btn bad sm" onClick={leaveNow}><span className="icon">logout</span>{t('Leave quiz')}</button>
        <button className="btn" disabled={sel === null || left <= 0} onClick={() => submit(sel)}>{t('Next')}<span className="icon flip">arrow_forward</span></button>
      </div>
    </div></div>
  )
}
