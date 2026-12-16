import { useCallback, useEffect, useMemo, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { useT } from '../i18n'
import { api } from '../api'
import { downloadCsv } from '../csv'
import { errorMessage } from '../types'
import SortableTable, { type Column } from './SortableTable'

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

type Filter = 'all' | 'in' | 'out' | 'meal' | 'nomeal' | 'inmeal'

const clock = (iso?: string) => iso ? new Date(iso.endsWith('Z') ? iso : iso + 'Z').toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit', hour12: false }) : ''
const stamp = (iso?: string) => iso ? new Date(iso.endsWith('Z') ? iso : iso + 'Z').getTime() : 0

/** Who actually came, as a real sortable table with filter chips and a search box. */
export default function Attendance() {
  const t = useT()
  const { id } = useParams()
  const [data, setData] = useState<Data | null>(null)
  const [q, setQ] = useState('')
  const [only, setOnly] = useState<Filter>('all')
  const [exportKind, setExportKind] = useState<'all' | 'in' | 'out' | 'food' | 'nofood' | 'inmeal'>('all')
  const [err, setErr] = useState('')

  const load = useCallback(async () => {
    try { setData(await api<Data>(`/events/${id}/attendance`)) } catch (e) { setErr(errorMessage(e)) }
  }, [id])
  useEffect(() => { load() }, [load])
  useEffect(() => {
    const timer = setInterval(() => { if (document.visibilityState === 'visible') load() }, 5000)
    return () => clearInterval(timer)
  }, [load])

  const all = data?.rows ?? []
  const counts: Record<Filter, number> = {
    all: all.length,
    in: all.filter(r => r.present).length,
    out: all.filter(r => !r.present).length,
    meal: all.filter(r => r.meal).length,
    nomeal: all.filter(r => !r.meal).length,
    inmeal: all.filter(r => r.present && r.meal).length,
  }

  const rows = useMemo(() => {
    const needle = q.trim().toLowerCase()
    return all.filter(r => {
      const passes = only === 'all' ? true
        : only === 'in' ? r.present
          : only === 'out' ? !r.present
            : only === 'meal' ? r.meal
              : only === 'inmeal' ? r.present && r.meal
                : !r.meal
      if (!passes) return false
      return !needle || r.name.toLowerCase().includes(needle) || r.email.toLowerCase().includes(needle) || (r.code || '').toLowerCase().includes(needle)
    })
  }, [all, q, only])

  function exportCsv() {
    const pick: Record<typeof exportKind, (r: Row) => boolean> = {
      all: () => true,
      in: r => r.present,
      out: r => !r.present,
      inmeal: r => r.present && r.meal,
      food: r => r.foodTaken,
      nofood: r => r.meal && !r.foodTaken,
    }
    const list = all.filter(pick[exportKind])
    downloadCsv(
      `attendance-${exportKind}-${new Date().toISOString().slice(0, 10)}.csv`,
      [t('Name'), t('Email'), t('Ticket'), t('Meal'), t('Attended at'), t('Gate by'), t('Food at'), t('Food by'), t('Second scan'), 'Code'],
      list.map(r => [
        r.name, r.email, r.ticketType || '', r.meal ? 'Yes' : 'No',
        r.present ? new Date(r.presentAt || '').toISOString() : '', r.presentBy || '',
        r.foodTaken ? new Date(r.foodAt || '').toISOString() : '', r.foodBy || '',
        r.repeatAccepted ? new Date(r.repeatAt || '').toISOString() : '', r.code || '',
      ]),
    )
  }

  const columns: Column<Row>[] = [
    { key: 'name', label: t('Name'), value: r => r.name, sticky: true },
    { key: 'email', label: t('Email'), value: r => r.email },
    { key: 'ticket', label: t('Ticket'), value: r => r.ticketType || '' },
    { key: 'meal', label: t('Meal'), value: r => r.meal ? 1 : 0, render: r => r.meal ? <span className="badge Accepted">{t('Yes')}</span> : <span className="badge">{t('No')}</span> },
    { key: 'present', label: t('Attended at'), value: r => r.present ? 1 : 0, render: r => r.present ? clock(r.presentAt) : <span className="muted">—</span> },
    { key: 'gateBy', label: t('Gate by'), value: r => r.presentBy || '' },
    { key: 'food', label: t('Food at'), value: r => stamp(r.foodAt), render: r => r.foodTaken ? clock(r.foodAt) : <span className="muted">—</span> },
    { key: 'foodBy', label: t('Food by'), value: r => r.foodBy || '' },
    {
      key: 'repeat', label: t('Second scan'), value: r => r.repeatAccepted ? stamp(r.repeatAt) : 0,
      render: r => r.repeatAccepted ? <span className="badge warn">{clock(r.repeatAt)} · {r.repeatBy}</span> : <span className="muted">—</span>,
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
    { key: 'in', label: t('Attended') },
    { key: 'out', label: t('Not yet') },
    { key: 'meal', label: t('With a meal') },
    { key: 'inmeal', label: t('Attended + meal') },
    { key: 'nomeal', label: t('No meal') },
  ]

  return (
    <div>
      <div className="row spread">
        <h1 style={{ margin: 0 }}>{t('Attendance')}</h1>
        <span className="row" style={{ gap: 8, flexWrap: 'nowrap' }}>
          <Link className="btn ghost" to={`/admin/events/${id}/meals`}>{t('Lunch sheet')}</Link>
          <button className="btn ghost" onClick={load}>{t('Refresh')}</button>
          <select value={exportKind} onChange={e => setExportKind(e.target.value as typeof exportKind)} aria-label={t('Export')} style={{ maxWidth: 200 }}>
            <option value="all">{t('Export')}: {t('All')}</option>
            <option value="in">{t('Attended')}</option>
            <option value="out">{t('Not attended')}</option>
            <option value="inmeal">{t('Attended + meal')}</option>
            <option value="food">{t('Took food')}</option>
            <option value="nofood">{t('Did not take food')}</option>
          </select>
          <button className="btn gold" onClick={exportCsv}>{t('Export')}</button>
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

        <SortableTable rows={rows} columns={columns} rowKey={r => r.id} rowClass={r => r.present ? 'in' : ''} />
        {rows.length === 0 && <p className="muted">{t('No one matches this filter.')}</p>}
      </div>
    </div>
  )
}
