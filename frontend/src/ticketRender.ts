import { getApiBase } from './api'

export interface TicketCard {
  code: string; name: string; eventName: string; startsAt?: string | null; place?: string | null
  tagline?: string | null; postText?: string | null; hasPhoto: boolean; hasSponsor: boolean; eventId: number
}

/**
 * The ticket is the original artwork (public/ticket-base.jpg) with only two things added:
 * the attendee photo inside the circle and the name inside the navy pill.
 * To use a new base image, replace public/ticket-base.jpg and adjust LAYOUT (pixels of that image).
 */
export const BASE_SRC = '/ticket-base.jpg'
export const LAYOUT = {
  // photo circle: centre and radius that cover the placeholder up to the navy ring (px of the base image)
  circle: { cx: 600, cy: 494, r: 173 },
  // navy name pill: interior to repaint, text baseline and colour
  pill: { x: 327, y: 700, w: 546, h: 68, radius: 34, fill: '#061e38', cx: 600, baseline: 747, fontPx: 35, maxTextW: 470 },
}

const FONT = "TicketLatin, TicketArabic, Cairo, 'Segoe UI', system-ui, sans-serif"
export const DEFAULT_TAGLINE = 'Suez Community of Oil Professionals and Engineers'

function loadImg(src: string): Promise<HTMLImageElement | null> {
  return new Promise(res => {
    const i = new Image(); i.crossOrigin = 'anonymous'
    i.onload = () => res(i); i.onerror = () => res(null); i.src = src
  })
}

const isArabic = (s: string) => /[\u0600-\u06FF]/.test(s)

export async function renderTicket(c: TicketCard): Promise<HTMLCanvasElement> {
  try { await Promise.all([document.fonts.load(`700 35px TicketLatin`), document.fonts.load(`800 35px TicketArabic`, 'كمال')]) } catch { /* system font fallback */ }
  const base = getApiBase()
  const [art, photo] = await Promise.all([
    loadImg(BASE_SRC),
    c.hasPhoto ? loadImg(`${base}/api/tickets/${c.code}/photo`) : Promise.resolve(null),
  ])
  if (!art) throw new Error('ticket base missing')
  const cv = document.createElement('canvas'); cv.width = art.naturalWidth; cv.height = art.naturalHeight
  const ctx = cv.getContext('2d')!
  ctx.drawImage(art, 0, 0)

  // photo, clipped to the circle (cover fit)
  const { cx, cy, r: R } = LAYOUT.circle
  if (photo) {
    ctx.save(); ctx.beginPath(); ctx.arc(cx, cy, R, 0, Math.PI * 2); ctx.clip()
    const k = Math.max(2 * R / photo.width, 2 * R / photo.height)
    ctx.drawImage(photo, cx - photo.width * k / 2, cy - photo.height * k / 2, photo.width * k, photo.height * k)
    ctx.restore()
  }

  // name in the pill
  const P = LAYOUT.pill
  const nm = c.name.trim()
  if (nm) {
    ctx.fillStyle = P.fill; ctx.beginPath(); ctx.roundRect(P.x, P.y, P.w, P.h, P.radius); ctx.fill()
    const wt = isArabic(nm) ? 800 : 700; let fs = isArabic(nm) ? P.fontPx + 2 : 32; ctx.font = `${wt} ${fs}px ${FONT}`
    while (ctx.measureText(nm).width > P.maxTextW && fs > 16) { fs -= 1; ctx.font = `${wt} ${fs}px ${FONT}` }
    ctx.fillStyle = '#fff'; ctx.textAlign = 'center'; ctx.textBaseline = 'alphabetic'
    ctx.direction = isArabic(nm) ? 'rtl' : 'ltr'
    ctx.fillText(nm, P.cx, P.baseline); ctx.direction = 'ltr'
  }
  return cv
}
