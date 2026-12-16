import { useCallback, useEffect, useRef, useState } from 'react'
import { Html5Qrcode } from 'html5-qrcode'
import { useT } from '../i18n'
import { api, getAuth } from '../api'
import { errorMessage } from '../types'

type Mode = 'gate' | 'meal'

interface ScanResult {
  result: 'Ok' | 'Duplicate' | 'Forged' | 'NotFound' | 'NotAccepted' | 'WrongEvent' | 'NoMeal'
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
  mealAt?: string
  mealBy?: string
  firstMealAt?: string
  firstMealBy?: string
  overridden?: boolean
  decidedAt?: string
  decidedBy?: string
}

interface GateEvent { id: number; name: string; startsAt?: string }
interface GateStats { validated: number; repeats: number; rejected: number }
interface MealStats { served: number; overrides: number; rejected: number }
interface LogRow { code: string; name?: string; result: string; at: string; mode: Mode }

// Times on the gate screen are read at a glance in a right-to-left layout:
// Latin digits in 24-hour form inside a bidi isolate, so "17:10" never scrambles.
const clock = (iso?: string) => {
  if (!iso) return ''
  const d = new Date(iso.endsWith('Z') ? iso : iso + 'Z')
  return '\u2066' + d.toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit', hour12: false }) + '\u2069'
}

/** Gate and lunch counter: the camera opens by itself, the verdict stays until the next ticket. */
export default function Scan() {
  const t = useT()
  const auth = getAuth()
  const who = auth?.email || 'scanner'
  const logKey = `scope.scan.log.${who}`
  const nameKey = 'scope.scan.name'
  const [mode, setMode] = useState<Mode>(() => (localStorage.getItem('scope.scan.mode') as Mode) || 'gate')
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
  const [recent, setRecent] = useState<LogRow[]>(() => {
    try { return JSON.parse(localStorage.getItem(logKey) || '[]') as LogRow[] } catch { return [] }
  })
  const [gateStats, setGateStats] = useState<GateStats>({ validated: 0, repeats: 0, rejected: 0 })
  const [mealStats, setMealStats] = useState<MealStats>({ served: 0, overrides: 0, rejected: 0 })
  const [scannerName, setScannerName] = useState(() => localStorage.getItem(nameKey) || '')
  const [lastPayload, setLastPayload] = useState('')
  const [decisionBusy, setDecisionBusy] = useState(false)
  const [decisionNote, setDecisionNote] = useState('')
  const [decisionTone, setDecisionTone] = useState<'ok' | 'bad'>('ok')
  const instRef = useRef<Html5Qrcode | null>(null)
  const fileRef = useRef<HTMLInputElement | null>(null)
  const lockRef = useRef(false)
  const autoRef = useRef(false)

  // The list of people this scanner checked stays on the device and survives a refresh.
  useEffect(() => {
    try { localStorage.setItem(logKey, JSON.stringify(recent.slice(0, 100))) } catch { /* storage full or blocked */ }
  }, [recent, logKey])
  useEffect(() => {
    if (scannerName.trim()) localStorage.setItem(nameKey, scannerName.trim())
  }, [scannerName, nameKey])
  useEffect(() => { localStorage.setItem('scope.scan.mode', mode) }, [mode])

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
    try {
      if (mode === 'gate') setGateStats(await api<GateStats>(`/scan/stats?eventId=${eventId}`))
      else setMealStats(await api<MealStats>(`/scan/meal/stats?eventId=${eventId}`))
    } catch { /* keep the last numbers */ }
  }, [eventId, mode])

  useEffect(() => { loadStats() }, [loadStats])
  useEffect(() => {
    const id = setInterval(() => { if (document.visibilityState === 'visible') loadStats() }, 5000)
    return () => clearInterval(id)
  }, [loadStats])

  function remember(row: LogRow) {
    setRecent(prev => [row, ...prev].slice(0, 100))
  }

  async function send(payload: string, asMode?: Mode) {
    if (lockRef.current) return
    const text = payload.trim()
    if (!text) return
    lockRef.current = true
    setBusy(true); setErr(''); setDecisionNote('')
    try {
      const m = asMode ?? mode
      const path = m === 'gate' ? '/scan' : '/scan/meal'
      const r = await api<ScanResult>(path, { body: { payload: text, eventId: eventId === '' ? null : eventId, scanner: scannerName.trim() || null } })
      setLastPayload(text)
      setResult(r)
      remember({ code: r.code || text, name: r.name, result: r.result, at: new Date().toISOString(), mode: m })
      if (navigator.vibrate) navigator.vibrate(r.result === 'Ok' ? 80 : [60, 60, 60])
      loadStats().catch(() => {})
    } catch (e) {
      setErr(errorMessage(e))
    } finally {
      setBusy(false)
      setTimeout(() => { lockRef.current = false }, 900)
    }
  }

  // Admin only: a repeated scan is accepted (it is added to the sheet) or rejected (the ticket was passed on).
  async function decide(accept: boolean) {
    if (!lastPayload || decisionBusy) return
    setDecisionBusy(true); setErr('')
    try {
      const r = await api<ScanResult & { decision?: string }>('/scan/duplicate/decision', {
        body: { payload: lastPayload, eventId: eventId === '' ? null : eventId, mode, accept, scanner: scannerName.trim() || null },
      })
      setDecisionTone(accept ? 'ok' : 'bad')
      setDecisionNote(accept
        ? (mode === 'meal'
          ? `${t('Meal handed. The override is recorded')} · ${clock(r.decidedAt)} · ${r.decidedBy || ''}`
          : `${t('Second scan accepted and added to the sheet')} · ${clock(r.decidedAt)} · ${r.decidedBy || ''}`)
        : `${t('Second scan rejected')} · ${clock(r.decidedAt)} · ${r.decidedBy || ''}`)
      setResult({ ...result, result: accept ? 'Ok' : 'Duplicate', overridden: accept && mode === 'meal', mealAt: r.decidedAt, mealBy: r.decidedBy })
      remember({ code: r.code || lastPayload, name: r.name, result: accept ? 'Accepted' : 'Rejected', at: new Date().toISOString(), mode })
      loadStats().catch(() => {})
    } catch (e) {
      setErr(errorMessage(e))
    } finally {
      setDecisionBusy(false)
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

  function switchMode(next: Mode) {
    if (next === mode) return
    setMode(next)
    setResult(null)
    setDecisionNote('')
    setManual('')
    setErr('')
  }

  function nextTicket() {
    setResult(null)
    setDecisionNote('')
    setManual('')
    const box = document.getElementById('mcode') as HTMLInputElement | null
    if (box && !camera) box.focus()
  }

  const tone = !result ? '' : result.result === 'Ok' ? 'ok' : result.result === 'Duplicate' ? 'warn' : 'bad'
  const rejectedReasons: Record<string, string> = {
    Forged: t('Not a real ticket'),
    NotFound: t('This code is not registered'),
    NotAccepted: t('Not accepted yet'),
    WrongEvent: t('This ticket is for another event'),
    NoMeal: t('No meal on this ticket'),
  }
  const title = !result ? '' : result.result === 'Ok'
    ? (mode === 'gate' ? t('Accepted — valid ticket') : (result.overridden ? t('Meal handed (override)') : t('Accepted — meal recorded')))
    : result.result === 'Duplicate'
      ? (mode === 'gate' ? t('Second scan — already used') : t('Second scan — already took a meal'))
      : `${t('Rejected')} · ${rejectedReasons[result.result] || result.result}`

  return (
    <div className="scanpage">
      <div className="scanbar">
        <div className="row" style={{ gap: 10, flexWrap: 'wrap' }}>
          <h1 style={{ margin: 0 }}>{mode === 'gate' ? t('Gate scanner') : t('Lunch scanner')}</h1>
          <span className="muted">{auth?.name || auth?.email}</span>
        </div>
        <div className="row" style={{ gap: 10, flexWrap: 'wrap' }}>
          {mode === 'gate'
            ? <>
              <span className="gatecount ok"><b>{gateStats.validated}</b> {t('Validated')}</span>
              <span className="gatecount warn"><b>{gateStats.repeats}</b> {t('Second scans accepted')}</span>
              <span className="gatecount bad"><b>{gateStats.rejected}</b> {t('Rejected')}</span>
            </>
            : <>
              <span className="gatecount ok"><b>{mealStats.served}</b> {t('Meals handed')}</span>
              <span className="gatecount warn"><b>{mealStats.overrides}</b> {t('Overrides')}</span>
              <span className="gatecount bad"><b>{mealStats.rejected}</b> {t('Rejected')}</span>
            </>}
          <select value={eventId} onChange={e => setEventId(e.target.value === '' ? '' : Number(e.target.value))}
            aria-label={t('Event')} style={{ maxWidth: 200 }}>
            {events.length === 0 && <option value="">{t('No active events')}</option>}
            {events.map(ev => <option key={ev.id} value={ev.id}>{ev.name}</option>)}
          </select>
        </div>
      </div>

      <div className="modetabs" role="tablist">
        <button role="tab" aria-selected={mode === 'gate'} className={`modetab ${mode === 'gate' ? 'on' : ''}`} onClick={() => switchMode('gate')}>
          <span className="icon">qr_code_scanner</span>{t('Gate entry')}
        </button>
        <button role="tab" aria-selected={mode === 'meal'} className={`modetab ${mode === 'meal' ? 'on' : ''}`} onClick={() => switchMode('meal')}>
          <span className="icon">restaurant</span>{t('Lunch')}
        </button>
        <label className="scannername">
          <span>{t('Your name at this door')}</span>
          <input value={scannerName} onChange={e => setScannerName(e.target.value)} placeholder={t('For example: Door 1 — Ahmed')} maxLength={40} dir="auto" />
        </label>
      </div>

      <div className="scangrid">
        <section className="card">
          <h2 style={{ marginTop: 0 }}>{t('Scan QR Code')}</h2>
          <p className="muted" style={{ marginTop: 0 }}>
            {mode === 'gate' ? t('Point the camera at the ticket QR to verify') : t('Point the camera at the ticket QR to record the meal')}
          </p>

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

          <div className="statelegend">
            <span className="legend ok">{t('Accepted')}</span>
            <span className="legend warn">{t('Already used')}</span>
            <span className="legend bad">{t('Rejected')}</span>
          </div>

          {!result && <p className="muted">{t('Awaiting QR scan or manual entry verification.')}</p>}

          {result && (
            <div className={`scanresult ${tone}`}>
              <div className="scanhead">
                {result.result === 'Ok' && <>{'✓'} {title}</>}
                {result.result === 'Duplicate' && <>{'!'} {title}</>}
                {result.result !== 'Ok' && result.result !== 'Duplicate' && <>{'✕'} {title}</>}
              </div>
              {result.name && <div className="scanname" dir="auto">{result.name}</div>}
              <div className="scanfacts">
                {result.ticketType && <span className="chip">{t('Ticket')} {result.ticketType}</span>}
                {result.ticketType && <span className={`chip ${result.meal ? 'ok' : 'ghost'}`}>{result.meal ? t('With a meal') : t('No meal')}</span>}
                {result.packageName && <span className="chip ghost" dir="auto">{result.packageName}</span>}
                {result.code && <span className="chip ghost" dir="ltr">{result.code}</span>}
              </div>

              {mode === 'gate' && result.result === 'Duplicate' && (
                <p className="scanwhen">
                  {t('First scan')}: <b>{clock(result.firstScannedAt)}</b> · {result.firstScannedBy}
                </p>
              )}
              {mode === 'gate' && result.result === 'Ok' && (
                <p className="scanwhen">{t('Accepted at')} <b>{clock(result.scannedAt)}</b> · {result.scannedBy}</p>
              )}
              {mode === 'meal' && result.result === 'Duplicate' && (
                <p className="scanwhen">
                  {t('This ticket already took food')} · <b>{clock(result.firstMealAt)}</b> · {result.firstMealBy}
                </p>
              )}
              {mode === 'meal' && result.result === 'Ok' && (
                <p className="scanwhen">
                  {result.overridden ? t('Meal handed by override') : t('Meal recorded')} · <b>{clock(result.mealAt || result.scannedAt)}</b> · {result.mealBy || result.scannedBy}
                </p>
              )}
              {result.result === 'WrongEvent' && result.eventName && (
                <p className="scanwhen" dir="auto">{result.eventName}</p>
              )}

              {result.result === 'Duplicate' && (
                <div className="overridebox">
                  {auth?.role === 'Admin'
                    ? <>
                      <p className="muted" style={{ margin: '0 0 8px' }}>
                        {mode === 'gate'
                          ? t('This is a second scan of the same ticket. Accept it to add it to the sheet, or reject it if the ticket was passed to someone else.')
                          : t('This ticket already took a meal. Accept to hand the meal anyway, or reject if the ticket was passed to someone else.')}
                      </p>
                      <div className="row" style={{ gap: 8, flexWrap: 'wrap' }}>
                        <button className="btn ok" disabled={decisionBusy} onClick={() => decide(true)}>
                          {decisionBusy ? t('Saving…') : (mode === 'gate' ? t('Accept this scan') : t('Accept — hand the meal'))}
                        </button>
                        <button className="btn bad" disabled={decisionBusy} onClick={() => decide(false)}>
                          {t('Reject — passed to someone else')}
                        </button>
                        {mode === 'gate' && result.meal && (
                          <button className="btn gold" disabled={busy} onClick={() => { setMode('meal'); send(lastPayload, 'meal') }}>
                            {t('Record the lunch instead')}
                          </button>
                        )}
                      </div>
                    </>
                    : <p className="muted" style={{ margin: 0 }}>{t('Ask an admin to accept or reject this second scan.')}</p>}
                </div>
              )}

              {decisionNote && (
                <p className={decisionTone === 'ok' ? 'ok-msg' : 'bad-msg'} style={{ marginBottom: 0 }}>{decisionNote}</p>
              )}

              <div className="row" style={{ marginTop: 12 }}>
                <button className="btn ghost sm" onClick={nextTicket}>{t('Next ticket')}</button>
              </div>
            </div>
          )}

          <div className="row spread" style={{ marginBottom: 6 }}>
            <h3 style={{ margin: 0 }}>{t('Recent Scans')}</h3>
            {recent.length > 0 && (
              <button className="btn ghost sm" onClick={() => setRecent([])}>{t('Clear list')}</button>
            )}
          </div>
          <p className="muted" style={{ marginTop: 0, fontSize: 13 }}>{t('Saved on this device, so a refresh does not lose the list.')}</p>
          {recent.length === 0
            ? <p className="muted">{t('No scans on this device yet.')}</p>
            : recent.map((r, i) => (
              <div className="scanrow" key={`${r.at}-${i}`}>
                <span dir="auto" className="scanrow-name">{r.name || '—'}</span>
                <span className={`badge ${r.result === 'Ok' || r.result === 'Accepted' || r.result === 'Paid + meal' ? 'Accepted' : r.result === 'Duplicate' || r.result === 'NeedsPayment' ? 'warn' : 'Rejected'}`}>{r.result}</span>
                <span className="muted" dir="ltr">{r.code}</span>
                <span className="muted">{clock(r.at)}</span>
              </div>
            ))}
        </section>
      </div>
    </div>
  )
}
