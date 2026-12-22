import { useCallback, useEffect, useMemo, useState, type ReactNode } from 'react'
import { I18nContext, type I18nValue } from './context'
import { dictionaries, directionOf, type Language } from './messages'

const STORAGE_KEY = 'chaintrace.language'

function initialLanguage(): Language {
  const saved = globalThis.localStorage?.getItem(STORAGE_KEY)
  if (saved === 'en' || saved === 'he') return saved
  return globalThis.navigator?.language?.toLowerCase().startsWith('he') ? 'he' : 'en'
}

export function I18nProvider({ children, language: forced }: { children: ReactNode; language?: Language }) {
  const [language, setLanguageState] = useState<Language>(forced ?? initialLanguage)

  const setLanguage = useCallback((next: Language) => {
    setLanguageState(next)
    // Only the language preference is stored; tokens never touch localStorage.
    globalThis.localStorage?.setItem(STORAGE_KEY, next)
  }, [])

  // The whole document flips: lang for screen readers and hyphenation, dir for layout.
  useEffect(() => {
    document.documentElement.lang = language
    document.documentElement.dir = directionOf(language)
  }, [language])

  const value = useMemo<I18nValue>(
    () => ({
      language,
      direction: directionOf(language),
      messages: dictionaries[language],
      setLanguage,
      format: (template, values) => template.replace(/\{(\w+)\}/g, (match, key: string) => String(values[key] ?? match)),
    }),
    [language, setLanguage],
  )

  return <I18nContext.Provider value={value}>{children}</I18nContext.Provider>
}
