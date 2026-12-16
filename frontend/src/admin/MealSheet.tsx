import { useCallback, useEffect, useMemo, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { useT } from '../i18n'
import { api } from '../api'
import { downloadCsv } from '../csv'
import { errorMessage } from '../types'
import SortableTable, { type Column } from './SortableTable'

interface Row {
  id: number; name: string; email: string; ticketType: string; meal: boolean; packageName?: string; code?: string
  taken: boolean; takenAt?: string; takenBy?: string; overridden?: boolean
  present?: boolean; presentAt?: string
}
interface Data { total: number; withMeal: number; attendedWithMeal: number; taken: number; notTaken: number; overrides: number; refused: number; noMeal: number; rows: Row[] }

type Filter = 'all' | 'meal' | 'nomeal' | 'took' | 'not' | 'inmeal'

const clock = (iso?: string) => iso ? new Date(iso.endsWith('Z') ? iso : iso + 'Z').toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit', hour12: false }) : ''
const stamp = (iso?: string) => iso ? new Date(iso.endsWith('Z') ? iso : iso + 'Z').getTime() : 0

/** The lunch sheet: a real sortable table, with filter chips and a search box. */
export default function MealSheet() {
  const t = useT()
  const { id } = useParams()
  const [data, setData] = useState<Data | null>(null)
  const [q, setQ] = useState('')
  const [only, setOnly] = useState<Filter>('all')
  const [exportKind, setExportKind] = useState<Filter>('all')
  const [err, setErr] = useState('')
  const [note, setNote] = useState('')
  const [busy, setBusy] = useState(false)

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
    inmeal: all.filter(r => r.meal && r.present).length,
  }

  const rows = useMemo(() => {
    const needle = q.trim().toLowerCase()
    return all.filter(r => {
      const passes = only === 'all' ? true
        : only === 'meal' ? r.meal
          : only === 'nomeal' ? !r.meal
            : only === 'took' ? r.taken
              : only === 'inmeal' ? r.meal && r.present
                : r.meal && !r.taken
      if (!passes) return false
      return !needle || r.name.toLowerCase().includes(needle) || r.email.toLowerCase().includes(needle) || (r.code || '').toLowerCase().includes(needle)
    })
  }, [all, q, only])

  function exportCsv() {
    const pick: Record<Filter, (r: Row) => boolean> = {
      all: () => true,
      meal: r => r.meal,
      nomeal: r => !r.meal,
      took: r => r.taken,
      inmeal: r => r.meal && !!r.present,
      not: r => r.meal && !r.taken,
    }
    const list = all.filter(pick[exportKind])
    downloadCsv(
      `lunch-${exportKind}-${new Date().toISOString().slice(0, 10)}.csv`,
      [t('Name'), t('Email'), t('Ticket'), t('Meal'), t('Food at'), t('Food by'), t('Status'), 'Code'],
      list.map(r => [
        r.name, r.email, r.ticketType || '', r.meal ? 'Yes' : 'No',
        r.taken ? new Date(r.takenAt || '').toISOString() : '', r.takenBy || '',
        r.taken ? (r.overridden ? 'Override' : 'Took food') : 'Not yet', r.code || '',
      ]),
    )
  }

  // One tap when the lunch queue was scanned in gate mode: records the meal for everyone who entered and has a meal.
  async function recordAttended() {
    const expected = Math.max(0, data!.attendedWithMeal - data!.taken)
    if (!window.confirm(`${t('Record the meal for')} ${expected} ${t('people who attended and have a meal?')}`)) return
    setBusy(true); setErr(''); setNote('')
    try {
      const r = await api<{ recorded: number }>(`/events/${id}/meals/record-attended`, { method: 'POST' })
      setNote(`${t('Meals recorded')}: ${r.recorded}`)
      await load()
    } catch (e) { setErr(errorMessage(e)) } finally { setBusy(false) }
  }

  const columns: Column<Row>[] = [
    { key: 'name', label: t('Name'), value: r => r.name, sticky: true },
    { key: 'email', label: t('Email'), value: r => r.email },
    { key: 'ticket', label: t('Ticket'), value: r => r.ticketType || '' },
    { key: 'meal', label: t('Meal'), value: r => r.meal ? 1 : 0, render: r => r.meal ? <span className="badge Accepted">{t('Yes')}</span> : <span className="badge">{t('No')}</span> },
    { key: 'food', label: t('Food at'), value: r => stamp(r.takenAt), render: r => r.taken ? clock(r.takenAt) : <span className="muted">—</span> },
    { key: 'foodBy', label: t('Food by'), value: r => r.takenBy || '' },
    {
      key: 'status', label: t('Status'), value: r => r.overridden ? 2 : r.taken ? 1 : 0,
      render: r => r.taken
        ? <span className={`badge ${r.overridden ? 'warn' : 'Accepted'}`}>{r.overridden ? t('Override') : t('Took food')}</span>
        : <span className="badge">{t('Not yet')}</span>,
    },
  ]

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
    { key: 'inmeal', label: t('Attended + meal') },
    { key: 'nomeal', label: t('No meal') },
    { key: 'took', label: t('Took food') },
    { key: 'not', label: t('Did not take food yet') },
  ]

  return (
    <div>
      <div className="row spread">
        <h1 style={{ margin: 0 }}>{t('Lunch sheet')}</h1>
        <span className="row" style={{ gap: 8, flexWrap: 'nowrap' }}>
          <Link className="btn ghost" to={`/admin/events/${id}/attendance`}>{t('Attendance')}</Link>
          <button className="btn ghost" onClick={load}>{t('Refresh')}</button>
          <select value={exportKind} onChange={e => setExportKind(e.target.value as Filter)} aria-label={t('Export')} style={{ maxWidth: 200 }}>
            <option value="all">{t('Export')}: {t('All')}</option>
            <option value="meal">{t('With a meal')}</option>
            <option value="inmeal">{t('Attended + meal')}</option>
            <option value="nomeal">{t('No meal')}</option>
            <option value="took">{t('Took food')}</option>
            <option value="not">{t('Did not take food')}</option>
          </select>
          <button className="btn gold" onClick={exportCsv}>{t('Export')}</button>
          <button className="btn" disabled={busy} onClick={recordAttended}>{busy ? t('Saving…') : t('Record meals for attendees')}</button>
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
        <p className="muted" style={{ margin: '0 0 10px', fontSize: 13 }}>{rows.length} {t('shown')}</p>
        {note && <p className="ok-msg">{note}</p>}

        <SortableTable rows={rows} columns={columns} rowKey={r => r.id} rowClass={r => r.taken ? 'in' : ''} />
        {rows.length === 0 && <p className="muted">{t('No one matches this filter.')}</p>}
      </div>
    </div>
  )
}
