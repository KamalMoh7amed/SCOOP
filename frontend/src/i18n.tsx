import { createContext, useContext, useEffect, useState, type ReactNode } from 'react'

export type Lang = 'en' | 'ar'

const AR: Record<string, string> = {
  'Events': 'الفعاليات', 'Admin': 'الإدارة', 'My events': 'فعالياتي', 'Log out': 'تسجيل الخروج', 'Log in': 'تسجيل الدخول',
  'Open events': 'الفعاليات المفتوحة', 'No events are open for registration right now.': 'لا توجد فعاليات مفتوحة للتسجيل حالياً.',
  'Register': 'سجّل', 'Name': 'الاسم', 'Email': 'البريد الإلكتروني', 'Password': 'كلمة المرور', 'Loading…': 'جارٍ التحميل…',
  'Choose…': 'اختر…', 'Package': 'الباقة', 'Payment method': 'طريقة الدفع', 'Submit': 'إرسال', 'Sending…': 'جارٍ الإرسال…',
  'Registration is closed': 'التسجيل مغلق', 'Forgot your password?': 'نسيت كلمة المرور؟',
  'Create your password': 'أنشئ كلمة المرور', 'Password (8+ characters, letters and digits)': 'كلمة المرور (8 أحرف على الأقل، حروف وأرقام)',
  'Repeat password': 'أعد كتابة كلمة المرور', 'Save and continue': 'حفظ ومتابعة', 'Passwords do not match': 'كلمتا المرور غير متطابقتين',
  'Password needs a letter and a digit': 'يجب أن تحتوي كلمة المرور على حرف ورقم',
  'Reset password': 'إعادة تعيين كلمة المرور', 'Send reset link': 'أرسل رابط إعادة التعيين',
  'No accepted events yet.': 'لا توجد فعاليات مقبولة بعد.', "You're in": 'تم قبولك', 'Open quiz': 'افتح الاختبار',
  'Quiz': 'الاختبار', 'Start': 'ابدأ', 'Next': 'التالي', 'Return': 'عودة',
  'The quiz runs in full screen. Leaving full screen or switching tabs is recorded and shown to the admin. Each question has a time limit; unanswered questions count as wrong.':
    'الاختبار يعمل بوضع ملء الشاشة. الخروج من ملء الشاشة أو تغيير التبويب يتم تسجيله ويظهر للمشرف. لكل سؤال وقت محدد، والأسئلة التي لا تُجاب تُحسب خطأ.',
  'You left full screen. This was recorded.': 'خرجت من ملء الشاشة. تم تسجيل ذلك.', 'Question': 'السؤال',
  'Quiz finished': 'انتهى الاختبار', 'Correct': 'صحيحة', 'Wrong': 'خاطئة', 'Unanswered': 'بدون إجابة', 'Full-screen exits recorded': 'مرات الخروج المسجلة',
  'New event': 'فعالية جديدة', 'Edit event': 'تعديل الفعالية', 'Description': 'الوصف', 'Logo URL': 'رابط الشعار',
  'Registration deadline (optional)': 'آخر موعد للتسجيل (اختياري)', 'Capacity (optional)': 'العدد الأقصى (اختياري)', 'Open for registration': 'مفتوح للتسجيل',
  'Registration fields': 'حقول التسجيل', 'Field': 'حقل', 'Name and email are always collected.': 'الاسم والبريد الإلكتروني مطلوبان دائماً.',
  'Label': 'العنوان', 'Options, comma separated': 'الخيارات مفصولة بفواصل', 'Required': 'إجباري', 'Packages': 'الباقات', 'Price': 'السعر',
  'Acceptance email': 'رسالة القبول', 'Subject': 'الموضوع', 'Message (the event logo is added automatically)': 'نص الرسالة (يضاف شعار الفعالية تلقائياً)', 'Save': 'حفظ',
  'Registrations': 'المسجلون', 'Edit': 'تعديل', 'New event ': 'فعالية جديدة', 'Export CSV': 'تصدير CSV', 'Accept pending by rule:': 'قبول المعلّقين حسب قاعدة:',
  'First N': 'أول N', 'Field equals': 'قيمة حقل', 'All': 'الكل', 'Accept': 'قبول', 'Value': 'القيمة', 'Status': 'الحالة', 'Quiz exits': 'مرات الخروج', 'Details': 'التفاصيل',
  'Pending': 'معلّق', 'Accepted': 'مقبول', 'Rejected': 'مرفوض', 'email failed': 'فشل الإرسال',
  'Title': 'العنوان', 'Question text': 'نص السؤال', 'Option': 'خيار', 'Seconds': 'الثواني', 'Save quiz': 'حفظ الاختبار',
  'Language': 'العربية',
}

type Ctx = { lang: Lang; setLang: (l: Lang) => void; t: (s: string) => string }
const C = createContext<Ctx>({ lang: 'en', setLang: () => {}, t: s => s })

export function I18nProvider({ children }: { children: ReactNode }) {
  const [lang, setLang] = useState<Lang>((localStorage.getItem('scope.lang') as Lang) || 'en')
  useEffect(() => {
    localStorage.setItem('scope.lang', lang)
    document.documentElement.lang = lang
    document.documentElement.dir = lang === 'ar' ? 'rtl' : 'ltr'
  }, [lang])
  const t = (s: string) => (lang === 'ar' ? AR[s] ?? s : s)
  return <C.Provider value={{ lang, setLang, t }}>{children}</C.Provider>
}
export const useI18n = () => useContext(C)
export const useT = () => useContext(C).t
