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

const clock = (iso?: string) => iso ? new Date(iso.endsWith('Z') ? iso : iso + 'Z').toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit', hour12: false }) : ''

/** Who actually came: totals, then one readable block per person with everything about them in one place. */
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
    const timer = setInterval(() => { if (document.visibilityState === 'visible') load() }, 5000)
    return () => clearInterval(timer)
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
        <Stat label={t('Attended')} value={data.present} sub={`${t('of')} ${data.total} ${t('accepted attendees')}`} tone="ok" />
        <Stat label={t('Not yet')} value={data.absent} sub={`${t('of')} ${data.total} ${t('accepted attendees')}`} />
        {data.byType.map(b => <Stat key={b.type} label={`${t('Ticket')} ${b.type}`} value={b.present} sub={`${t('of')} ${b.total}`} />)}
        <Stat label={t('Took food')} value={data.foodTaken} sub={`${t('of')} ${data.foodTotal}`} tone="ok" />
        <Stat label={t('Did not take food yet')} value={data.foodNotTaken} sub={`${t('of')} ${data.foodTotal}`} tone="bad" />
        <Stat label={t('Second scans accepted')} value={data.repeatsAccepted} />
        <Stat label={t('Second scans rejected')} value={data.repeatsRejected} />
      </div>

      <div className="card">
        <div className="row" style={{ gap: 10, marginBottom: 12, flexWrap: 'wrap' }}>
          <input dir="auto" placeholder={t('Search by name, email or code')} value={q} onChange={e => setQ(e.target.value)} style={{ flex: 1 }} />
          <span className="row" style={{ gap: 6 }}>
            <button className={`btn sm ${only === 'all' ? '' : 'ghost'}`} onClick={() => setOnly('all')}>{t('All')}</button>
            <button className={`btn sm ${only === 'in' ? '' : 'ghost'}`} onClick={() => setOnly('in')}>{t('Attended')}</button>
            <button className={`btn sm ${only === 'out' ? '' : 'ghost'}`} onClick={() => setOnly('out')}>{t('Not yet')}</button>
          </span>
        </div>

        <div className="peoplelist">
          {rows.map(r => (
            <div className={`person ${r.present ? 'in' : ''}`} key={r.id}>
              <div className="person-head">
                <strong dir="auto">{r.name}</strong>
                <span className="muted" dir="ltr">{r.email}</span>
              </div>
              <div className="person-meta">
                <span className="chip">{t('Ticket')} {r.ticketType || '—'}</span>
                <span className={`chip ${r.meal ? 'ok' : 'ghost'}`}>{r.meal ? t('With a meal') : t('No meal')}</span>
                {r.present
                  ? <span className="chip ok">{t('Attended')} {clock(r.presentAt)} · {r.presentBy}</span>
                  : <span className="chip ghost">{t('Not yet')}</span>}
                {r.foodTaken
                  ? <span className="chip ok">{t('Took food')} {clock(r.foodAt)} · {r.foodBy}</span>
                  : r.meal ? <span className="chip ghost">{t('No food yet')}</span> : null}
                {r.repeatAccepted && <span className="chip warn">{t('Second scan')} {clock(r.repeatAt)} · {r.repeatBy}</span>}
              </div>
            </div>
          ))}
        </div>
        {rows.length === 0 && <p className="muted">{t('No one matches this filter.')}</p>}
      </div>
    </div>
  )
}
