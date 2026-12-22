import { render } from '@testing-library/react'
import axe from 'axe-core'
import type { ReactElement } from 'react'
import { MemoryRouter } from 'react-router'
import { AppRoutes } from '../AppRoutes'
import { I18nProvider } from '../i18n/I18nProvider'
import type { Language } from '../i18n/messages'

export function renderApp(route: string, language: Language = 'en') {
  return renderWith(<AppRoutes />, route, language)
}

export function renderWith(ui: ReactElement, route = '/', language: Language = 'en') {
  return render(
    <I18nProvider language={language}>
      <MemoryRouter initialEntries={[route]}>{ui}</MemoryRouter>
    </I18nProvider>,
  )
}

/**
 * Runs axe-core (the engine behind Lighthouse's accessibility audit) on the rendered DOM.
 * Colour contrast needs real layout, which jsdom lacks; it is checked by Playwright on day 9.
 */
export async function expectNoAxeViolations(container: Element): Promise<void> {
  const result = await axe.run(container, { rules: { 'color-contrast': { enabled: false } } })
  const summary = result.violations.map((v) => `${v.id}: ${v.help} (${v.nodes.map((n) => n.target.join(' ')).join(', ')})`)
  expect(summary).toEqual([])
}

/** A fetch Response with a JSON body. */
export function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })
}
