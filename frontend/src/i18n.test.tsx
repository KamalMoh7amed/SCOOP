import { render, screen, fireEvent } from '@testing-library/react'
import { I18nProvider, useI18n } from './i18n'

function Probe() {
  const { t, lang, setLang } = useI18n()
  return <button onClick={() => setLang(lang === 'ar' ? 'en' : 'ar')}>{t('Open events')}</button>
}

it('switches language and text direction', () => {
  render(<I18nProvider><Probe /></I18nProvider>)
  expect(document.documentElement.dir).toBe('ltr')
  fireEvent.click(screen.getByText('Open events'))
  expect(screen.getByText('الفعاليات المفتوحة')).toBeInTheDocument()
  expect(document.documentElement.dir).toBe('rtl')
  expect(document.documentElement.lang).toBe('ar')
})
