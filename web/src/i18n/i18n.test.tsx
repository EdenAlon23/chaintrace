import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { LanguageSwitch } from '../components/LanguageSwitch'
import { I18nProvider } from './I18nProvider'
import { en, he } from './messages'

function keys(value: object, prefix = ''): string[] {
  return Object.entries(value).flatMap(([key, child]) =>
    typeof child === 'object' && child !== null ? keys(child as object, `${prefix}${key}.`) : [`${prefix}${key}`],
  )
}

describe('i18n', () => {
  it('Hebrew has every English key and no empty strings', () => {
    expect(keys(he)).toEqual(keys(en))
    for (const key of keys(he)) {
      const text = key.split('.').reduce<unknown>((node, part) => (node as Record<string, unknown>)[part], he)
      expect(text, key).not.toBe('')
    }
  })

  it('switching language flips the document direction and language', async () => {
    render(
      <I18nProvider language="en">
        <LanguageSwitch />
      </I18nProvider>,
    )
    expect(document.documentElement).toHaveAttribute('dir', 'ltr')

    await userEvent.click(screen.getByRole('button', { name: 'עברית' }))
    expect(document.documentElement).toHaveAttribute('dir', 'rtl')
    expect(document.documentElement).toHaveAttribute('lang', 'he')
    expect(screen.getByRole('button', { name: 'עברית' })).toHaveAttribute('aria-pressed', 'true')
    expect(localStorage.getItem('chaintrace.language')).toBe('he')
  })
})
