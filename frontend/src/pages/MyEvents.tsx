import { useT } from '../i18n'
import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { api } from '../api'
import type { MyEventRow } from '../types'

export default function MyEvents() {
  const t = useT()
  const [events, setEvents] = useState<MyEventRow[] | null>(null)
  useEffect(() => { api<MyEventRow[]>('/me/events').then(setEvents) }, [])
  return (
    <>
      <h1>{t('My events')}</h1>
      {events?.length === 0 && <p className="muted">{t('No accepted events yet.')}</p>}
      <div className="grid">
        {events?.map(e => (
          <div className="card" key={e.eventId}>
            <div className="row">{e.logoUrl && <img className="logo" src={e.logoUrl} alt="" />}<h2>{e.name}</h2></div>
            {e.hasQuiz
              ? <Link className="btn" to={`/events/${e.eventId}/quiz`}><span className="icon">quiz</span>{t('Open quiz')}</Link>
              : <span className="badge">{t("You're in")}</span>}
          </div>
        ))}
      </div>
    </>
  )
}
