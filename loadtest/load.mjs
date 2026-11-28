// Usage: node load.mjs [baseUrl] [concurrency] ; needs an open event id 1 with no required custom fields
const base = process.argv[2] ?? 'http://localhost:5000'
const n = +(process.argv[3] ?? 500)
const run = Date.now()
const one = async (i) => {
  const t = performance.now()
  const f = new FormData(); f.set('name', `U${i}`); f.set('email', `u${i}-${run}@load.test`)
  const r = await fetch(`${base}/api/events/1/register`, { method: 'POST', body: f })
  return { ok: r.ok, ms: performance.now() - t, status: r.status }
}
const reads = async () => { const t = performance.now(); const r = await fetch(`${base}/api/events`); return { ok: r.ok, ms: performance.now() - t, status: r.status } }
const res = await Promise.all(Array.from({ length: n }, (_, i) => (i % 2 ? one(i) : reads())))
const ms = res.map(r => r.ms).sort((a, b) => a - b)
console.log({ total: n, ok: res.filter(r => r.ok).length, p50: ms[n >> 1] | 0, p95: ms[(n * .95) | 0] | 0, max: ms.at(-1) | 0 })
