import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { resetAuthForTests } from '../services/authService'
import { expectNoAxeViolations, json, renderApp } from '../test/render'

const USER = { id: 'u', email: 'dana@example.test', displayName: 'Dana', role: 'Investigator' }

describe('LoginPage', () => {
  beforeEach(() => resetAuthForTests())
  afterEach(() => vi.restoreAllMocks())

  it('shows field errors without calling the server', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch')
    renderApp('/login')

    await userEvent.type(screen.getByLabelText('Email'), 'nope')
    await userEvent.type(screen.getByLabelText('Password'), 'short')
    await userEvent.click(screen.getByRole('button', { name: 'Sign in' }))

    expect(screen.getByLabelText('Email')).toHaveAccessibleDescription('Enter a valid email address.')
    expect(screen.getByLabelText('Password')).toHaveAttribute('aria-invalid', 'true')
    expect(fetchMock).not.toHaveBeenCalled()
  })

  it('works with the keyboard alone and lands on the page it came from', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(
      json({ accessToken: 't', expiresAt: new Date(Date.now() + 600_000).toISOString(), user: USER }),
    )
    renderApp('/login?next=%2Flookup%3Fq%3D0x1')
    const user = userEvent.setup()

    await user.tab() // skip link
    await user.tab() // language: Hebrew
    await user.tab() // language: English
    await user.tab()
    expect(screen.getByLabelText('Email')).toHaveFocus()
    await user.keyboard('dana@example.test')
    await user.tab()
    await user.keyboard('correct horse battery{Enter}')

    expect(await screen.findByRole('heading', { level: 1, name: 'Lookup' })).toBeInTheDocument()
    expect(screen.getByLabelText('Address or transaction hash')).toHaveValue('0x1')
  })

  it('reports wrong credentials without saying which part was wrong', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(json({ title: 'Invalid' }, 401))
    renderApp('/login')
    await userEvent.type(screen.getByLabelText('Email'), 'dana@example.test')
    await userEvent.type(screen.getByLabelText('Password'), 'wrong password here')
    await userEvent.click(screen.getByRole('button', { name: 'Sign in' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Email or password is incorrect')
  })

  it.each(['en', 'he'] as const)('has no axe violations (%s)', async (language) => {
    const { container } = renderApp('/login', language)
    await waitFor(() => expect(container.querySelector('form')).not.toBeNull())
    await expectNoAxeViolations(container)
  })
})
