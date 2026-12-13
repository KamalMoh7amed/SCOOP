import { useT } from '../i18n'
import { useEffect, useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { api, getAuth } from '../api'
import FieldInput from '../FieldInput'
import { errorMessage, type MyRegistration, type PublicEvent, type RegisterResult } from '../types'

const fmtWhen = (iso?: string | null) => {
  if (!iso) return ''
  const d = new Date(iso)
  return isNaN(d.getTime()) ? '' : d.toLocaleString('ar-EG', { dateStyle: 'medium', timeStyle: 'short' })
}

/** Phone photos can be several MB: scale to 1000px on the long side as JPEG before upload. */
async function shrinkPhoto(f: File): Promise<Blob> {
  try {
    const url = URL.createObjectURL(f)
    const img = await new Promise<HTMLImageElement>((res, rej) => { const i = new Image(); i.onload = () => res(i); i.onerror = rej; i.src = url })
    const k = Math.min(1, 1000 / Math.max(img.width, img.height))
    const cv = document.createElement('canvas'); cv.width = Math.round(img.width * k); cv.height = Math.round(img.height * k)
    cv.getContext('2d')!.drawImage(img, 0, 0, cv.width, cv.height)
    URL.revokeObjectURL(url)
    return await new Promise<Blob>((res, rej) => cv.toBlob(b => b ? res(b) : rej(new Error('x')), 'image/jpeg', 0.88))
  } catch { return f }
}

export default function Register() {
  const t = useT()
  const { id } = useParams()
  const nav = useNavigate()
  const auth = getAuth()
  const [ev, setEv] = useState<PublicEvent | null>(null)
  const [mine, setMine] = useState<MyRegistration | null | undefined>(undefined)
  const [err, setErr] = useState('')
  const [done, setDone] = useState('')
  const [busy, setBusy] = useState(false)
  const [pkgId, setPkgId] = useState('')
  const [method, setMethod] = useState('')
  const [photoUrl, setPhotoUrl] = useState('')
  useEffect(() => {
    api<PublicEvent>(`/events/${id}`).then(setEv).catch(e => setErr(errorMessage(e)))
    if (auth?.role === 'User') api<MyRegistration>(`/events/${id}/my-registration`).then(m => { setMine(m); if (m?.packageId) setPkgId(String(m.packageId)); if (m?.paymentMethod) setMethod(m.paymentMethod) }).catch(() => setMine(null))
    else setMine(null)
  }, [id]) // eslint-disable-line react-hooks/exhaustive-deps

  if (auth?.role === 'Admin') return <div className="card"><div className="error">{t('Admins cannot register for events.')}</div></div>

  async function submit(e: React.FormEvent<HTMLFormElement>) {
    e.preventDefault(); setErr(''); setBusy(true)
    try {
      const fd = new FormData(e.currentTarget)
      const ph = fd.get('ticketPhoto')
      if (ph instanceof File && ph.size > 0) fd.set('ticketPhoto', await shrinkPhoto(ph), 'photo.jpg')
      const r = await api<RegisterResult>(`/events/${id}/register`, { method: mine ? 'PUT' : 'POST', form: fd })
      if (r.ticketCode) { nav(`/ticket/${r.ticketCode}`, { state: { fresh: true } }); return }
      setDone(r.message)
      window.scrollTo({ top: 0 })
    } catch (x) { setErr(errorMessage(x)) } finally { setBusy(false) }
  }

  if (!ev || mine === undefined) return err ? <div className="error">{err}</div> : <p className="muted">{t('Loading…')}</p>
  const chosenPkg = ev.packages.find(p => String(p.id) === pkgId)
  const amount = chosenPkg ? Number(chosenPkg.price) || 0 : 0
  const payRequired = !!ev.paymentEnabled && amount > 0

  if (!mine && !ev.isOpen) return <div className="card"><div className="error">{t('Registration is closed')}</div></div>
  if (done) return (
    <div className="regpage">
      <div className="regdone">
        <div className="regdone-ic"><span className="icon">check_circle</span></div>
        <h1>{t('Registration received')}</h1>
        <p className="regdone-lead" dir="auto">{auth ? done : t('Registered. We will email you when the admin decides.')}</p>
        <dl className="regsum">
          <div><dt>{t('Event')}</dt><dd dir="auto">{ev.name}</dd></div>
          {chosenPkg && <div><dt>{t('Package')}</dt><dd><b dir="auto">{chosenPkg.name}</b>{chosenPkg.description && <span className="regsum-note" dir="auto">{chosenPkg.description}</span>}{Number(chosenPkg.price) > 0 && <span className="regsum-price" dir="ltr">{chosenPkg.price} {t('EGP')}</span>}</dd></div>}
          {payRequired && <div><dt>{t('Payment')}</dt><dd>{method || '—'} · <span dir="ltr">{amount} {t('EGP')}</span><span className="regsum-note">{t('The team will contact you with the amount and the payment details. Nothing is paid on this site.')}</span></dd></div>}
        </dl>
        <div className="regdone-actions">
          {auth ? <Link className="btn ghost" to="/account">{t('My account')}</Link> : <p className="muted" style={{ margin: 0 }}>{t('Check your inbox. If you are accepted, the email has a button to finish your account.')}</p>}
        </div>
      </div>
    </div>
  )
  if (mine?.status === 'Rejected') return <div className="card"><div className="error">{t('This registration was rejected and can not be edited.')}</div></div>

  const d = mine?.data ?? {}
  const hasFields = ev.fields.length > 0
  const hasPackages = ev.packages.length > 0
  let step = 0
  const n1 = ++step, n2 = hasFields ? ++step : 0, n3 = hasPackages ? ++step : 0, n5 = ev.ticketEnabled ? ++step : 0, n4 = payRequired ? ++step : 0

  return (
    <div className="regpage">
      <form className="regform" onSubmit={submit}>
        <header className="reghead">
          <div className="reghead-top">
            {ev.logoUrl && <img className="reghead-logo" src={ev.logoUrl} alt="" />}
            <div>
              <span className="reghead-tag">{t('Registration form')}</span>
              <h1 dir="auto">{ev.name}</h1>
              {ev.description && <p dir="auto">{ev.description}</p>}
            </div>
          </div>
          <div className="reghead-meta">
            <span className={`badge ${ev.isOpen ? 'Open' : 'Rejected'}`}>{ev.isOpen ? t('Open for registration') : t('Registration is closed')}</span>
            {ev.registrationDeadline && <span className="regmeta-item"><span className="icon">event</span>{t('Registration closes')}: {fmtWhen(ev.registrationDeadline)}</span>}
          </div>
        </header>

        {mine && <div className="regnote">{t('You already registered. You can edit your answers here; you can not submit twice.')}</div>}

        <section className="regsec">
          <div className="regsec-head">
            <span className="regsec-num">{n1}</span>
            <div><h2>{t('Your details')}</h2><p>{t('Name and email are always collected.')}</p></div>
          </div>
          <div className="regbody">
            {auth
              ? <>
                  <div className="field"><label htmlFor="name">{t('Name')}</label><input id="name" value={auth.name || auth.email} disabled dir="auto" /></div>
                  <div className="field"><label htmlFor="email">{t('Email')}</label><input id="email" value={auth.email} disabled dir="ltr" /></div>
                </>
              : <>
                  <div className="field"><label htmlFor="name">{t('Name')} <b className="req">*</b></label><input id="name" name="name" required maxLength={120} dir="auto" autoComplete="name" /></div>
                  <div className="field"><label htmlFor="email">{t('Email')} <b className="req">*</b></label><input id="email" name="email" type="email" required dir="ltr" autoComplete="email" inputMode="email" /></div>
                </>}
          </div>
        </section>

        {hasFields && (
          <section className="regsec">
            <div className="regsec-head">
              <span className="regsec-num">{n2}</span>
              <div><h2>{t('Event questions')}</h2><p>{t('Answer what applies to you; required questions are marked.')}</p></div>
            </div>
            <div className="regbody">
              {ev.fields.map(f => <div className="field" key={f.key}><FieldInput f={f} id={f.key} value={d[f.key]} /></div>)}
            </div>
          </section>
        )}

        {hasPackages && (
          <section className="regsec">
            <div className="regsec-head">
              <span className="regsec-num">{n3}</span>
              <div><h2>{t('Package')} <b className="req">*</b></h2><p>{t('Pick one package. Its details are shown under its name.')}</p></div>
            </div>
            <div className="regbody">
              <div className="pkgpick">
                {ev.packages.map(p => (
                  <label key={p.id} className={`pkgopt${String(p.id) === pkgId ? ' on' : ''}`}>
                    <input type="radio" name="packageId" value={p.id} required checked={String(p.id) === pkgId} onChange={() => setPkgId(String(p.id))} style={{ width: 'auto' }} />
                    <span className="pkgbody">
                      <span className="pkghead"><span className="pkgname" dir="auto">{p.name}</span>{Number(p.price) > 0 && <span className="pkgprice" dir="ltr">{p.price} {t('EGP')}</span>}</span>
                      {p.description && <span className="pkgdesc" dir="auto">{p.description}</span>}
                    </span>
                  </label>
                ))}
              </div>
            </div>
          </section>
        )}

        {ev.ticketEnabled && (
          <section className="regsec">
            <div className="regsec-head">
              <span className="regsec-num">{n5}</span>
              <div><h2>{t('Your photo')}</h2><p>{t('Your photo appears on your attendance ticket. Use a clear, front-facing picture.')}</p></div>
            </div>
            <div className="regbody">
              <div className="photoup">
                <div className="photoprev">{photoUrl ? <img src={photoUrl} alt="" /> : <span className="icon">person</span>}</div>
                <div className="field" style={{ flex: 1 }}>
                  <input id="ticketPhoto" name="ticketPhoto" type="file" accept="image/jpeg,image/png,image/webp" onChange={e => { const f = e.target.files?.[0]; setPhotoUrl(f ? URL.createObjectURL(f) : '') }} />
                  {mine?.data?.ticketPhoto && !photoUrl && <small className="muted">{t('A file is already uploaded. Choose a new one to replace it.')}</small>}
                </div>
              </div>
            </div>
          </section>
        )}

        {payRequired && (
          <section className="regsec regsec-pay">
            <div className="regsec-head">
              <span className="regsec-num">{n4}</span>
              <div><h2>{t('How do you plan to pay?')}</h2><p>{t('Nothing is paid on this site. Pick the way you prefer and our team will contact you.')}</p></div>
            </div>
            <div className="regbody">
              <div className="paybox">
                <div className="paydue">
                  <span>{t('Amount due')}</span>
                  <b dir="ltr">{amount} {t('EGP')}</b>
                </div>
                {chosenPkg && <p className="paypkg" dir="auto"><b>{chosenPkg.name}</b>{chosenPkg.description ? ` — ${chosenPkg.description}` : ''}</p>}
                <div className="paymethods">
                  {(ev.paymentMethods ?? []).map(m => (
                    <label key={m} className={`paymethod${method === m ? ' on' : ''}`}>
                      <input type="radio" name="paymentMethod" value={m} required checked={method === m} onChange={() => setMethod(m)} />
                      <span dir="auto">{m}</span>
                    </label>
                  ))}
                </div>
                <p className="muted" style={{ margin: 0 }}>{t('After you register, the HR team will contact you with the amount and how to pay.')}</p>
              </div>
            </div>
          </section>
        )}

        {err && <div className="error">{err}</div>}

        <div className="regfoot">
          <span className="muted"><b className="req">*</b> {t('Required field')}</span>
          <button className="btn regsubmit" disabled={busy}><span className="icon">send</span>{busy ? t('Sending…') : mine ? t('Save changes') : t('Submit')}</button>
        </div>
      </form>
    </div>
  )
}
