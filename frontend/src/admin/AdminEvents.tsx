import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { api } from '../api'

export default function AdminEvents() {
  const [events, setEvents] = useState<any[]>([])
  const load = () => api('/events/admin').then(setEvents)
  useEffect(() => { load() }, [])
  const del = async (id: number) => { if (confirm('Delete this event and all its data?')) { await api(`/events/${id}`, { method: 'DELETE' }); load() } }
  return (
    <>
      <div className="row spread"><h1>Events</h1><Link className="btn" to="/admin/events/new"><span className="icon">add</span>New event</Link></div>
      {events.map(e => (
        <div className="card row spread" key={e.id}>
          <div className="row">{e.logoUrl && <img className="logo" src={e.logoUrl} alt="" />}<div><strong>{e.name}</strong><div className="muted">{e.registrations} registrations · {e.isOpen ? 'Open' : 'Closed'}</div></div></div>
          <div className="row">
            <Link className="btn ghost sm" to={`/admin/events/${e.id}/registrations`}><span className="icon">groups</span>Registrations</Link>
            <Link className="btn ghost sm" to={`/admin/events/${e.id}/quiz`}><span className="icon">quiz</span>Quiz</Link>
            <Link className="btn ghost sm" to={`/admin/events/${e.id}`}><span className="icon">edit</span>Edit</Link>
            <button className="btn bad sm" onClick={() => del(e.id)}><span className="icon">delete</span></button>
          </div>
        </div>
      ))}
    </>
  )
}
