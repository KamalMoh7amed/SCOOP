import { useT } from '../i18n'
import { useEffect, useState } from 'react'
import { useNavigate, useParams } from 'react-router-dom'
import { api, getApiBase } from '../api'
import { errorMessage, type AdminQuiz, type QuizQuestionDraft } from '../types'

const blankQ = (): QuizQuestionDraft => ({ text: '', options: ['', ''], correctIndex: 0, seconds: 30 })

export default function QuizEditor() {
  const t = useT()
  const { id, qid } = useParams(); const nav = useNavigate()
  const [title, setTitle] = useState(''); const [qs, setQs] = useState<QuizQuestionDraft[]>([blankQ()]); const [err, setErr] = useState('')
  const [files, setFiles] = useState<Record<number, File>>({})
  useEffect(() => { if (qid !== 'new') api<AdminQuiz[]>(`/events/${id}/quizzes`).then(l => { const q = l.find(x => x.id === Number(qid)); if (q) { setTitle(q.title); setQs(q.questions) } }) }, [id, qid])
  const upd = (i: number, patch: Partial<QuizQuestionDraft>) => setQs(qs.map((q, j) => j === i ? { ...q, ...patch } : q))
  const save = async () => {
    setErr('')
    try {
      const r = qid === 'new'
        ? await api<{ id: number }>(`/events/${id}/quizzes`, { body: { title, questions: qs } })
        : await api<{ id: number }>(`/quizzes/${qid}`, { method: 'PUT', body: { title, questions: qs } })
      const pending = Object.keys(files)
      if (pending.length) {
        const list = await api<AdminQuiz[]>(`/events/${id}/quizzes`)
        const quiz = list.find(q => q.id === r.id)
        for (const k of pending) {
          const q = quiz?.questions[Number(k)]
          if (!q?.id) continue
          const fd = new FormData(); fd.append('file', files[Number(k)])
          await api(`/questions/${q.id}/image`, { form: fd })
        }
      }
      nav(`/admin/events/${id}/quizzes`)
    } catch (e) {
      const m = errorMessage(e)
      setErr(/attempts/i.test(m) ? t('This quiz already has attempts, so its questions cannot be changed. Create a new quiz with the same questions, or clear the attempts.') : m)
    }
  }
  return (
    <>
      <h1>{t('Quiz')}</h1>
      <div className="card"><label>{t('Quiz title (topic or section)')}</label><input dir="auto" value={title} onChange={e => setTitle(e.target.value)} /></div>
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
            <label className="btn ghost sm" style={{ margin: 0 }}>
              <span className="icon">image</span>{q.imageUrl || files[i] ? t('Change image') : t('Add image')}
              <input type="file" accept="image/png,image/jpeg,image/webp" hidden onChange={e => { const f = e.target.files?.[0]; if (f) setFiles({ ...files, [i]: f }); e.target.value = '' }} />
            </label>
            {(q.imageUrl || files[i]) && (
              <>
                <img className="thumb" src={files[i] ? URL.createObjectURL(files[i]) : `${getApiBase()}${q.imageUrl}`} alt="" />
                <button type="button" className="btn bad sm" title={t('Remove')} onClick={() => { const nf = { ...files }; delete nf[i]; setFiles(nf); upd(i, { imageUrl: null }) }}><span className="icon">delete</span></button>
              </>
            )}
          </div>
          <div className="row" style={{ marginTop: 8 }}>
            <button className="btn ghost sm" onClick={() => upd(i, { options: [...q.options, ''] })}><span className="icon">add</span>{t('Option')}</button>
            <label style={{ margin: 0 }}>{t('Seconds')}</label><input type="number" min={5} style={{ width: 90 }} value={q.seconds} onChange={e => upd(i, { seconds: +e.target.value })} />
          </div>
        </div>
      ))}
      {err && <div className="error">{err}</div>}
      <div className="row"><button className="btn ghost" onClick={() => setQs([...qs, blankQ()])}><span className="icon">add</span>{t('Question')}</button><button className="btn" onClick={save}><span className="icon">save</span>{t('Save quiz')}</button></div>
    </>
  )
}
