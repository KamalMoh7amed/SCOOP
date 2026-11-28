// Shapes returned by the SCOPE API (mirror the backend DTOs).
export type FieldType = 'text' | 'email' | 'phone' | 'number' | 'select' | 'file' | 'image'

export interface FormField {
  key: string
  label: string
  type: FieldType
  options?: string | null
  required: boolean
  order?: number
}

export interface EventPackage {
  id?: number
  name: string
  description?: string | null
  price: number | string
}

export interface PublicEvent {
  id: number
  name: string
  description?: string | null
  logoUrl?: string | null
  isOpen: boolean
  registrationDeadline?: string | null
  capacity?: number | null
  fields: FormField[]
  packages: EventPackage[]
}

/** Editable event as sent to / returned from the admin endpoints. */
export interface EventDraft {
  name: string
  description: string | null
  logoUrl: string | null
  isOpen: boolean
  acceptanceSubject: string
  acceptanceBody: string
  registrationDeadline: string | null
  capacity: number | null
  fields: FormField[]
  packages: EventPackage[]
}

export interface AdminEventRow { id: number; name: string; logoUrl?: string | null; isOpen: boolean; registrations: number }
export interface MyEventRow { eventId: number; name: string; logoUrl?: string | null; hasQuiz: boolean }

export type RegistrationStatus = 'Pending' | 'Accepted' | 'Rejected'
export interface RegistrationRow {
  id: number
  name: string
  email: string
  status: RegistrationStatus
  emailSent: boolean
  emailError?: string | null
  data?: Record<string, string> | null
  quiz?: { exitCount: number; score: number; finished: boolean } | null
}

export interface QuizQuestionDraft { text: string; options: string[]; correctIndex: number; seconds: number }
export interface QuizDraft { title: string; questions: QuizQuestionDraft[] }

export interface QuizState {
  finished: boolean
  total: number
  exitCount: number
  score?: number
  correct?: number
  wrong?: number
  unanswered?: number
  percent?: number
  index?: number
  secondsLeft?: number
  question?: { id: number; text: string; options: string[]; seconds: number }
}

export interface MessageResponse { message: string }
export interface AuthResponse { token: string; role: 'Admin' | 'User'; email: string }

export const errorMessage = (e: unknown): string => (e instanceof Error ? e.message : String(e))
