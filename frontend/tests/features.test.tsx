import { beforeEach, expect, it, vi } from 'vitest'
import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import Settings from '../src/pages/Settings.tsx'
import Backtesting from '../src/pages/Backtesting.tsx'
import PaperTrading from '../src/pages/PaperTrading.tsx'
import { BacktestApi, NotificationApi, PaperApi, SettingsApi, StrategyApi } from '../src/api/client.ts'
vi.mock('../src/hooks/useMarketHub.ts', () => ({ useMarketHub: () => ({ connected: true }) }))
const risk = { maxRiskPerTradePercent: 1, maxOpenPositions: 3, maxDailyLossPercent: 3, riskRewardRatio: 2, emergencyStop: false }
beforeEach(() => {
  localStorage.clear()
  vi.spyOn(NotificationApi, 'telegram').mockResolvedValue({ enabled: false, configured: false, symbol: 'BTCUSDT', interval: '15m', strategies: ['ema-cross'] })
})
it('saves edited risk settings and displays Telegram status', async () => {
  vi.spyOn(SettingsApi, 'get').mockResolvedValue({ binanceTestnetEnabled: true, marketDataTestnetEnabled: false, realTradingEnabled: false, binanceKeysConfigured: false, risk, disclaimer: '' })
  const save = vi.spyOn(SettingsApi, 'save').mockResolvedValue({ ...risk, maxOpenPositions: 4 })
  render(<Settings />)
  const input = await screen.findByLabelText('Maximum open positions')
  fireEvent.change(input, { target: { value: '4' } })
  fireEvent.submit(input.closest('form')!)
  await waitFor(() => expect(save).toHaveBeenCalledWith(expect.objectContaining({ maxOpenPositions: 4 })))
  expect(await screen.findByText(/Risk settings saved/)).toBeVisible()
  expect(screen.getByText('Telegram Notifications')).toBeVisible()
  expect(screen.getByText('BTCUSDT · 15m · EMA chart arrows')).toBeVisible()
})
it('shows backtest failures and enables the form again', async () => {
  vi.spyOn(StrategyApi, 'list').mockResolvedValue([{ name: 'trend-following', description: '' }])
  vi.spyOn(BacktestApi, 'run').mockRejectedValue(new Error('Invalid range'))
  render(<Backtesting />)
  await waitFor(() => expect(screen.getByRole('button', { name: 'Run Backtest' })).toBeEnabled())
  fireEvent.submit(screen.getByLabelText('Symbol').closest('form')!)
  expect(await screen.findByRole('alert')).toHaveTextContent('Invalid range')
  expect(screen.getByRole('button', { name: 'Run Backtest' })).toBeEnabled()
})
it('survives a corrupt draft and sends string order sides', async () => {
  localStorage.setItem('paper-order-draft', '{bad json')
  vi.spyOn(PaperApi, 'account').mockResolvedValue({ cashBalance: 10000, equity: 10000, dailyRealizedPnl: 0 })
  vi.spyOn(PaperApi, 'positions').mockResolvedValue([])
  vi.spyOn(PaperApi, 'trades').mockResolvedValue([])
  const order = vi.spyOn(PaperApi, 'order').mockResolvedValue({ id: 1, symbol: 'BTCUSDT', side: 'Buy', quantity: 1, price: 100, fee: .1, realizedPnl: 0, createdAt: '' })
  render(<PaperTrading />)
  expect(await screen.findByRole('alert')).toHaveTextContent('saved order draft is invalid')
  fireEvent.change(screen.getByLabelText('Execution Price'), { target: { value: '100' } })
  fireEvent.change(screen.getByLabelText('Stop Loss'), { target: { value: '90' } })
  fireEvent.submit(screen.getByLabelText('Execution Price').closest('form')!)
  await waitFor(() => expect(order).toHaveBeenCalledWith(expect.objectContaining({ side: 'Buy', price: 100, stopLoss: 90 })))
})
it('keeps decimal fees editable in the Glisse number field', async () => {
  const user = userEvent.setup()
  vi.spyOn(StrategyApi, 'list').mockResolvedValue([{ name: 'trend-following', description: '' }])
  const run = vi.spyOn(BacktestApi, 'run').mockRejectedValue(new Error('done'))
  render(<Backtesting />)
  const input = screen.getByLabelText('Fee (%) per fill')
  await user.clear(input)
  await user.type(input, '0.25')
  await user.tab()
  fireEvent.submit(input.closest('form')!)
  await waitFor(() => expect(run).toHaveBeenCalledWith(expect.objectContaining({ feePercent: .25 })))
})
