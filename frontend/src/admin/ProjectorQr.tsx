import { useEffect, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { QRCodeSVG } from 'qrcode.react'
import { api } from '../api'
import { useT } from '../i18n'
import { errorMessage, type AdminQuiz } from '../types'

/**
 * What goes on the projector at the door: one large QR, the quiz name, and the short link in
 * large type for anyone whose camera will not cooperate.
 */
export default function ProjectorQr() {
  const t = useT()
  const { id, qid } = useParams()
  const [quiz, setQuiz] = useState<AdminQuiz | null>(null)
  const [err, setErr] = useState('')

  useEffect(() => {
    api<AdminQuiz[]>(`/events/${id}/quizzes`)
      .then(l => setQuiz(l.find(q => q.id === Number(qid)) || null))
      .catch(e => setErr(errorMessage(e)))
  }, [id, qid])

  const ghost: React.CSSProperties = { background: 'transparent', color: '#fff', border: '1px solid rgba(255,255,255,0.55)' }
  const link = quiz?.publicCode ? `${window.location.origin}/q/${quiz.publicCode}` : ''
  const fullscreen = () => {
    if (document.fullscreenElement) document.exitFullscreen().catch(() => {})
    else document.documentElement.requestFullscreen().catch(() => {})
  }

  if (err) return <div className="container"><div className="error">{err}</div></div>
  if (!quiz) return <div className="container"><p className="muted">{t('Loading…')}</p></div>
  if (!link) return <div className="container"><div className="card"><p>{t('This quiz has no public link yet. Generate one from the quizzes page.')}</p><Link className="btn" to={`/admin/events/${id}/quizzes`}>{t('Back to quizzes')}</Link></div></div>

  return (
    <div style={{ position: 'fixed', inset: 0, zIndex: 60, background: '#0d3960', color: '#fff', display: 'flex', flexDirection: 'column', alignItems: 'center', justifyContent: 'center', padding: '2vh 3vw', textAlign: 'center', overflow: 'hidden' }}>
      <div style={{ fontSize: 'clamp(20px, 2.4vw, 34px)', opacity: 0.85, letterSpacing: 1 }}>AAPG Suez Chapter — SCOPE</div>
      <h1 dir="auto" style={{ color: '#fff', margin: '0.6vh 0 1.4vh', fontSize: 'clamp(28px, 4vw, 56px)' }}>{quiz.title}</h1>
      <div style={{ background: '#fff', padding: '1.6vh', borderRadius: 20 }}>
        <QRCodeSVG value={link} size={420} level="M" style={{ width: 'min(46vh, 46vw)', height: 'min(46vh, 46vw)', display: 'block' }} />
      </div>
      <p style={{ margin: '1.6vh 0 0.4vh', fontSize: 'clamp(18px, 2.2vw, 30px)', opacity: 0.9 }}>{t('Scan the QR, then type the email you registered with.')}</p>
      <p dir="ltr" style={{ margin: 0, fontSize: 'clamp(16px, 1.8vw, 26px)', fontWeight: 700, color: '#e8c063', wordBreak: 'break-all' }}>{link}</p>
      <div className="row" style={{ gap: 10, marginTop: '1.8vh', flexWrap: 'wrap', justifyContent: 'center' }}>
        <button className="btn gold" onClick={fullscreen}><span className="icon">fullscreen</span>{t('Full screen')}</button>
        <button className="btn" style={ghost} onClick={() => navigator.clipboard.writeText(link).catch(() => {})}><span className="icon">content_copy</span>{t('Copy link')}</button>
        <Link className="btn" style={ghost} to={`/admin/events/${id}/quizzes`}>{t('Back to quizzes')}</Link>
      </div>
    </div>
  )
}
