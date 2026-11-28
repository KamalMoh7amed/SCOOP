import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { api } from '../api'

export default function MyEvents() {
  const [events, setEvents] = useState<any[] | null>(null)
  useEffect(() => { api('/me/events').then(setEvents) }, [])
  return (
    <>
      <h1>My events</h1>
      {events?.length === 0 && <p className="muted">No accepted events yet.</p>}
      <div className="grid">
        {events?.map(e => (
          <div className="card" key={e.eventId}>
            <div className="row">{e.logoUrl && <img className="logo" src={e.logoUrl} alt="" />}<h2>{e.name}</h2></div>
            {e.hasQuiz
              ? <Link className="btn" to={`/events/${e.eventId}/quiz`}><span className="icon">quiz</span>Open quiz</Link>
              : <span className="badge">You're in</span>}
          </div>
        ))}
      </div>
    </>
  )
}
