import { expect, test } from '@playwright/test'
const risk = { maxRiskPerTradePercent: 1, maxOpenPositions: 3, maxDailyLossPercent: 3, riskRewardRatio: 2, emergencyStop: false }
const candles = Array.from({ length: 240 }, (_, i) => {
  const openTime = new Date(Date.UTC(2025, 0, 1) + i * 3600000).toISOString()
  return { openTime, closeTime: new Date(Date.parse(openTime) + 3599999).toISOString(), open: 100 + i, high: 102 + i, low: 98 + i, close: 101 + i, volume: 1000, quoteVolume: 100000, numberOfTrades: 100 }
})
test.beforeEach(async ({ page, request }) => {
  await request.put('/api/settings', { data: risk })
  await request.post('/api/paper/reset')
  await page.route('**/api/market/**', route => route.fulfill({ json: route.request().url().includes('/symbols') ? ['BTCUSDT', 'ETHUSDT'] : {
    candles, markers: [], indicators: candles.map((c, i) => ({ timestamp: c.openTime, ema9: i >= 9 ? c.close - 4 : null, ema21: i >= 21 ? c.close - 10 : null })),
    ticker: { symbol: 'BTCUSDT', price: 340, priceChangePercent: 1.5, volume: 1000 },
    signal: { strategyName: 'trend-following', symbol: 'BTCUSDT', interval: '1h', action: 'Hold', price: 340, reason: 'No signal', createdAt: '' }
  } }))
  await page.route('**/api/strategies/evaluate', async route => {
    const body = route.request().postDataJSON()
    await route.fulfill({ json: { strategyName: body.strategyName, symbol: body.symbol, interval: body.interval, action: 'Hold', price: 340, reason: 'No signal', createdAt: '' } })
  })
})
test('dashboard chart, indicators, and all navigation pages render without runtime errors', async ({ page }) => {
  const errors: string[] = []
  page.on('pageerror', error => errors.push(error.message))
  await page.goto('/')
  await expect(page.locator('.chart canvas').first()).toBeVisible()
  await expect(page.getByText('$340', { exact: true })).toBeVisible()
  await page.getByRole('link', { name: 'Analysis', exact: true }).click()
  await expect(page.getByRole('heading', { name: /Market Analysis/ })).toBeVisible()
  await page.getByRole('link', { name: 'Strategies', exact: true }).click()
  await expect(page.locator('.strategy-card')).toHaveCount(3)
  await page.getByRole('link', { name: 'Backtesting', exact: true }).click()
  await expect(page.getByRole('button', { name: 'Run Backtest' })).toBeEnabled()
  await page.getByRole('link', { name: 'Settings', exact: true }).click()
  await expect(page.getByRole('button', { name: 'Save Risk Settings' })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Telegram Notifications' })).toBeVisible()
  await expect(page.getByText('BTCUSDT · 15m · EMA chart arrows', { exact: true })).toBeVisible()
  await page.getByRole('link', { name: 'Paper Trading', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Paper Order Ticket' })).toBeVisible()
  expect(errors).toEqual([])
})
test('risk settings persist across reload and emergency stop is reversible', async ({ page }) => {
  await page.goto('/settings')
  await page.getByLabel('Maximum open positions').fill('4')
  await page.getByLabel('Emergency stop: block new buys').click()
  await page.getByRole('button', { name: 'Save Risk Settings' }).click()
  await expect(page.getByRole('status')).toContainText('Risk settings saved')
  await page.reload()
  await expect(page.getByLabel('Maximum open positions')).toHaveValue('4')
  await expect(page.getByLabel('Emergency stop: block new buys')).toHaveAttribute('aria-checked', 'true')
})
test('paper entry and exit update the account and completed trade history', async ({ page }) => {
  await page.goto('/paper')
  await page.getByLabel('Quantity', { exact: true }).fill('1')
  await page.getByLabel('Execution Price', { exact: true }).fill('100')
  await page.getByLabel('Stop Loss', { exact: true }).fill('90')
  await page.getByRole('button', { name: 'Create Paper Order' }).click()
  await expect(page.getByRole('status')).toContainText('Buy 1 BTCUSDT')
  await page.getByLabel('Side', { exact: true }).selectOption('Sell')
  await page.getByLabel('Execution Price', { exact: true }).fill('110')
  await page.getByRole('button', { name: 'Create Paper Order' }).click()
  await expect(page.getByRole('status')).toContainText('Sell 1 BTCUSDT')
  await expect(page.getByText('No open paper positions.')).toBeVisible()
  await expect(page.locator('table').last().locator('tbody tr')).toHaveCount(2)
  await expect(page.locator('.metrics')).toContainText('$10009.73')
})
test('mobile dashboard fits the viewport', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 })
  await page.goto('/')
  await expect(page.locator('.chart canvas').first()).toBeVisible()
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
})

test('API validates requests and blocks changes from untrusted browser origins', async ({ request }) => {
  const telegram = await request.get('/api/notifications/telegram')
  expect(await telegram.json()).toEqual({ enabled: false, configured: false, symbol: 'BTCUSDT', interval: '15m', strategies: ['ema-cross'] })
  const invalid = await request.put('/api/settings', { data: { ...risk, maxRiskPerTradePercent: 0 } })
  expect(invalid.status()).toBe(400)
  expect((await invalid.json()).traceId).toBeTruthy()
  expect((await request.post('/api/strategies/evaluate', { data: { symbol: 'BTCUSDT', interval: '1h', strategyName: 'missing' } })).status()).toBe(400)
  expect((await request.get('/api/market/candles?symbol=BTCUSDT&interval=1h&limit=1001')).status()).toBe(400)
  expect((await request.post('/api/paper/order', { data: { symbol: 'BTCUSDT', side: 0, quantity: 1, price: 100, stopLoss: 90 } })).status()).toBe(400)
  expect((await request.post('/api/paper/order', { data: { symbol: 'BTCUSDT', side: 'Buy', quantity: 1, price: 100, stopLoss: 110 } })).status()).toBe(409)
  expect((await request.put('/api/settings', { headers: { Origin: 'https://untrusted.example' }, data: risk })).status()).toBe(403)
  expect((await request.post('/api/backtests/run', { data: { symbol: 'BTCUSDT', interval: '1h', strategyName: 'trend-following', initialBalance: 0, feePercent: 0, slippagePercent: 0 } })).status()).toBe(400)
})

test('backtest form displays the curve, period, trades, and metrics', async ({ page }) => {
  await page.route('**/api/backtests/run', route => route.fulfill({ json: {
    totalReturnPercent: 1, numberOfTrades: 1, winRate: 100, profitFactor: null, maxDrawdownPercent: 0.1, averageTrade: 100,
    dataStart: candles[220].openTime, dataEnd: candles[239].closeTime, candleCount: 240,
    equityCurve: [{ timestamp: candles[220].openTime, equity: 10000 }, { timestamp: candles[239].closeTime, equity: 10100 }],
    trades: [{ symbol: 'BTCUSDT', quantity: 1, entryPrice: 100, exitPrice: 200, pnl: 100, openedAt: candles[220].openTime, closedAt: candles[239].closeTime }]
  } }))
  await page.goto('/backtesting')
  await page.getByRole('button', { name: 'Run Backtest' }).click()
  await expect(page.getByRole('img', { name: 'Backtest equity curve' })).toBeVisible()
  await expect(page.getByText('N/A (no losses)')).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Completed Trades' })).toBeVisible()
})

test('mobile navigation opens, navigates, and closes the sidebar', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 })
  await page.goto('/')
  await page.getByRole('button', { name: 'Toggle navigation' }).click()
  await page.getByRole('link', { name: 'Settings', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Settings', exact: true })).toBeVisible()
  await expect(page.getByRole('link', { name: 'Settings', exact: true })).not.toBeVisible()
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
})

test('strategy signals create a populated paper-order draft', async ({ page }) => {
  await page.route('**/api/strategies/evaluate', async route => {
    const body = route.request().postDataJSON()
    await route.fulfill({ json: { strategyName: body.strategyName, symbol: body.symbol, interval: body.interval, action: 'Buy', price: 100, reason: 'Confirmed example', createdAt: new Date().toISOString() } })
  })
  await page.goto('/strategies')
  await page.getByRole('button', { name: 'Draft Paper Order' }).click()
  await expect(page.getByLabel('Execution Price', { exact: true })).toHaveValue('100')
  await expect(page.getByLabel('Stop Loss', { exact: true })).toHaveValue('98.5')
  await expect(page.getByRole('status')).toContainText('Draft loaded')
})

test('paper account reset requires confirmation and can be cancelled', async ({ page, request }) => {
  const buy = await request.post('/api/paper/order', { data: { symbol: 'BTCUSDT', side: 'Buy', quantity: 1, price: 100, stopLoss: 90 } })
  expect(buy.ok()).toBe(true)
  await page.goto('/paper')
  await expect(page.getByText('No open paper positions.')).not.toBeVisible()
  await page.getByRole('button', { name: 'Reset', exact: true }).click()
  await expect(page.getByRole('dialog', { name: 'Reset paper account?' })).toBeVisible()
  await page.getByRole('button', { name: 'Cancel', exact: true }).click()
  await expect(page.getByText('No open paper positions.')).not.toBeVisible()
  await page.getByRole('button', { name: 'Reset', exact: true }).click()
  await page.getByRole('button', { name: 'Reset account', exact: true }).click()
  await expect(page.getByRole('status')).toContainText('Paper account reset.')
  await expect(page.getByText('No open paper positions.')).toBeVisible()
})

test.describe('local chart and confirmation times', () => {
  test.use({ timezoneId: 'Europe/Chisinau' })
  test('shows the arrow direction even when the separate strategy disagrees', async ({ page }) => {
    const localCandles = ['2026-12-03T01:45:00Z', '2026-12-03T04:15:00Z'].map(openTime => ({
      openTime, closeTime: new Date(Date.parse(openTime) + 15 * 60000 - 1).toISOString(), open: 100, high: 102, low: 99, close: 101, volume: 1000, quoteVolume: 100000, numberOfTrades: 100
    }))
    await page.route('**/api/market/snapshot?**', route => route.fulfill({ json: {
      candles: localCandles, indicators: [],
      markers: [
        { timestamp: localCandles[0].openTime, confirmedAt: '2026-12-03T02:00:00Z', action: 'Buy' },
        { timestamp: localCandles[1].openTime, confirmedAt: '2026-12-03T04:30:00Z', action: 'Sell' }
      ],
      ticker: { symbol: 'BTCUSDT', price: 101, priceChangePercent: 1, volume: 1000 },
      signal: { strategyName: 'trend-following', symbol: 'BTCUSDT', interval: '15m', action: 'Hold', price: 101, reason: 'No signal', createdAt: '' }
    } }))
    await page.goto('/')
    await expect(page.locator('.chart-time-note')).toContainText('Europe/Chisinau')
    await expect(page.locator('.metrics')).toContainText('Latest Chart Arrow')
    await expect(page.locator('.metrics')).toContainText('Sell')
    await expect(page.locator('.dashboard-bottom').first()).toContainText('Red downward arrow')
    const sell = page.getByRole('row').filter({ hasText: 'Sell' })
    await expect(sell).toContainText('06:15')
    await expect(sell).toContainText('06:30')
    const buy = page.getByRole('row').filter({ hasText: 'Buy' })
    await expect(buy).toContainText('03:45')
    await expect(buy).toContainText('04:00')
  })
})
