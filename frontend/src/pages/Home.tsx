import { useT } from '../i18n'
import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { api } from '../api'
import { errorMessage, type PublicEvent } from '../types'

export default function Home() {
  const t = useT()
  const [events, setEvents] = useState<PublicEvent[] | null>(null)
  const [err, setErr] = useState('')
  useEffect(() => { api<PublicEvent[]>('/events').then(setEvents).catch(e => setErr(errorMessage(e))) }, [])
  return (
    <>
      <div className="hero"><img src="/favicon.png" alt="" style={{ height: 64, borderRadius: 12, background: '#fff' }} /><div><h1>{t('Open events')}</h1><p>AAPG Suez Chapter</p></div></div>
      {err && <div className="error">{err}</div>}
      {events?.length === 0 && <p className="muted">{t('No events are open for registration right now.')}</p>}
      <div className="grid">
        {events?.map(e => (
          <div className="card" key={e.id}>
            <div className="row">{e.logoUrl && <img className="logo" src={e.logoUrl} alt="" />}<h2>{e.name}</h2></div>
            <p className="muted">{e.description}</p>
            <Link className="btn" to={`/events/${e.id}/register`}><span className="icon">how_to_reg</span>{t('Register')}</Link>
          </div>
        ))}
      </div>
    </>
  )
}
