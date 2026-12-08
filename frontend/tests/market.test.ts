import { describe, expect, it, vi } from 'vitest'
import { MarketApi } from '../src/api/client.ts'
import { createMarketStore } from '../src/stores/market.ts'
import { normalizeSymbol } from '../src/utils/symbol.ts'
import type { MarketSnapshot } from '../src/types/index.ts'
const snapshot = (symbol: string): MarketSnapshot => ({ candles: [], markers: [], indicators: [], ticker: { symbol, price: 100, priceChangePercent: 0, volume: 1 }, signal: { symbol, interval: '15m', strategyName: 'trend-following', action: 'Hold', price: 100, reason: '', createdAt: '' } })
describe('pair entry', () => {
  it.each([['btc', 'BTCUSDT'], [' ETH ', 'ETHUSDT'], ['BTCUSDT', 'BTCUSDT'], ['ETHBTC', 'ETHBTC'], ['bnb', 'BNBUSDT']])('%s becomes %s', (input, expected) => expect(normalizeSymbol(input)).toBe(expected))
  it.each(['', ' ', '<script>', 'BTC/USDT'])('rejects %s', value => expect(() => normalizeSymbol(value)).toThrow())
})
describe('market loading', () => {
  it('discards an older request that finishes after switching pairs', async () => {
    let resolveFirst!: (value: MarketSnapshot) => void
    vi.spyOn(MarketApi, 'snapshot').mockImplementationOnce(() => new Promise(resolve => { resolveFirst = resolve })).mockResolvedValueOnce(snapshot('ETHUSDT'))
    const store = createMarketStore()
    const first = store.load()
    store.setSymbol('ETHUSDT')
    await store.load()
    resolveFirst(snapshot('BTCUSDT'))
    await first
    expect(store.getSnapshot().snapshot?.ticker.symbol).toBe('ETHUSDT')
    expect(store.getSnapshot().loading).toBe(false)
  })
  it('clears old data when a new pair fails and shows an error', async () => {
    vi.spyOn(MarketApi, 'snapshot').mockResolvedValueOnce(snapshot('BTCUSDT')).mockRejectedValueOnce(new Error('Unavailable'))
    const store = createMarketStore()
    await store.load()
    store.setSymbol('ETHUSDT')
    await store.load()
    expect(store.getSnapshot().snapshot).toBeNull()
    expect(store.getSnapshot().error).toBe('Unavailable')
    expect(store.getSnapshot().loading).toBe(false)
  })
})
