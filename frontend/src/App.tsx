import { useState } from 'react'
import { Link, Navigate, Route, Routes, useNavigate } from 'react-router-dom'
import { useI18n } from './i18n'
import { getAuth, setAuth, type Auth } from './api'
import Home from './pages/Home'
import Register from './pages/Register'
import Login from './pages/Login'
import Forgot from './pages/Forgot'
import SetPassword from './pages/SetPassword'
import MyEvents from './pages/MyEvents'
import Quiz from './pages/Quiz'
import AdminEvents from './admin/AdminEvents'
import EventEditor from './admin/EventEditor'
import Registrations from './admin/Registrations'
import QuizEditor from './admin/QuizEditor'

export default function App() {
  const [auth, setA] = useState<Auth | null>(getAuth())
  const nav = useNavigate()
  const { lang, setLang, t } = useI18n()
  const login = (a: Auth) => { setAuth(a); setA(a); nav(a.role === 'Admin' ? '/admin' : '/me') }
  const logout = () => { setAuth(null); setA(null); nav('/') }
  const admin = (el: React.ReactElement) => (auth?.role === 'Admin' ? el : <Navigate to="/login" />)
  const user = (el: React.ReactElement) => (auth ? el : <Navigate to="/login" />)

  return (
    <>
      <nav className="nav">
        <Link to="/" className="brand"><span className="icon">event</span>{t('Events')}</Link>
        {auth?.role === 'Admin' && <Link to="/admin"><span className="icon">dashboard</span> {t('Admin')}</Link>}
        {auth?.role === 'User' && <Link to="/me"><span className="icon">confirmation_number</span> {t('My events')}</Link>}
        <button className="btn ghost sm" onClick={() => setLang(lang === 'ar' ? 'en' : 'ar')}><span className="icon">translate</span>{lang === 'ar' ? 'English' : 'العربية'}</button>
        {auth
          ? <button className="btn ghost sm" onClick={logout}><span className="icon">logout</span>{t('Log out')}</button>
          : <Link to="/login"><span className="icon">login</span> {t('Log in')}</Link>}
      </nav>
      <div className="container">
        <Routes>
          <Route path="/" element={<Home />} />
          <Route path="/events/:id/register" element={<Register />} />
          <Route path="/login" element={<Login onLogin={login} />} />
          <Route path="/forgot" element={<Forgot />} />
          <Route path="/set-password" element={<SetPassword onLogin={login} />} />
          <Route path="/me" element={user(<MyEvents />)} />
          <Route path="/events/:id/quiz" element={user(<Quiz />)} />
          <Route path="/admin" element={admin(<AdminEvents />)} />
          <Route path="/admin/events/new" element={admin(<EventEditor />)} />
          <Route path="/admin/events/:id" element={admin(<EventEditor />)} />
          <Route path="/admin/events/:id/registrations" element={admin(<Registrations />)} />
          <Route path="/admin/events/:id/quiz" element={admin(<QuizEditor />)} />
        </Routes>
      </div>
    </>
  )
}
