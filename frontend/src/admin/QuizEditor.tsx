import { useT } from '../i18n'
import { useEffect, useState } from 'react'
import { useNavigate, useParams } from 'react-router-dom'
import { api } from '../api'
import { errorMessage, type QuizDraft, type QuizQuestionDraft } from '../types'

const blankQ = (): QuizQuestionDraft => ({ text: '', options: ['', ''], correctIndex: 0, seconds: 30 })

export default function QuizEditor() {
  const t = useT()
  const { id } = useParams(); const nav = useNavigate()
  const [title, setTitle] = useState('Quiz'); const [qs, setQs] = useState<QuizQuestionDraft[]>([blankQ()]); const [err, setErr] = useState('')
  useEffect(() => { api<QuizDraft | null>(`/events/${id}/quiz/admin`).then(q => { if (q) { setTitle(q.title); setQs(q.questions) } }) }, [id])
  const upd = (i: number, patch: Partial<QuizQuestionDraft>) => setQs(qs.map((q, j) => j === i ? { ...q, ...patch } : q))
  const save = async () => { setErr(''); try { await api(`/events/${id}/quiz`, { method: 'PUT', body: { title, questions: qs } }); nav('/admin') } catch (e) { setErr(errorMessage(e)) } }
  return (
    <>
      <h1>{t('Quiz')}</h1>
      <div className="card"><label>{t('Title')}</label><input value={title} onChange={e => setTitle(e.target.value)} /></div>
      {qs.map((q, i) => (
        <div className="card" key={i}>
          <div className="row spread"><h2>{t('Question')} {i + 1}</h2><button className="btn bad sm" onClick={() => setQs(qs.filter((_, j) => j !== i))}><span className="icon">delete</span></button></div>
          <input placeholder={t('Question text')} value={q.text} onChange={e => upd(i, { text: e.target.value })} />
          {q.options.map((o, k) => (
            <div className="row" key={k} style={{ marginTop: 8 }}>
              <input type="radio" style={{ width: 'auto' }} checked={q.correctIndex === k} onChange={() => upd(i, { correctIndex: k })} title="Correct answer" />
              <input style={{ flex: 1 }} placeholder={`${t('Option')} ${k + 1}`} value={o} onChange={e => upd(i, { options: q.options.map((x, m) => m === k ? e.target.value : x) })} />
            </div>
          ))}
          <div className="row" style={{ marginTop: 8 }}>
            <button className="btn ghost sm" onClick={() => upd(i, { options: [...q.options, ''] })}><span className="icon">add</span>Option</button>
            <label style={{ margin: 0 }}>{t('Seconds')}</label><input type="number" min={5} style={{ width: 90 }} value={q.seconds} onChange={e => upd(i, { seconds: +e.target.value })} />
          </div>
        </div>
      ))}
      {err && <div className="error">{err}</div>}
      <div className="row"><button className="btn ghost" onClick={() => setQs([...qs, blankQ()])}><span className="icon">add</span>{t('Question')}</button><button className="btn" onClick={save}><span className="icon">save</span>{t('Save quiz')}</button></div>
    </>
  )
}
