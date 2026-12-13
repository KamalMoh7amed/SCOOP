import { useCallback, useEffect, useRef, useState } from 'react'
import { useParams } from 'react-router-dom'
import { useI18n } from '../i18n'
import { api, getApiBase } from '../api'
import { errorMessage } from '../types'

interface QuizInfo { quizId: number; title: string; eventName: string; questionCount: number; isOpen: boolean; requiresEmail: boolean }
interface Question { id: number; text: string; options: string[]; seconds: number; imageUrl?: string | null }
interface State {
  finished: boolean; total: number; index?: number; secondsLeft?: number; question?: Question
  score?: number; correct?: number; wrong?: number; unanswered?: number; percent?: number
  secondsTaken?: number; rank?: number; participants?: number; exited?: boolean
}
interface Entered { token: string; name: string; email: string; state: State }

const storeKey = (code: string) => `scope.quiz.${code}`

/**
 * The public quiz door: a link or a printed QR brings a participant here, they type the email they
 * registered with, and one live session follows them until the round ends.
 */
export default function PublicQuiz() {
  const { t, lang, setLang } = useI18n()
  const { code = '' } = useParams()
  const [info, setInfo] = useState<QuizInfo | null>(null)
  const [token, setToken] = useState<string>(() => localStorage.getItem(storeKey(code)) || '')
  const [state, setState] = useState<State | null>(null)
  const [name, setName] = useState('')
  const [email, setEmail] = useState('')
  const [err, setErr] = useState('')
  const [busy, setBusy] = useState(false)
  const [left, setLeft] = useState(0)
  const tickRef = useRef<number | null>(null)

  useEffect(() => {
    api<QuizInfo>(`/q/${code}`).then(setInfo).catch(e => setErr(errorMessage(e)))
  }, [code])

  const loadState = useCallback(async () => {
    if (!token) return
    try {
      const s = await api<State>(`/q/${code}/state?token=${encodeURIComponent(token)}`)
      setState(s)
    } catch (e) {
      const msg = errorMessage(e)
      if (msg.toLowerCase().includes('not found')) { localStorage.removeItem(storeKey(code)); setToken('') }
      else setErr(msg)
    }
  }, [code, token])

  useEffect(() => { loadState() }, [loadState])

  // Keep the session alive and count the question clock locally.
  useEffect(() => {
    if (!token) return
    const beat = setInterval(() => { api(`/q/${code}/heartbeat?token=${encodeURIComponent(token)}`, { method: 'POST' }).catch(() => {}) }, 30000)
    return () => clearInterval(beat)
  }, [code, token])

  useEffect(() => {
    if (tickRef.current) window.clearInterval(tickRef.current)
    if (state?.secondsLeft === undefined) return
    setLeft(state.secondsLeft)
    tickRef.current = window.setInterval(() => setLeft(v => Math.max(0, v - 1)), 1000)
    return () => { if (tickRef.current) window.clearInterval(tickRef.current) }
  }, [state?.question?.id, state?.secondsLeft])

  async function enter(e: React.FormEvent) {
    e.preventDefault()
    setBusy(true); setErr('')
    try {
      const r = await api<Entered>(`/q/${code}/enter`, { body: { email: email.trim() } })
      localStorage.setItem(storeKey(code), r.token)
      setToken(r.token); setName(r.name); setState(r.state)
    } catch (x) { setErr(errorMessage(x)) } finally { setBusy(false) }
  }

  async function answer(selectedIndex: number) {
    if (!state?.question) return
    setBusy(true); setErr('')
    try {
      const s = await api<State>(`/q/${code}/answer?token=${encodeURIComponent(token)}`, { body: { questionId: state.question.id, selectedIndex } })
      setState(s)
    } catch (x) { setErr(errorMessage(x)) } finally { setBusy(false) }
  }

  if (err && !info) return <div className="container"><div className="card"><div className="error">{err}</div></div></div>
  if (!info) return <div className="container"><p className="muted">{t('Loading…')}</p></div>

  const head = (
    <div className="card">
      <div className="row spread" style={{ marginBottom: 6 }}>
        <span className="chip">SCOPE</span>
        <button className="btn ghost sm" onClick={() => setLang(lang === 'ar' ? 'en' : 'ar')}>
          <span className="icon">translate</span>{lang === 'ar' ? 'English' : 'العربية'}
        </button>
      </div>
      <h1 style={{ marginBottom: 4 }} dir="auto">{info.title}</h1>
      <p className="muted" style={{ margin: 0 }} dir="auto">{info.eventName}</p>
    </div>
  )

  if (!info.isOpen && !state) return <div className="container">{head}<div className="card"><p>{t('The quiz is not open yet')}</p></div></div>

  if (!token) return (
    <div className="container">
      {head}
      <form className="card" onSubmit={enter}>
        <h2>{t('Enter the quiz')}</h2>
        <p className="muted">{t('Type the email you registered with. One session per email.')}</p>
        <label htmlFor="qemail">{t('Email')}</label>
        <input id="qemail" type="email" dir="ltr" required value={email} onChange={e => setEmail(e.target.value)} />
        {err && <div className="error" style={{ marginTop: 10 }}>{err}</div>}
        <p><button className="btn gold" disabled={busy || !email.trim()}>{t('Start')}</button></p>
      </form>
    </div>
  )

  if (!state) return <div className="container">{head}<p className="muted">{t('Loading…')}</p></div>

  if (state.finished) return (
    <div className="container">
      {head}
      <div className="card">
        <h2>{t('You finished')}</h2>
        {name && <p className="muted" dir="auto">{name}</p>}
        <p style={{ fontSize: 20, fontWeight: 700 }}>
          {state.correct} / {state.total}
          {state.percent !== undefined && <span className="muted"> · {Math.round(state.percent)}%</span>}
        </p>
        {state.rank && <p className="muted">{t('Rank')} {state.rank} / {state.participants}</p>}
      </div>
    </div>
  )

  if (state.exited) return (
    <div className="container">
      {head}
      <div className="card"><p>{t('You left the quiz before finishing.')}</p></div>
    </div>
  )

  const q = state.question
  return (
    <div className="container">
      {head}
      <div className="card">
        <div className="row spread">
          <span className="muted">{t('Question')} {(state.index ?? 0) + 1} / {state.total}</span>
          <span className="chip">{left}{t('s')}</span>
        </div>
        {q?.imageUrl && <img src={q.imageUrl.startsWith('http') ? q.imageUrl : getApiBase() + q.imageUrl} alt="" style={{ maxWidth: '100%', borderRadius: 12, marginTop: 10 }} />}
        <h2 dir="auto" style={{ marginTop: 12 }}>{q?.text}</h2>
        <div className="grid" style={{ gridTemplateColumns: '1fr' }}>
          {q?.options.map((opt, i) => (
            <button key={i} className="btn ghost" disabled={busy} onClick={() => answer(i)} dir="auto" style={{ textAlign: 'start' }}>
              {opt}
            </button>
          ))}
        </div>
        {err && <div className="error" style={{ marginTop: 10 }}>{err}</div>}
      </div>
    </div>
  )
}
