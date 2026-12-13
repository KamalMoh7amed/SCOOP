import { useT } from '../i18n'
import { useEffect, useState, type FormEvent } from 'react'
import { Link, useParams } from 'react-router-dom'
import { api } from '../api'
import { errorMessage, type PaymentView } from '../types'

/** Payment page. Works from the link sent after registering (/pay/:token, no account needed)
 *  and from an attendee's own account (/events/:id/pay). */
export default function Pay() {
  const t = useT()
  const { token, id } = useParams()
  const mine = !!id
  const path = mine ? `/events/${id}/my-payment` : `/pay/${token}`
  const [v, setV] = useState<PaymentView | null>(null)
  const [method, setMethod] = useState('')
  const [err, setErr] = useState('')
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    api<PaymentView>(path).then(x => {
      setV(x)
      if (x.method === 'wallet' || x.method === 'instapay') setMethod(x.method)
      else setMethod(x.instaPayEnabled && x.instaPayHandle ? 'instapay' : 'wallet')
    })
      .catch(e => setErr(errorMessage(e)))
  }, [path])

  async function submit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault(); setErr(''); setBusy(true)
    try { setV(await api<PaymentView>(path, { form: new FormData(e.currentTarget) })) }
    catch (x) { setErr(errorMessage(x)) } finally { setBusy(false) }
  }

  if (err && !v) return <div className="card"><div className="error">{t('This payment link is not valid.')}</div><Link className="btn ghost" to="/">{t('Events')}</Link></div>
  if (!v) return <p className="muted">{t('Loading…')}</p>

  const confirmed = v.status === 'Confirmed'
  const target = method === 'wallet' ? v.walletNumber : v.instaPayHandle
  return (
    <>
      <h1>{t('Payment page')}</h1>
      <div className="card">
        <div className="row spread">
          <div><strong dir="auto">{v.eventName}</strong><div className="muted" dir="auto">{v.name}{v.packageName ? ` · ${v.packageName}` : ''}</div>
            {v.packageDescription && <div className="muted" dir="auto" style={{ marginTop: 4 }}>{v.packageDescription}</div>}</div>
          <span className={`badge lg ${v.status}`}>{t(v.status)}</span>
        </div>
        <p style={{ fontSize: 22, fontWeight: 700, margin: '12px 0' }}>{t('Amount due')}: {v.amount} {t('EGP')}</p>
        {confirmed
          ? <div className="success">{t('Payment is confirmed. Thank you.')}</div>
          : <>
              {v.instructions && <p dir="auto" className="muted">{v.instructions}</p>}
              <form onSubmit={submit}>
                <label>{t('Choose a payment method')}</label>
                <div className="row">
                  {v.instaPayEnabled && v.instaPayHandle && <label style={{ margin: 0 }}><input type="radio" name="paymentMethod" value="instapay" style={{ width: 'auto' }} checked={method === 'instapay'} onChange={() => setMethod('instapay')} /> {t('InstaPay')}</label>}
                  {v.walletEnabled && v.walletNumber && <label style={{ margin: 0 }}><input type="radio" name="paymentMethod" value="wallet" style={{ width: 'auto' }} checked={method === 'wallet'} onChange={() => setMethod('wallet')} /> {t('Mobile wallet')}</label>}
                </div>
                {target && <p>{t('Send the amount to')}: <b dir="ltr" style={{ fontSize: 18 }}>{target}</b></p>}
                <label htmlFor="pref">{t('Transfer reference')}</label>
                <input id="pref" name="paymentReference" dir="ltr" defaultValue={v.reference ?? ''} maxLength={120} />
                <label htmlFor="pproof">{t('Payment screenshot (optional)')}</label>
                <input id="pproof" name="paymentProof" type="file" accept="image/png,image/jpeg,image/webp,application/pdf" />
                {v.hasProof && <p className="muted">{t('Payment proof')}: ✓</p>}
                <p className="muted">{t('Write the transfer reference or attach a screenshot so the admin can match your payment.')}</p>
                {err && <div className="error">{err}</div>}
                <button className="btn" disabled={busy}><span className="icon">send</span>{busy ? t('Sending…') : t('I paid')}</button>
              </form>
            </>}
      </div>
      <Link className="btn ghost" to="/account">{t('Back to my account')}</Link>
    </>
  )
}
