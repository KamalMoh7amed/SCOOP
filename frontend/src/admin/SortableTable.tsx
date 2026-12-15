import { useMemo, useState, type ReactNode } from 'react'

export interface Column<T> {
  key: string
  label: string
  /** Sort value: numbers sort numerically, strings alphabetically. */
  value: (row: T) => string | number
  render?: (row: T) => ReactNode
  /** Keep this column visible while the table scrolls sideways on a phone. */
  sticky?: boolean
  wrap?: boolean
}

/** A plain table with clickable headers for sorting; it scrolls sideways instead of squashing on a phone. */
export default function SortableTable<T>({ rows, columns, rowKey, initialSort, rowClass }: {
  rows: T[]
  columns: Column<T>[]
  rowKey: (row: T) => string | number
  initialSort?: { key: string; dir: 'asc' | 'desc' }
  rowClass?: (row: T) => string
}) {
  const [sort, setSort] = useState<{ key: string; dir: 'asc' | 'desc' }>(initialSort ?? { key: columns[0].key, dir: 'asc' })

  const sorted = useMemo(() => {
    const col = columns.find(c => c.key === sort.key)
    if (!col) return rows
    const copy = [...rows]
    copy.sort((a, b) => {
      const av = col.value(a)
      const bv = col.value(b)
      const cmp = typeof av === 'number' && typeof bv === 'number'
        ? av - bv
        : String(av).localeCompare(String(bv), 'ar', { numeric: true })
      return sort.dir === 'asc' ? cmp : -cmp
    })
    return copy
  }, [rows, columns, sort])

  const toggle = (key: string) => setSort(s => s.key === key ? { key, dir: s.dir === 'asc' ? 'desc' : 'asc' } : { key, dir: 'asc' })

  return (
    <div className="tablewrap">
      <table className="datatable">
        <thead>
          <tr>
            {columns.map(c => (
              <th key={c.key} className={c.sticky ? 'sticky' : ''} aria-sort={sort.key === c.key ? (sort.dir === 'asc' ? 'ascending' : 'descending') : 'none'}>
                <button type="button" onClick={() => toggle(c.key)}>
                  {c.label}
                  <span className="sortmark">{sort.key === c.key ? (sort.dir === 'asc' ? '▲' : '▼') : ''}</span>
                </button>
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {sorted.map(row => (
            <tr key={rowKey(row)} className={rowClass ? rowClass(row) : ''}>
              {columns.map(c => (
                <td key={c.key} className={`${c.sticky ? 'sticky name' : ''} ${c.wrap ? 'wrap' : ''}`}>
                  {c.render ? c.render(row) : String(c.value(row))}
                </td>
              ))}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}
