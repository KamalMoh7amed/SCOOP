import { useCallback, useEffect, useMemo, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { useT } from '../i18n'
import { api, download } from '../api'
import { errorMessage } from '../types'

interface Row {
  id: number; name: string; email: string; ticketType: string; meal: boolean; packageName?: string; code?: string
  taken: boolean; takenAt?: string; takenBy?: string; overridden?: boolean
}
interface Data { total: number; withMeal: number; taken: number; notTaken: number; overrides: number; refused: number; noMeal: number; rows: Row[] }

const clock = (iso?: string) => iso ? new Date(iso.endsWith('Z') ? iso : iso + 'Z').toLocaleTimeString('ar-EG', { hour: '2-digit', minute: '2-digit' }) : ''

/** The lunch sheet: every attendee, whether their ticket carries a meal, and whether the food was taken. */
export default function MealSheet() {
  const t = useT()
  const { id } = useParams()
  const [data, setData] = useState<Data | null>(null)
  const [q, setQ] = useState('')
  const [only, setOnly] = useState<'all' | 'took' | 'not'>('all')
  const [err, setErr] = useState('')

  const load = useCallback(async () => {
    try { setData(await api<Data>(`/events/${id}/meals`)) } catch (e) { setErr(errorMessage(e)) }
  }, [id])
  useEffect(() => { load() }, [load])
  useEffect(() => {
    const timer = setInterval(() => { if (document.visibilityState === 'visible') load() }, 5000)
    return () => clearInterval(timer)
  }, [load])

  const rows = useMemo(() => {
    const all = data?.rows ?? []
    const needle = q.trim().toLowerCase()
    return all.filter(r =>
      (only === 'all' || (only === 'took' ? r.taken : !r.taken)) &&
      (!needle || r.name.toLowerCase().includes(needle) || r.email.toLowerCase().includes(needle) || (r.code || '').toLowerCase().includes(needle)))
  }, [data, q, only])

  if (err) return <div className="card"><div className="error">{err}</div></div>
  if (!data) return <p className="muted">{t('Loading…')}</p>

  const Stat = ({ label, value, sub, tone }: { label: string; value: number | string; sub?: string; tone?: string }) => (
    <div className={`statcard ${tone || ''}`}>
      <div className="statnum">{value}</div>
      <div className="statlabel">{label}</div>
      {sub && <div className="muted" style={{ fontSize: 13 }}>{sub}</div>}
    </div>
  )

  return (
    <div>
      <div className="row spread">
        <h1 style={{ margin: 0 }}>{t('Lunch sheet')}</h1>
        <span className="row" style={{ gap: 8 }}>
          <Link className="btn ghost" to={`/admin/events/${id}/attendance`}>{t('Attendance')}</Link>
          <button className="btn ghost" onClick={load}>{t('Refresh')}</button>
          <button className="btn gold" onClick={() => download(`/events/${id}/meals.csv`, `meals-${id}.csv`).catch(e => setErr(errorMessage(e)))}>
            {t('Export')}
          </button>
        </span>
      </div>

      <div className="stats">
        <Stat label={t('Meal tickets')} value={data.withMeal} sub={`${t('of')} ${data.total} ${t('attendees')}`} />
        <Stat label={t('Took food')} value={data.taken} sub={`${t('of')} ${data.withMeal}`} tone="ok" />
        <Stat label={t('Did not take food yet')} value={data.notTaken} sub={`${t('of')} ${data.withMeal}`} tone="bad" />
        <Stat label={t('Overrides')} value={data.overrides} />
        <Stat label={t('Second scans rejected')} value={data.refused} />
        <Stat label={t('No meal on the ticket')} value={data.noMeal} sub={`${t('of')} ${data.total}`} />
      </div>

      <div className="card">
        <div className="row" style={{ gap: 10, marginBottom: 12, flexWrap: 'wrap' }}>
          <input dir="auto" placeholder={t('Search by name, email or code')} value={q} onChange={e => setQ(e.target.value)} style={{ flex: 1 }} />
          <span className="row" style={{ gap: 6 }}>
            <button className={`btn sm ${only === 'all' ? '' : 'ghost'}`} onClick={() => setOnly('all')}>{t('All')}</button>
            <button className={`btn sm ${only === 'took' ? '' : 'ghost'}`} onClick={() => setOnly('took')}>{t('Took food')}</button>
            <button className={`btn sm ${only === 'not' ? '' : 'ghost'}`} onClick={() => setOnly('not')}>{t('Did not take food yet')}</button>
          </span>
        </div>
        <div className="atttable">
          <table>
            <thead>
              <tr>
                <th>{t('Name')}</th><th>{t('Ticket')}</th><th>{t('Meal')}</th><th>{t('Food')}</th><th>{t('Time')}</th><th>{t('By')}</th>
              </tr>
            </thead>
            <tbody>
              {rows.map(r => (
                <tr key={r.id} className={r.taken ? 'present' : ''}>
                  <td dir="auto"><strong>{r.name}</strong><div className="muted" dir="ltr" style={{ fontSize: 12 }}>{r.email}</div></td>
                  <td>{r.ticketType || '—'}</td>
                  <td>{r.meal ? <span className="badge Accepted">{t('Yes')}</span> : <span className="badge">{t('No')}</span>}</td>
                  <td>
                    {r.taken
                      ? <span className="badge Accepted">{r.overridden ? t('Override') : t('Took food')}</span>
                      : <span className="badge Rejected">{t('Not yet')}</span>}
                  </td>
                  <td>{clock(r.takenAt)}</td>
                  <td dir="auto">{r.takenBy || '—'}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        {rows.length === 0 && <p className="muted">{t('No one matches this filter.')}</p>}
      </div>
    </div>
  )
}
