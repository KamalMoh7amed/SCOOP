import { useEffect, useLayoutEffect, useState } from 'react'
import { useT } from './i18n'

export type TourStep = { icon: string; title: string; text: string; target?: string }

/** Step-by-step guide: a pulsing ring on the real element plus a card that explains it. */
export default function Tour({ steps, onClose }: { steps: TourStep[]; onClose: () => void }) {
  const t = useT()
  const [i, setI] = useState(0)
  const [rect, setRect] = useState<DOMRect | null>(null)
  const s = steps[i]
  useLayoutEffect(() => {
    const el = s.target ? document.querySelector(s.target) : null
    if (el) { el.scrollIntoView({ block: 'center', behavior: 'smooth' }); setTimeout(() => setRect(el.getBoundingClientRect()), 350) } else setRect(null)
    const upd = () => { const e = s.target ? document.querySelector(s.target) : null; setRect(e ? e.getBoundingClientRect() : null) }
    window.addEventListener('resize', upd); window.addEventListener('scroll', upd, true)
    return () => { window.removeEventListener('resize', upd); window.removeEventListener('scroll', upd, true) }
  }, [s])
  useEffect(() => { const k = (e: KeyboardEvent) => { if (e.key === 'Escape') onClose() }; window.addEventListener('keydown', k); return () => window.removeEventListener('keydown', k) }, [onClose])
  const last = i === steps.length - 1
  return (
    <div className="tour" role="dialog" aria-modal="true" aria-label={t('Guide')}>
      <div className="tour-shade" onClick={onClose} />
      {rect && <div className="tour-ring" style={{ top: rect.top - 6, left: rect.left - 6, width: rect.width + 12, height: rect.height + 12 }} />}
      <div className="tour-card" key={i}>
        <span className="icon tour-icon">{s.icon}</span>
        <h2>{t(s.title)}</h2>
        <p>{t(s.text)}</p>
        <div className="tour-dots">{steps.map((_, k) => <span key={k} className={k === i ? 'on' : k < i ? 'done' : ''} />)}</div>
        <div className="row spread">
          <button className="btn ghost sm" onClick={onClose}>{t('Skip')}</button>
          <div className="row">
            {i > 0 && <button className="btn ghost sm" onClick={() => setI(i - 1)}><span className="icon flip">arrow_back</span>{t('Back')}</button>}
            <button className="btn gold sm" onClick={() => (last ? onClose() : setI(i + 1))}>{last ? t('Done') : t('Next')}<span className="icon flip">{last ? 'check' : 'arrow_forward'}</span></button>
          </div>
        </div>
      </div>
    </div>
  )
}

export const USER_STEPS: TourStep[] = [
  { icon: 'waving_hand', title: 'Welcome to SCOPE', text: 'AAPG Suez Chapter events in one place. This short guide shows you what to do, step by step.' },
  { icon: 'person_add', title: '1. Create your account', text: 'Sign up once with your name, email and a password. Your email is the one we use for everything.', target: '.nav a[href="/signup"]' },
  { icon: 'how_to_reg', title: '2. Register for an event', text: 'Open an event and fill its form. If it has a fee, pick how you plan to pay: nothing is paid on the site, the team contacts you. You can register once and edit your answers later.', target: '.grid' },
  { icon: 'hourglass_top', title: '3. Follow your status', text: 'In My account you see if your request is waiting, accepted or rejected. When it is accepted you also get an email.', target: '.nav a[href="/account"], .nav a[href="/login"]' },
  { icon: 'qr_code_2', title: '4. Ticket and quizzes', text: 'Accepted attendees get a QR ticket with the date and place. Quizzes show up in your account when the organiser opens them.' },
]

export const ADMIN_STEPS: TourStep[] = [
  { icon: 'dashboard', title: 'Your admin dashboard', text: 'Here you run everything. This guide explains each part in a minute.' },
  { icon: 'add_circle', title: 'Create an event', text: 'Add an event with its own registration form: choose question types, packages, deadline, capacity and the acceptance email.', target: 'a[href="/admin/events/new"]' },
  { icon: 'groups', title: 'Registrations', text: 'See every applicant. Accept, put on waiting, or reject. Use "Send details" to email the date, hall and a QR ticket. Accept many at once by a rule. Record each person\'s payment: paid, unpaid or cash at the event. Export everything to CSV (Excel).', target: '.card a[href$="/registrations"]' },
  { icon: 'quiz', title: 'Quizzes', text: 'Make one quiz per topic or section. Each has an Open/Close switch: attendees only see it while it is open. Results per quiz show score and time, with CSV export.', target: '.card a[href$="/quizzes"]' },
  { icon: 'edit', title: 'Edit or delete', text: 'Change the event details and form any time. Deleting removes the event with all its data, so use it carefully.', target: '.card a[href^="/admin/events/"]:not([href$="/registrations"]):not([href$="/quizzes"])' },
  { icon: 'translate', title: 'Language', text: 'Switch between Arabic and English from the top bar. You can replay this guide with the Guide button.', target: '.nav .btn' },
]
