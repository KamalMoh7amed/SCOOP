import { useCallback, useEffect, useRef, useState } from 'react'
import { Html5Qrcode } from 'html5-qrcode'
import { useT } from '../i18n'
import { api, getAuth } from '../api'
import { errorMessage } from '../types'

interface ScanResult {
  result: 'Ok' | 'Duplicate' | 'Forged' | 'NotFound' | 'NotAccepted' | 'WrongEvent'
  code?: string
  name?: string
  status?: string
  ticketType?: string
  meal?: boolean
  packageName?: string
  eventName?: string
  scannedAt?: string
  scannedBy?: string
  firstScannedAt?: string
  firstScannedBy?: string
}

interface GateEvent { id: number; name: string; startsAt?: string }

const clock = (iso?: string) => {
  if (!iso) return ''
  const d = new Date(iso.endsWith('Z') ? iso : iso + 'Z')
  return d.toLocaleTimeString('ar-EG', { hour: '2-digit', minute: '2-digit' })
}

/** Gate scanner: the camera opens by itself, the verdict shows for a moment, then the gate is ready again. */
export default function Scan() {
  const t = useT()
  const auth = getAuth()
  const [result, setResult] = useState<ScanResult | null>(null)
  const [busy, setBusy] = useState(false)
  const [err, setErr] = useState('')
  const [manual, setManual] = useState('')
  const [camera, setCamera] = useState(false)
  const [starting, setStarting] = useState(true)
  const [camErr, setCamErr] = useState('')
  const [torch, setTorch] = useState(false)
  const [events, setEvents] = useState<GateEvent[]>([])
  const [eventId, setEventId] = useState<number | ''>('')
  const [recent, setRecent] = useState<{ code: string; name?: string; result: string; at: string }[]>([])
  const [stats, setStats] = useState<{ validated: number; rejected: number }>({ validated: 0, rejected: 0 })
  const instRef = useRef<Html5Qrcode | null>(null)
  const fileRef = useRef<HTMLInputElement | null>(null)
  const lockRef = useRef(false)
  const autoRef = useRef(false)

  // Which event this gate is working: the picker lists events that have accepted attendees.
  useEffect(() => {
    api<GateEvent[]>('/scan/events')
      .then(list => {
        setEvents(list)
        if (list.length) setEventId(list[0].id)
      })
      .catch(() => { /* the scanner still works without a picker */ })
  }, [])

  const loadStats = useCallback(async () => {
    if (eventId === '') return
    try { setStats(await api<{ validated: number; rejected: number }>(`/scan/stats?eventId=${eventId}`)) } catch { /* keep the last numbers */ }
  }, [eventId])

  useEffect(() => { loadStats() }, [loadStats])
  useEffect(() => {
    const id = setInterval(() => { if (document.visibilityState === 'visible') loadStats() }, 5000)
    return () => clearInterval(id)
  }, [loadStats])

  async function send(payload: string) {
    if (lockRef.current) return
    const text = payload.trim()
    if (!text) return
    lockRef.current = true
    setBusy(true); setErr('')
    try {
      const r = await api<ScanResult>('/scan', { body: { payload: text, eventId: eventId === '' ? null : eventId } })
      setResult(r)
      setRecent(prev => [{ code: r.code || text, name: r.name, result: r.result, at: new Date().toISOString() }, ...prev].slice(0, 20))
      if (navigator.vibrate) navigator.vibrate(r.result === 'Ok' ? 80 : [60, 60, 60])
      loadStats().catch(() => {})
    } catch (e) {
      setErr(errorMessage(e))
    } finally {
      setBusy(false)
      setTimeout(() => { lockRef.current = false }, 900)
    }
  }

  async function startCamera() {
    setErr('')
    setCamErr('')
    setStarting(true)
    if (instRef.current) return
    try {
      const inst = new Html5Qrcode('qr-reader')
      instRef.current = inst
      await inst.start({ facingMode: 'environment' }, { fps: 10, qrbox: { width: 240, height: 240 } },
        decoded => { send(decoded).catch(() => {}) }, () => {})
      setCamera(true)
      setStarting(false)
    } catch {
      instRef.current = null
      setCamErr(t('Camera permission is off. Allow the camera, or read a photo of the ticket below.'))
      setCamera(false)
      setStarting(false)
    }
  }

  // Fallback for a camera that will not focus: read the QR out of a photo of the ticket.
  async function fromFile(file: File) {
    setErr('')
    try {
      const inst = new Html5Qrcode('qr-file')
      const text = await inst.scanFile(file, false)
      await inst.clear()
      await send(text)
    } catch {
      setErr(t('No QR found in this image. Try a sharper photo or type the code.'))
    }
  }

  async function toggleTorch() {
    const inst = instRef.current
    if (!inst) return
    try {
      const next = !torch
      await inst.applyVideoConstraints({ advanced: [{ torch: next } as never] } as MediaTrackConstraints)
      setTorch(next)
    } catch {
      setErr(t('This device has no flash for the camera.'))
    }
  }

  async function stopCamera() {
    const inst = instRef.current
    instRef.current = null
    setCamera(false)
    setTorch(false)
    try { if (inst) { await inst.stop(); inst.clear() } } catch { /* already stopped */ }
  }

  useEffect(() => () => { stopCamera() }, []) // eslint-disable-line react-hooks/exhaustive-deps

  // The gate is a one-job page: the camera opens by itself, no button to press.
  useEffect(() => {
    if (autoRef.current) return
    autoRef.current = true
    startCamera()
  }, []) // eslint-disable-line react-hooks/exhaustive-deps

  // Show the verdict for a moment, then clear it and get ready for the next ticket by itself.
  useEffect(() => {
    if (!result) return
    const id = setTimeout(() => {
      setResult(null)
      setManual('')
      if (fileRef.current) fileRef.current.value = ''
      const box = document.getElementById('mcode') as HTMLInputElement | null
      if (box && !camera) box.focus()
    }, 2400)
    return () => clearTimeout(id)
  }, [result, camera])

  const validated = stats.validated
  const rejected = stats.rejected
  const tone = !result ? '' : result.result === 'Ok' ? 'ok' : result.result === 'Duplicate' ? 'warn' : 'bad'

  return (
    <div className="scanpage">
      <div className="scanbar">
        <div className="row" style={{ gap: 10, flexWrap: 'wrap' }}>
          <h1 style={{ margin: 0 }}>{t('Gate scanner')}</h1>
          <span className="muted">{auth?.name || auth?.email}</span>
        </div>
        <div className="row" style={{ gap: 10, flexWrap: 'wrap' }}>
          <span className="gatecount ok"><b>{validated}</b> {t('Validated')}</span>
          <span className="gatecount bad"><b>{rejected}</b> {t('Rejected')}</span>
          <select value={eventId} onChange={e => setEventId(e.target.value === '' ? '' : Number(e.target.value))}
            aria-label={t('Event')} style={{ maxWidth: 240 }}>
            {events.length === 0 && <option value="">{t('No active events')}</option>}
            {events.map(ev => <option key={ev.id} value={ev.id}>{ev.name}</option>)}
          </select>
        </div>
      </div>

      <div className="scangrid">
        <section className="card">
          <h2 style={{ marginTop: 0 }}>{t('Scan QR Code')}</h2>
          <p className="muted" style={{ marginTop: 0 }}>{t('Point the camera at the ticket QR to verify')}</p>

          <div className="viewport">
            <div id="qr-reader" />
            {!camera && <div className="viewportwait">{starting ? t('Starting the camera…') : camErr}</div>}
          </div>

          <div className="row" style={{ justifyContent: 'center', gap: 10, marginTop: 12 }}>
            <button className="round" title={t('Read a photo of the ticket')} aria-label={t('Read a photo of the ticket')}
              onClick={() => fileRef.current?.click()}>{t('Photo')}</button>
            {camera
              ? <button className="btn ghost sm" onClick={stopCamera}>{t('Stop scanner')}</button>
              : <button className="btn gold sm" onClick={startCamera}>{t('Start scanner')}</button>}
            <button className={`round ${torch ? 'on' : ''}`} title={t('Flash')} aria-label={t('Flash')} onClick={toggleTorch}>{t('Flash')}</button>
          </div>
          <input ref={fileRef} type="file" accept="image/*" style={{ display: 'none' }}
            onChange={e => { const f = e.target.files?.[0]; if (f) fromFile(f); e.target.value = '' }} />
          <div id="qr-file" style={{ display: 'none' }} />

          <label htmlFor="mcode" style={{ marginTop: 14 }}>{t('Or enter the ticket code manually')}</label>
          <div className="row">
            <input id="mcode" dir="ltr" value={manual} onChange={e => setManual(e.target.value)} placeholder="XXXXXXXXXXXX"
              onKeyDown={e => { if (e.key === 'Enter') { send(manual); setManual('') } }} style={{ flex: 1 }} />
            <button className="btn gold" disabled={busy || !manual.trim()} onClick={() => { send(manual); setManual('') }}>{t('Verify')}</button>
          </div>
          {err && <div className="error" style={{ marginTop: 10 }}>{err}</div>}
        </section>

        <section className="card">
          <h2 style={{ marginTop: 0 }}>{t('Scan Results')}</h2>

          {!result && <p className="muted">{t('Awaiting QR scan or manual entry verification.')}</p>}

          {result && (
            <div className={`scanresult ${tone}`}>
              <div className="scanhead">
                {result.result === 'Ok' && <>{'✓'} {t('Valid ticket')}</>}
                {result.result === 'Duplicate' && <>{'!'} {t('Already scanned')}</>}
                {result.result === 'Forged' && <>{'✕'} {t('Not a real ticket')}</>}
                {result.result === 'NotFound' && <>{'?'} {t('This code is not registered')}</>}
                {result.result === 'NotAccepted' && <>{'…'} {t('Not accepted yet')}</>}
                {result.result === 'WrongEvent' && <>{'✕'} {t('This ticket is for another event')}</>}
              </div>
              {result.name && <div className="scanname" dir="auto">{result.name}</div>}
              <div className="scanfacts">
                {result.ticketType && <span className="chip">{t('Ticket')} {result.ticketType}</span>}
                {result.ticketType && <span className={`chip ${result.meal ? 'ok' : 'ghost'}`}>{result.meal ? t('With a meal') : t('No meal')}</span>}
                {result.packageName && <span className="chip ghost" dir="auto">{result.packageName}</span>}
                {result.code && <span className="chip ghost" dir="ltr">{result.code}</span>}
              </div>
              {result.result === 'Duplicate' && (
                <p className="muted" style={{ margin: '8px 0 0' }}>
                  {t('First scan')}: {clock(result.firstScannedAt)} · {result.firstScannedBy}
                </p>
              )}
              {result.result === 'Ok' && (
                <p className="muted" style={{ margin: '8px 0 0' }}>{clock(result.scannedAt)} · {result.scannedBy}</p>
              )}
              {result.result === 'WrongEvent' && result.eventName && (
                <p className="muted" style={{ margin: '8px 0 0' }} dir="auto">{result.eventName}</p>
              )}
            </div>
          )}

          <h3 style={{ marginBottom: 6 }}>{t('Recent Scans')}</h3>
          {recent.length === 0
            ? <p className="muted" style={{ marginTop: 0 }}>{t('No scans on this device yet.')}</p>
            : recent.map((r, i) => (
              <div className="row spread" key={i} style={{ padding: '6px 0', borderTop: i ? '1px solid var(--line)' : 'none' }}>
                <span dir="ltr" className="muted">{r.code}</span>
                <span dir="auto">{r.name || '—'}</span>
                <span className={`badge ${r.result === 'Ok' ? 'Accepted' : 'Rejected'}`}>{r.result}</span>
                <span className="muted">{clock(r.at)}</span>
              </div>
            ))}
        </section>
      </div>
    </div>
  )
}
