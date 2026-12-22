import { render, screen } from '@testing-library/react'
import App from './App'
import { resetAuthForTests } from './services/authService'
import { json } from './test/render'

afterEach(() => vi.restoreAllMocks())

it('restores no session without a refresh cookie and asks to sign in', async () => {
  resetAuthForTests()
  vi.spyOn(globalThis, 'fetch').mockResolvedValue(json({ title: 'Invalid' }, 401))
  render(<App />)
  expect(await screen.findByRole('heading', { level: 1, name: /Sign in|התחברות/ })).toBeInTheDocument()
})
