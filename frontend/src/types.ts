// Shapes returned by the SCOPE API (mirror the backend DTOs).
export type FieldType = 'text' | 'textarea' | 'email' | 'phone' | 'number' | 'date' | 'select' | 'radio' | 'checkbox' | 'file' | 'image'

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
  ticketEnabled?: boolean
  paymentEnabled?: boolean
  paymentMethods?: string[]
  instaPayEnabled?: boolean
  walletEnabled?: boolean
  instaPayHandle?: string | null
  walletNumber?: string | null
  paymentInstructions?: string | null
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
  startsAt?: string | null
  place?: string | null
  paymentEnabled: boolean
  instaPayEnabled: boolean
  walletEnabled: boolean
  instaPayHandle: string | null
  walletNumber: string | null
  paymentInstructions: string | null
  paymentMethods?: { key: string; label: string; enabled: boolean }[]
  ticketEnabled?: boolean; ticketTagline?: string | null; ticketPostText?: string | null; ticketSponsor?: boolean
  fields: FormField[]
  packages: EventPackage[]
}

export interface AdminEventRow { id: number; name: string; logoUrl?: string | null; isOpen: boolean; registrations: number }
export type PaymentState = 'NotRequired' | 'Unpaid' | 'Submitted' | 'Confirmed' | 'Rejected' | 'CashAtDoor'
export interface MyQuiz {
  id: number; title: string; state: 'New' | 'InProgress' | 'Finished' | 'Exited'
  score?: number | null; percent?: number | null; rank?: number | null; participants?: number | null
}
export interface MyEventRow {
  eventId: number; name: string; description?: string | null; logoUrl?: string | null; status: RegistrationStatus
  ticketCode?: string | null; infoDate?: string | null; infoPlace?: string | null; infoMessage?: string | null
  paymentStatus: PaymentState; paymentAmount: number
  packageName?: string | null; packageDescription?: string | null; ticketEnabled?: boolean
  quizzes: MyQuiz[]
}
export interface MyRegistration {
  status: RegistrationStatus; packageId?: number | null; paymentMethod?: string | null
  paymentStatus: PaymentState; paymentReference?: string | null; hasPaymentProof: boolean; paymentAmount: number
  data: Record<string, string>
}

export type RegistrationStatus = 'Pending' | 'Accepted' | 'Rejected' | 'Waiting'
export interface RegistrationRow {
  id: number
  name: string
  email: string
  status: RegistrationStatus
  emailSent: boolean
  emailError?: string | null
  createdAt?: string
  packageId?: number | null
  paymentMethod?: string | null
  infoDate?: string | null
  infoPlace?: string | null
  infoMessage?: string | null
  ticketCode?: string | null
  data?: Record<string, string> | null
  quiz?: { exitCount: number; score: number; finished: boolean } | null
  paymentStatus: PaymentState
  paymentAmount: number
  paymentReference?: string | null
  hasPaymentProof: boolean
  paymentNote?: string | null
  paymentConfirmedAt?: string | null
}

export interface QuizQuestionDraft { id?: number; text: string; options: string[]; correctIndex: number; seconds: number; imageUrl?: string | null }
export interface QuizDraft { title: string; questions: QuizQuestionDraft[] }
export interface AdminQuiz extends QuizDraft { id: number; isOpen: boolean; hasAttempts: boolean; resultsPublished: boolean; publicCode?: string | null }
export interface Profile { name: string; email: string }
export interface QuizResultRow {
  name: string; email: string; state: 'NotTaken' | 'InProgress' | 'Exited' | 'Finished'
  rank: number | null; score: number | null; total: number; percent: number | null
  secondsTaken: number | null; leftAt: string | null; exitCount: number
}
export interface QuizResults {
  quizId: number; title: string; isOpen: boolean; resultsPublished: boolean
  questionCount: number; finishedCount: number; rows: QuizResultRow[]
}

export interface QuizState {
  finished: boolean
  total: number
  exitCount: number
  score?: number
  correct?: number
  wrong?: number
  unanswered?: number
  percent?: number
  secondsTaken?: number
  maxSeconds?: number
  rank?: number
  participants?: number
  exited?: boolean
  leftAt?: string | null
  index?: number
  secondsLeft?: number
  question?: { id: number; text: string; options: string[]; seconds: number; imageUrl?: string | null }
}

export interface MessageResponse { message: string }
export interface RegisterResult { message: string; paymentToken: string; paymentStatus: PaymentState; paymentAmount: number; ticketCode?: string | null }
export interface PaymentView {
  eventName: string; name: string; packageName: string; packageDescription?: string | null; amount: number; status: PaymentState
  method?: string | null; reference?: string | null; note?: string | null; hasProof: boolean
  instaPayEnabled?: boolean; walletEnabled?: boolean
  instaPayHandle?: string | null; walletNumber?: string | null; instructions?: string | null
  submittedAt?: string | null; confirmedAt?: string | null
}
export interface AuthResponse { token: string; role: 'Admin' | 'User' | 'Scanner'; email: string; name?: string }

export const errorMessage = (e: unknown): string => (e instanceof Error ? e.message : String(e))
