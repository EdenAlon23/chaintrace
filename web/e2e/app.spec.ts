import { readFileSync } from 'node:fs'
import { createRequire } from 'node:module'
import { expect, test, type Browser, type Page } from '@playwright/test'

const EMAIL = process.env['E2E_EMAIL'] ?? 'admin@local.test'
const PASSWORD = process.env['E2E_PASSWORD'] ?? ''
const axeSource = readFileSync(createRequire(import.meta.url).resolve('axe-core/axe.min.js'), 'utf8')

test.skip(PASSWORD === '', 'Set E2E_PASSWORD (and E2E_EMAIL) for an account on the API under test.')

/** Every CSP violation the page reports, collected before any app code runs. */
async function watchCsp(page: Page): Promise<string[]> {
  const violations: string[] = []
  await page.exposeFunction('__reportCsp', (text: string) => violations.push(text))
  await page.addInitScript(() => {
    document.addEventListener('securitypolicyviolation', (event) => {
      void (window as unknown as { __reportCsp: (t: string) => void }).__reportCsp(`${event.violatedDirective} ${event.blockedURI}`)
    })
  })
  return violations
}

/** axe-core with colour contrast on: real layout and real colours, unlike jsdom. */
async function expectAccessible(page: Page) {
  // evaluate() runs through the DevTools protocol, so the page's CSP does not block axe itself.
  await page.evaluate(axeSource)
  const violations = await page.evaluate(async () => {
    const axe = (window as unknown as { axe: { run: (c: Document) => Promise<{ violations: { id: string; nodes: { target: string[] }[] }[] }> } }).axe
    const result = await axe.run(document)
    return result.violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(' ')).join(', ')}`)
  })
  expect(violations).toEqual([])
}

async function signIn(page: Page) {
  await page.goto('/login')
  await page.getByLabel('Email').fill(EMAIL)
  await page.getByLabel('Password').fill(PASSWORD)
  await page.getByRole('button', { name: 'Sign in' }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Lookup' })).toBeVisible()
}

async function newSignedInPage(browser: Browser, colorScheme: 'light' | 'dark' = 'light') {
  const context = await browser.newContext({ colorScheme })
  const page = await context.newPage()
  const csp = await watchCsp(page)
  await signIn(page)
  return { context, page, csp }
}

test('case file: open, note, correction, edit, and a refused stale overwrite', async ({ browser }) => {
  const { page, csp } = await newSignedInPage(browser)
  await page.getByRole('link', { name: 'Cases' }).click()
  await expectAccessible(page)

  const title = `E2E case ${Date.now()}`
  await page.getByLabel('Title').fill(title)
  await page.getByLabel('Description').fill('Opened by the Playwright end-to-end test.')
  await page.getByRole('button', { name: 'Open case' }).click()
  await expect(page.getByRole('heading', { level: 1 })).toContainText(title)
  const caseUrl = page.url()

  await page.getByLabel('New note').fill('First observation.')
  await page.getByRole('button', { name: 'Add note' }).click()
  await expect(page.getByText('First observation.')).toBeVisible()
  await page.getByRole('button', { name: 'Write a correction' }).click()
  await page.getByLabel('Correction to the note above').fill('Correction: second observation.')
  await page.getByRole('button', { name: 'Add note' }).click()
  await expect(page.getByRole('link', { name: 'Correction of an earlier note' })).toBeVisible()
  await expectAccessible(page)

  // A colleague (another session) saves first; our older edit must be refused, not merged.
  const other = await newSignedInPage(browser)
  await page.getByRole('button', { name: 'Edit details' }).click()
  await other.page.goto(caseUrl)
  await other.page.getByRole('button', { name: 'Edit details' }).click()
  await other.page.getByLabel('Title').fill(`${title} (renamed)`)
  await other.page.getByRole('button', { name: 'Save' }).click()
  await expect(other.page.getByRole('heading', { level: 1 })).toContainText('(renamed)')

  await page.getByLabel('Title').fill(`${title} (my edit)`)
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.getByRole('alert')).toContainText('Someone else changed this case')
  await expect(page.getByRole('heading', { level: 1 })).toContainText('(renamed)')

  await page.reload() // the in-memory token is gone; the refresh cookie restores the session
  await expect(page.getByRole('heading', { level: 1 })).toContainText('(renamed)')
  expect(csp).toEqual([])
  await other.context.close()
})

test('report: issue a Hebrew PDF, download it hash-checked, and verify the file by its hash', async ({ browser }) => {
  const { page, csp } = await newSignedInPage(browser)
  await page.getByRole('link', { name: 'Cases' }).click()
  await page.getByLabel('Title').fill(`E2E report ${Date.now()}`)
  await page.getByLabel('Description').fill('תיאור בעברית ובאנגלית.')
  await page.getByRole('button', { name: 'Open case' }).click()
  await page.getByLabel('New note').fill('Observation to be reported.')
  await page.getByRole('button', { name: 'Add note' }).click()
  await expect(page.getByText('Observation to be reported.')).toBeVisible()

  const reports = page.getByRole('region', { name: 'Reports' })
  await reports.getByLabel('Report language').selectOption('he')
  await reports.getByRole('button', { name: 'Generate report' }).click()
  await expect(reports.getByRole('button', { name: 'Download PDF' })).toBeVisible()
  await reports.getByRole('button', { name: 'Verify' }).click()
  await expect(reports.getByText(/^Valid:/)).toBeVisible()
  await expectAccessible(page)

  const [download] = await Promise.all([page.waitForEvent('download'), reports.getByRole('button', { name: 'Download PDF' }).click()])
  const file = await download.path()
  expect(download.suggestedFilename()).toMatch(/^chaintrace-report-[0-9a-f]{64}\.pdf$/)

  await page.getByRole('link', { name: 'Verify a PDF' }).click()
  await page.getByLabel('Report PDF').setInputFiles(file)
  await expect(page.getByText(/This exact file was issued by ChainTrace/)).toBeVisible()
  await page.getByRole('button', { name: 'Verify' }).click()
  await expect(page.getByText(/^Valid:/)).toBeVisible()
  await expectAccessible(page)
  expect(csp).toEqual([])
})

/**
 * SYNTHETIC graph for the renderer and performance check: 150 addresses, 300 transfers, three
 * rings. The trace endpoints are stubbed because recorded Etherscan data is not available here
 * yet; everything else (auth, cases) is the real API.
 */
function syntheticGraph(nodes = 150, edges = 300) {
  const address = (i: number) => '0x' + i.toString(16).padStart(40, '0')
  const depth = (i: number) => (i === 0 ? 0 : i <= 25 ? 1 : 2)
  const list = Array.from({ length: nodes }, (_, i) => ({ address: address(i), depth: depth(i), isContract: i % 17 === 0 ? true : false }))
  const links = Array.from({ length: edges }, (_, i) => {
    const to = 1 + (i % (nodes - 1))
    const from = to <= 25 ? 0 : 1 + (to % 25)
    return {
      id: i + 1,
      from: address(from),
      to: address(to),
      kind: i % 3 === 0 ? 'Erc20' : 'Native',
      position: i % 3 === 0 ? `log:${i}` : 'native',
      txHash: '0x' + (i + 1).toString(16).padStart(64, '0'),
      blockNumber: 19_000_000 + i,
      blockTime: new Date(Date.UTC(2026, 0, 1, 0, i)).toISOString(),
      tokenContract: i % 3 === 0 ? address(9999) : null,
      symbol: i % 3 === 0 ? 'USDT' : null,
      decimals: i % 3 === 0 ? 6 : null,
      amountRaw: String(1_000_000 * (i + 1)),
      evidence: [],
    }
  })
  return { nodes: list, edges: links }
}

test('trace graph renders 150 nodes under the real CSP and stays responsive', async ({ browser }) => {
  const { page, csp } = await newSignedInPage(browser, 'dark')
  const graph = syntheticGraph()
  const job = { id: 'e2e-trace', seedType: 'Address', seed: graph.nodes[0]!.address, maxDepth: 2, fanoutCap: 25, fromBlock: null, toBlock: null, status: 'Completed', attempts: 1, addressesExpanded: 26, isPartial: true, error: null, createdAt: new Date().toISOString(), startedAt: null, finishedAt: null }
  await page.route('**/api/v1/traces/e2e-trace', (route) => route.fulfill({ json: job }))
  await page.route('**/api/v1/traces/e2e-trace/graph', (route) => route.fulfill({ json: { traceId: job.id, status: 'Completed', isPartial: true, ...graph } }))

  const started = Date.now()
  await page.goto('/traces/e2e-trace')
  const canvas = page.getByRole('img', { name: /150 addresses, 300 transfers/ })
  await expect(canvas.locator('canvas').first()).toBeVisible()
  const renderMs = Date.now() - started
  await page.screenshot({ path: 'e2e/output/trace-graph-dark.png' })

  // Pan and zoom, then measure how long the main thread is blocked.
  const box = (await canvas.boundingBox())!
  await page.mouse.move(box.x + box.width / 2, box.y + box.height / 2)
  for (let i = 0; i < 5; i++) await page.mouse.wheel(0, -200)
  await page.mouse.down()
  await page.mouse.move(box.x + box.width / 2 + 120, box.y + box.height / 2 + 60, { steps: 10 })
  await page.mouse.up()
  const frameMs = await page.evaluate(
    () => new Promise<number>((resolve) => {
      const start = performance.now()
      requestAnimationFrame(() => requestAnimationFrame(() => resolve(performance.now() - start)))
    }),
  )

  const selectStart = Date.now()
  await page.getByRole('table', { name: 'Transfers found by this trace' }).getByRole('button', { name: 'Details' }).nth(3).click()
  await expect(page.getByRole('heading', { name: 'Selected transfer' })).toBeVisible()
  const selectMs = Date.now() - selectStart

  console.log(`150 nodes / 300 edges: first render ${renderMs} ms, two frames after pan/zoom ${frameMs.toFixed(1)} ms, select ${selectMs} ms`)
  expect(renderMs).toBeLessThan(5_000)
  expect(frameMs).toBeLessThan(200)
  expect(selectMs).toBeLessThan(1_000)
  await expect(page.getByText(/Partial: at least one address/)).toBeVisible()
  await expectAccessible(page)
  expect(csp).toEqual([])
})

test('Hebrew layout is right-to-left and keeps hex values left-to-right', async ({ browser }) => {
  const { page, csp } = await newSignedInPage(browser)
  await page.getByRole('button', { name: 'עברית' }).click()
  await expect(page.locator('html')).toHaveAttribute('dir', 'rtl')
  await page.getByRole('link', { name: 'תיקים' }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'תיקים' })).toBeVisible()
  await expectAccessible(page)
  await page.screenshot({ path: 'e2e/output/cases-he.png', fullPage: true })
  expect(csp).toEqual([])
})
