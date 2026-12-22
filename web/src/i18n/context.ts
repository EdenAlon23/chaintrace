import { createContext } from 'react'
import type { Language, Messages } from './messages'

export interface I18nValue {
  language: Language
  direction: 'ltr' | 'rtl'
  messages: Messages
  setLanguage: (language: Language) => void
  /** Fills {placeholders}. Values are plain text: React escapes them when rendered. */
  format: (template: string, values: Record<string, string | number>) => string
}

export const I18nContext = createContext<I18nValue | null>(null)
