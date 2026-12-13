import { useEffect, useRef, useState } from 'react'
import { Link, useLocation, useParams } from 'react-router-dom'
import { useT } from '../i18n'
import { api } from '../api'
import { renderTicket, type TicketCard } from '../ticketRender'
import { errorMessage } from '../types'

/** The finished ticket, drawn exactly as it is downloaded. The attendee copies the admin's text and posts it themselves. */
export default function Ticket() {
  const t = useT()
  const { code } = useParams()
  const fresh = !!(useLocation().state as { fresh?: boolean } | null)?.fresh
  const [card, setCard] = useState<TicketCard | null>(null)
  const [img, setImg] = useState('')
  const [err, setErr] = useState('')
  const [copied, setCopied] = useState(false)
  const blobRef = useRef<Blob | null>(null)

  useEffect(() => {
    let live = true
    api<TicketCard>(`/tickets/${code}/card`).then(async c => {
      if (!live) return
      setCard(c)
      try {
        const cv = await renderTicket(c)
        cv.toBlob(b => { blobRef.current = b }, 'image/png')
        if (live) setImg(cv.toDataURL('image/png'))
      } catch { if (live) setErr(t('The ticket image could not be drawn. Reload the page.')) }
    }).catch(e => live && setErr(errorMessage(e)))
    return () => { live = false }
  }, [code]) // eslint-disable-line react-hooks/exhaustive-deps

  const fileName = `SCOPE-ticket-${(card?.name || 'attendee').replace(/[^\p{L}\p{N}]+/gu, '-')}.png`
  async function save() {
    if (!img) return
    const a = document.createElement('a'); a.href = img; a.download = fileName; document.body.appendChild(a); a.click(); a.remove()
  }
  async function copy() {
    if (!card?.postText) return
    try { await navigator.clipboard.writeText(card.postText) }
    catch { const ta = document.createElement('textarea'); ta.value = card.postText; document.body.appendChild(ta); ta.select(); document.execCommand('copy'); ta.remove() }
    setCopied(true); setTimeout(() => setCopied(false), 2500)
  }
  async function share() { // phones that support sharing files hand the finished image over; others fall back to download
    const b = blobRef.current
    const nav = navigator as Navigator & { canShare?: (d: ShareData) => boolean }
    if (b && nav.share && nav.canShare?.({ files: [new File([b], fileName, { type: 'image/png' })] })) {
      try { await nav.share({ files: [new File([b], fileName, { type: 'image/png' })], text: card?.postText || undefined }); return } catch { /* cancelled */ }
    }
    save()
  }

  if (err) return <div className="card"><div className="error">{err}</div><Link className="btn ghost" to="/account">{t('My account')}</Link></div>
  if (!card) return <p className="muted">{t('Loading…')}</p>
  return (
    <div className="regpage">
      <h1>{t('Your ticket')}</h1>
      {fresh && <p className="regdone-lead" style={{ marginTop: 0 }}>{t('Registered. Your ticket is ready. Download it and copy the post text below.')}</p>}
      <div className="ticketshow">{img ? <img src={img} alt={t('Your ticket')} /> : <p className="muted">{t('Loading…')}</p>}</div>
      <div className="ticketactions">
        <button className="btn gold" onClick={save} disabled={!img}><span className="icon">download</span>{t('Download ticket image')}</button>
        <button className="btn ghost" onClick={share} disabled={!img}><span className="icon">send</span>{t('Share the image')}</button>
        <Link className="btn ghost" to="/account">{t('My account')}</Link>
      </div>
      {card.postText && (
        <div className="card" style={{ marginTop: 16 }}>
          <h2>{t('Post text for LinkedIn')}</h2>
          <p dir="auto" style={{ whiteSpace: 'pre-wrap', lineHeight: 1.9 }}>{card.postText}</p>
          <button className="btn" onClick={copy}><span className="icon">content_copy</span>{copied ? t('Copied') : t('Copy the text')}</button>
          <p className="muted">{t('Download the image, copy the text, then create your post on LinkedIn and paste both.')}</p>
        </div>
      )}
    </div>
  )
}
