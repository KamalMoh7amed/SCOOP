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

type Filter = 'all' | 'meal' | 'nomeal' | 'took' | 'not'

const clock = (iso?: string) => iso ? new Date(iso.endsWith('Z') ? iso : iso + 'Z').toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit', hour12: false }) : ''

/** The lunch sheet: one readable block per attendee, with filter chips that combine with the search box. */
export default function MealSheet() {
  const t = useT()
  const { id } = useParams()
  const [data, setData] = useState<Data | null>(null)
  const [q, setQ] = useState('')
  const [only, setOnly] = useState<Filter>('all')
  const [err, setErr] = useState('')

  const load = useCallback(async () => {
    try { setData(await api<Data>(`/events/${id}/meals`)) } catch (e) { setErr(errorMessage(e)) }
  }, [id])
  useEffect(() => { load() }, [load])
  useEffect(() => {
    const timer = setInterval(() => { if (document.visibilityState === 'visible') load() }, 5000)
    return () => clearInterval(timer)
  }, [load])

  const all = data?.rows ?? []
  const counts: Record<Filter, number> = {
    all: all.length,
    meal: all.filter(r => r.meal).length,
    nomeal: all.filter(r => !r.meal).length,
    took: all.filter(r => r.taken).length,
    not: all.filter(r => r.meal && !r.taken).length,
  }

  const rows = useMemo(() => {
    const needle = q.trim().toLowerCase()
    return all.filter(r => {
      const passes = only === 'all' ? true
        : only === 'meal' ? r.meal
          : only === 'nomeal' ? !r.meal
            : only === 'took' ? r.taken
              : r.meal && !r.taken
      if (!passes) return false
      return !needle || r.name.toLowerCase().includes(needle) || r.email.toLowerCase().includes(needle) || (r.code || '').toLowerCase().includes(needle)
    })
  }, [all, q, only])

  if (err) return <div className="card"><div className="error">{err}</div></div>
  if (!data) return <p className="muted">{t('Loading…')}</p>

  const Stat = ({ label, value, sub, tone }: { label: string; value: number | string; sub?: string; tone?: string }) => (
    <div className={`statcard ${tone || ''}`}>
      <div className="statnum">{value}</div>
      <div className="statlabel">{label}</div>
      {sub && <div className="muted" style={{ fontSize: 13 }}>{sub}</div>}
    </div>
  )

  const chips: { key: Filter; label: string }[] = [
    { key: 'all', label: t('All') },
    { key: 'meal', label: t('With a meal') },
    { key: 'nomeal', label: t('No meal') },
    { key: 'took', label: t('Took food') },
    { key: 'not', label: t('Did not take food yet') },
  ]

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
          <input dir="auto" placeholder={t('Search by name, email or code')} value={q} onChange={e => setQ(e.target.value)} style={{ flex: 1, minWidth: 180 }} />
        </div>
        <div className="filterchips">
          {chips.map(c => (
            <button key={c.key} className={`filterchip ${only === c.key ? 'on' : ''}`} onClick={() => setOnly(c.key)}>
              {c.label}<b>{counts[c.key]}</b>
            </button>
          ))}
        </div>
        <p className="muted" style={{ margin: '0 0 10px', fontSize: 13 }}>
          {rows.length} {t('shown')}
        </p>

        <div className="peoplelist">
          {rows.map(r => (
            <div className={`person ${r.taken ? 'in' : ''}`} key={r.id}>
              <div className="person-head">
                <strong dir="auto">{r.name}</strong>
                <span className="muted" dir="ltr">{r.email}</span>
              </div>
              <div className="person-meta">
                <span className="chip">{t('Ticket')} {r.ticketType || '—'}</span>
                <span className={`chip ${r.meal ? 'ok' : 'ghost'}`}>{r.meal ? t('With a meal') : t('No meal')}</span>
                {r.taken
                  ? <span className="chip ok">{r.overridden ? t('Override') : t('Took food')} {clock(r.takenAt)} · {r.takenBy}</span>
                  : r.meal ? <span className="chip ghost">{t('No food yet')}</span> : null}
              </div>
            </div>
          ))}
        </div>
        {rows.length === 0 && <p className="muted">{t('No one matches this filter.')}</p>}
      </div>
    </div>
  )
}
