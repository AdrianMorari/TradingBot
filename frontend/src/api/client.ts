import type { BacktestRequest, BacktestResult, Candle, IndicatorSnapshot, MarketSnapshot, OrderRequest, PaperAccount, PaperPosition, PaperTrade, RiskOptions, Settings, StrategyDescriptor, StrategySignal, TelegramStatus, Ticker } from '../types/index.ts'

import { backendUrl } from './urls.ts'

export class ApiError extends Error {
  constructor(message: string, public readonly status: number) { super(message) }
}

export function errorMessage(error: unknown): string {
  return error instanceof Error ? error.message : 'The request failed. Try again.'
}

async function request<T>(path: string, body?: unknown, method = 'GET'): Promise<T> {
  try {
    const response = await fetch(backendUrl(`/api${path}`), {
      method, headers: body === undefined ? undefined : { 'Content-Type': 'application/json' },
      body: body === undefined ? undefined : JSON.stringify(body), signal: AbortSignal.timeout(60000)
    })
    if (!response.ok) {
      const problem = await response.json().catch(() => null)
      throw new ApiError(problem?.error ?? problem?.title ?? `Request failed (HTTP ${response.status}).`, response.status)
    }
    return response.status === 204 ? undefined as T : await response.json() as T
  } catch (error) {
    if (error instanceof DOMException && error.name === 'TimeoutError') throw new Error('The request timed out. Refresh account history before submitting an order again.')
    throw error
  }
}
const query = (params: Record<string, string | number>) => new URLSearchParams(Object.entries(params).map(([key, value]) => [key, String(value)]))
export const MarketApi = {
  symbols: () => request<string[]>('/market/symbols'),
  candles: (symbol: string, interval: string, limit = 500) => request<Candle[]>(`/market/candles?${query({ symbol, interval, limit })}`),
  ticker: (symbol: string) => request<Ticker>(`/market/ticker?${query({ symbol })}`),
  snapshot: (symbol: string, interval: string) => request<MarketSnapshot>(`/market/snapshot?${query({ symbol, interval })}`)
}
export const IndicatorApi = {
  get: async (symbol: string, interval: string) => (await request<{ points: IndicatorSnapshot[] }>(`/indicators?${query({ symbol, interval })}`)).points
}
export const StrategyApi = {
  list: () => request<StrategyDescriptor[]>('/strategies'),
  evaluate: (symbol: string, interval: string, strategyName: string, limit = 500) => request<StrategySignal>('/strategies/evaluate', { symbol, interval, strategyName, limit }, 'POST')
}
export const BacktestApi = { run: (body: BacktestRequest) => request<BacktestResult>('/backtests/run', body, 'POST') }
export const PaperApi = {
  account: () => request<PaperAccount>('/paper/account'),
  positions: () => request<PaperPosition[]>('/paper/positions'),
  trades: () => request<PaperTrade[]>('/paper/trades'),
  order: (body: OrderRequest) => request<PaperTrade>('/paper/order', body, 'POST'),
  reset: () => request<void>('/paper/reset', {}, 'POST')
}
export const SettingsApi = {
  get: () => request<Settings>('/settings'),
  save: (risk: RiskOptions) => request<RiskOptions>('/settings', risk, 'PUT')
}

export const NotificationApi = { telegram: () => request<TelegramStatus>('/notifications/telegram') }
