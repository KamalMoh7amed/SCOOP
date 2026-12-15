import { useCallback, useEffect, useMemo, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { useT } from '../i18n'
import { api, download } from '../api'
import { errorMessage } from '../types'

interface Row {
  id: number; name: string; email: string; ticketType: string; meal: boolean
  packageName?: string; code?: string; present: boolean; presentAt?: string; presentBy?: string
  foodTaken: boolean; foodAt?: string; foodBy?: string; foodOverridden?: boolean
  repeatAccepted?: boolean; repeatAt?: string; repeatBy?: string
}
interface Data {
  total: number; present: number; absent: number
  mealTotal: number; mealPresent: number; noMealTotal: number; noMealPresent: number
  foodTotal: number; foodTaken: number; foodNotTaken: number
  repeatsAccepted: number; repeatsRejected: number
  byType: { type: string; total: number; present: number }[]
  rows: Row[]
}

const clock = (iso?: string) => iso ? new Date(iso.endsWith('Z') ? iso : iso + 'Z').toLocaleTimeString('ar-EG', { hour: '2-digit', minute: '2-digit' }) : ''

/** Who actually came: totals by ticket type and by meal, a searchable list, and an export. */
export default function Attendance() {
  const t = useT()
  const { id } = useParams()
  const [data, setData] = useState<Data | null>(null)
  const [q, setQ] = useState('')
  const [err, setErr] = useState('')
  const [only, setOnly] = useState<'all' | 'in' | 'out'>('all')

  const load = useCallback(async () => {
    try { setData(await api<Data>(`/events/${id}/attendance`)) } catch (e) { setErr(errorMessage(e)) }
  }, [id])
  useEffect(() => { load() }, [load])
  // Attendance has to follow the gate live: poll while the page is open and visible.
  useEffect(() => {
    const id = setInterval(() => { if (document.visibilityState === 'visible') load() }, 5000)
    return () => clearInterval(id)
  }, [load])

  const rows = useMemo(() => {
    const all = data?.rows ?? []
    const needle = q.trim().toLowerCase()
    return all.filter(r =>
      (only === 'all' || (only === 'in' ? r.present : !r.present)) &&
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
        <h1 style={{ margin: 0 }}>{t('Attendance')}</h1>
        <span className="row" style={{ gap: 8 }}>
          <Link className="btn ghost" to={`/admin/events/${id}/meals`}>{t('Lunch sheet')}</Link>
          <button className="btn ghost" onClick={load}>{t('Refresh')}</button>
          <button className="btn gold" onClick={() => download(`/events/${id}/attendance.csv`, `attendance-${id}.csv`).catch(e => setErr(errorMessage(e)))}>
            {t('Export')}
          </button>
        </span>
      </div>

      <div className="stats">
        <Stat label={t('Attended')} value={data.present} sub={`${t('of')} ${data.total}`} tone="ok" />
        <Stat label={t('Not yet')} value={data.absent} sub={`${t('of')} ${data.total}`} />
        {data.byType.map(b => <Stat key={b.type} label={`${t('Ticket')} ${b.type}`} value={b.present} sub={`${t('of')} ${b.total}`} />)}
        <Stat label={t('With a meal')} value={data.mealPresent} sub={`${t('of')} ${data.mealTotal}`} />
        <Stat label={t('No meal')} value={data.noMealPresent} sub={`${t('of')} ${data.noMealTotal}`} />
        <Stat label={t('Took food')} value={data.foodTaken} sub={`${t('of')} ${data.foodTotal}`} tone="ok" />
        <Stat label={t('Did not take food yet')} value={data.foodNotTaken} sub={`${t('of')} ${data.foodTotal}`} tone="bad" />
        <Stat label={t('Second scans accepted')} value={data.repeatsAccepted} />
        <Stat label={t('Second scans rejected')} value={data.repeatsRejected} />
      </div>

      <div className="card">
        <div className="row" style={{ gap: 10, marginBottom: 12 }}>
          <input dir="auto" placeholder={t('Search by name, email or code')} value={q} onChange={e => setQ(e.target.value)} style={{ flex: 1 }} />
          <span className="row" style={{ gap: 6 }}>
            <button className={`btn sm ${only === 'all' ? '' : 'ghost'}`} onClick={() => setOnly('all')}>{t('All')}</button>
            <button className={`btn sm ${only === 'in' ? '' : 'ghost'}`} onClick={() => setOnly('in')}>{t('Attended')}</button>
            <button className={`btn sm ${only === 'out' ? '' : 'ghost'}`} onClick={() => setOnly('out')}>{t('Not yet')}</button>
          </span>
        </div>
        <div className="atttable">
          <table>
            <thead>
              <tr>
                <th>{t('Name')}</th><th>{t('Ticket')}</th><th>{t('Meal')}</th><th>{t('Status')}</th><th>{t('Time')}</th><th>{t('By')}</th><th>{t('Food')}</th>
              </tr>
            </thead>
            <tbody>
              {rows.map(r => (
                <tr key={r.id} className={r.present ? 'present' : ''}>
                  <td dir="auto"><strong>{r.name}</strong><div className="muted" dir="ltr" style={{ fontSize: 12 }}>{r.email}</div></td>
                  <td>{r.ticketType || '—'}</td>
                  <td>{r.meal ? t('Yes') : t('No')}</td>
                  <td>
                    {r.present ? <span className="badge Accepted">{t('Attended')}</span> : <span className="badge">{t('Not yet')}</span>}
                    {r.repeatAccepted && <div><span className="badge warn" title={r.repeatBy}>{t('Second scan')} · {clock(r.repeatAt)}</span></div>}
                  </td>
                  <td>{clock(r.presentAt)}</td>
                  <td dir="auto">{r.presentBy || '—'}</td>
                  <td>
                    {r.foodTaken
                      ? <span className="badge Accepted">{clock(r.foodAt)}</span>
                      : <span className="muted">{r.meal ? t('Not yet') : '—'}</span>}
                  </td>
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
