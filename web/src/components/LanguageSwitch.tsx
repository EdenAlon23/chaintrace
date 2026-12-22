import { useI18n } from '../i18n/useI18n'
import type { Language } from '../i18n/messages'

const LANGUAGES: Language[] = ['he', 'en']

export function LanguageSwitch() {
  const { language, setLanguage, messages } = useI18n()
  return (
    <div className="language-switch" role="group" aria-label={messages.language.label}>
      {LANGUAGES.map((option) => (
        <button
          key={option}
          type="button"
          lang={option}
          className="chip"
          aria-pressed={language === option}
          onClick={() => setLanguage(option)}
        >
          {messages.language[option]}
        </button>
      ))}
    </div>
  )
}
