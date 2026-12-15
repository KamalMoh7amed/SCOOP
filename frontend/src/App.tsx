import { lazy, Suspense, useEffect, useState } from 'react'
import { Link, Navigate, Route, Routes, useLocation, useNavigate } from 'react-router-dom'
import { useI18n } from './i18n'
import { getAuth, setAuth, type Auth } from './api'
import Home from './pages/Home'
import Register from './pages/Register'
import Login from './pages/Login'
import Signup from './pages/Signup'
import Forgot from './pages/Forgot'
import SetPassword from './pages/SetPassword'
import MyEvents from './pages/MyEvents'
import Ticket from './pages/Ticket'
import Tour, { USER_STEPS, ADMIN_STEPS } from './Tour'
// lazy: quiz + admin pages load only when visited, keeping the first load small
const Quiz = lazy(() => import('./pages/Quiz'))
const AdminEvents = lazy(() => import('./admin/AdminEvents'))
const EventEditor = lazy(() => import('./admin/EventEditor'))
const Registrations = lazy(() => import('./admin/Registrations'))
const QuizEditor = lazy(() => import('./admin/QuizEditor'))
const Quizzes = lazy(() => import('./admin/Quizzes'))
const QuizResults = lazy(() => import('./admin/QuizResults'))
const Scan = lazy(() => import('./pages/Scan'))
const Attendance = lazy(() => import('./admin/Attendance'))
const MealSheet = lazy(() => import('./admin/MealSheet'))
const Scanners = lazy(() => import('./admin/Scanners'))
// the public quiz door: a link or a printed QR brings a participant here
const PublicQuiz = lazy(() => import('./pages/PublicQuiz'))
const ProjectorQr = lazy(() => import('./admin/ProjectorQr'))

export default function App() {
  const [auth, setA] = useState<Auth | null>(getAuth())
  const nav = useNavigate()
  const loc = useLocation()
  const [tour, setTour] = useState(false)
  const tourKey = auth?.role === 'Admin' ? 'scope.tour.admin' : 'scope.tour.user'
  const tourHome = auth?.role === 'Admin' ? '/admin' : '/'
  useEffect(() => { // first visit: open the guide once on the home screen
    if (loc.pathname === tourHome && !localStorage.getItem(tourKey)) { const id = setTimeout(() => setTour(true), 600); return () => clearTimeout(id) }
  }, [loc.pathname, tourKey, tourHome])
  const closeTour = () => { localStorage.setItem(tourKey, '1'); setTour(false) }
  const { lang, setLang, t } = useI18n()
  const login = (a: Auth, next?: string | null) => { setAuth(a); setA(a); nav(a.role === 'Admin' ? '/admin' : a.role === 'Scanner' ? '/scan' : next && next.startsWith('/') ? next : '/account') }
  const logout = () => { setAuth(null); setA(null); nav('/') }
  const admin = (el: React.ReactElement) => (auth?.role === 'Admin' ? el : <Navigate to="/login" />)
  const gate = (el: React.ReactElement) => (auth?.role === 'Admin' || auth?.role === 'Scanner' ? el : <Navigate to="/login" />)
  const user = (el: React.ReactElement) => (auth ? el : <Navigate to="/login" />)

  return (
    <>
      {/* the public quiz door is a participant page: no site chrome around it */}
      {!loc.pathname.startsWith('/q/') && !loc.pathname.endsWith('/qr') && <nav className="nav">
        <Link to="/" className="brand"><img src="/logo.png" alt="AAPG Suez Chapter" /></Link>
        {auth?.role === 'Admin' && <Link to="/admin"><span className="icon">dashboard</span> {t('Admin')}</Link>}
        {auth?.role === 'User' && <Link to="/account"><span className="icon">account_circle</span> {t('My account')}</Link>}
        {(auth?.role === 'Scanner' || auth?.role === 'Admin') && <Link to="/scan"><span className="icon">qr_code_scanner</span> {t('Gate scanner')}</Link>}
        <button className="btn ghost sm" onClick={() => { if (loc.pathname !== tourHome) nav(tourHome); setTour(true) }}><span className="icon">help</span>{t('Guide')}</button>
        <button className="btn ghost sm" onClick={() => setLang(lang === 'ar' ? 'en' : 'ar')}><span className="icon">translate</span>{lang === 'ar' ? 'English' : 'العربية'}</button>
        {auth
          ? <button className="btn ghost sm" onClick={logout}><span className="icon">logout</span>{t('Log out')}</button>
          : <><Link to="/signup"><span className="icon">person_add</span> {t('Create an account')}</Link><Link to="/login"><span className="icon">login</span> {t('Log in')}</Link></>}
      </nav>}
      {tour && <Tour steps={auth?.role === 'Admin' ? ADMIN_STEPS : USER_STEPS} onClose={closeTour} />}
      <div className="container">
        <Suspense fallback={<p className="muted">{t('Loading…')}</p>}>
        <Routes>
          <Route path="/" element={<Home />} />
          <Route path="/events/:id/register" element={<Register />} />
          <Route path="/signup" element={<Signup onLogin={login} />} />
          <Route path="/login" element={<Login onLogin={login} />} />
          <Route path="/forgot" element={<Forgot />} />
          <Route path="/set-password" element={<SetPassword onLogin={login} />} />
          <Route path="/account" element={user(<MyEvents />)} />
          <Route path="/me" element={<Navigate to="/account" />} />
          <Route path="/quizzes/:id" element={user(<Quiz />)} />
          <Route path="/q/:code" element={<PublicQuiz />} />
          <Route path="/pay/:token" element={<Navigate to="/account" />} />
          <Route path="/ticket/:code" element={<Ticket />} />
          <Route path="/events/:id/pay" element={<Navigate to="/account" />} />
          <Route path="/scan" element={gate(<Scan />)} />
          <Route path="/admin" element={admin(<AdminEvents />)} />
          <Route path="/admin/events/new" element={admin(<EventEditor />)} />
          <Route path="/admin/events/:id" element={admin(<EventEditor />)} />
          <Route path="/admin/events/:id/registrations" element={admin(<Registrations />)} />
          <Route path="/admin/events/:id/attendance" element={admin(<Attendance />)} />
          <Route path="/admin/events/:id/meals" element={admin(<MealSheet />)} />
          <Route path="/admin/scanners" element={admin(<Scanners />)} />
          <Route path="/admin/events/:id/quizzes" element={admin(<Quizzes />)} />
          <Route path="/admin/events/:id/quizzes/:qid" element={admin(<QuizEditor />)} />
          <Route path="/admin/events/:id/quizzes/:qid/qr" element={admin(<ProjectorQr />)} />
          <Route path="/admin/quizzes/:qid/results" element={admin(<QuizResults />)} />
        </Routes>
        </Suspense>
      </div>
    </>
  )
}
