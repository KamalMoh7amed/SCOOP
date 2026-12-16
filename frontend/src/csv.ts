/** Builds a CSV in the browser and downloads it. Excel opens it directly (BOM + CRLF). */
export function downloadCsv(filename: string, headers: string[], rows: (string | number | null | undefined)[][]) {
  const cell = (v: string | number | null | undefined) => {
    const text = v === null || v === undefined ? '' : String(v)
    return '"' + text.replace(/"/g, '""') + '"'
  }
  const body = [headers.map(cell).join(','), ...rows.map(r => r.map(cell).join(','))].join('\r\n')
  const blob = new Blob(['\uFEFF' + body], { type: 'text/csv;charset=utf-8' })
  const url = URL.createObjectURL(blob)
  const a = document.createElement('a')
  a.href = url
  a.download = filename
  a.click()
  setTimeout(() => URL.revokeObjectURL(url), 1000)
}
