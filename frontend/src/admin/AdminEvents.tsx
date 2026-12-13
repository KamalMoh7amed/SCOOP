import { useT } from '../i18n'
import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { api } from '../api'
import type { AdminEventRow } from '../types'

export default function AdminEvents() {
  const t = useT()
  const [events, setEvents] = useState<AdminEventRow[]>([])
  const load = () => api<AdminEventRow[]>('/events/admin').then(setEvents)
  useEffect(() => { load() }, [])
  const del = async (id: number) => { if (confirm('Delete this event and all its data?')) { await api(`/events/${id}`, { method: 'DELETE' }); load() } }
  return (
    <>
      <div className="row spread"><h1>{t('Events')}</h1><Link className="btn" to="/admin/events/new"><span className="icon">add</span>{t('New event')}</Link></div>
      {events.map(e => (
        <div className="card row spread" key={e.id}>
          <div className="row">{e.logoUrl && <img className="logo" src={e.logoUrl} alt="" />}<div><strong>{e.name}</strong><div className="muted">{e.registrations} registrations · {e.isOpen ? 'Open' : 'Closed'}</div></div></div>
          <div className="row">
            <Link className="btn ghost sm" to={`/admin/events/${e.id}/registrations`}><span className="icon">groups</span>{t('Registrations')}</Link>
            <Link className="btn ghost sm" to={`/admin/events/${e.id}/quizzes`}><span className="icon">quiz</span>{t('Quizzes')}</Link>
            <Link className="btn ghost sm" to={`/admin/events/${e.id}`}><span className="icon">edit</span>{t('Edit')}</Link>
            <button className="btn bad sm" onClick={() => del(e.id)}><span className="icon">delete</span></button>
          </div>
        </div>
      ))}
    </>
  )
}
