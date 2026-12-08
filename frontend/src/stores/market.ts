import { useSyncExternalStore } from 'react'
import { errorMessage, MarketApi } from '../api/client.ts'
import { normalizeSymbol } from '../utils/symbol.ts'
import type { MarketSnapshot } from '../types/index.ts'

type MarketState = {
  symbol: string; interval: string; symbols: string[]; snapshot: MarketSnapshot | null;
  loading: boolean; error: string; loadedContext: string; updatedAt: Date | null
}
export function createMarketStore() {
  let state: MarketState = { symbol: 'BTCUSDT', interval: '15m', symbols: ['BTCUSDT', 'ETHUSDT'], snapshot: null, loading: false, error: '', loadedContext: '', updatedAt: null }
  let requestId = 0
  const listeners = new Set<() => void>()
  const patch = (value: Partial<MarketState>) => { state = { ...state, ...value }; listeners.forEach(listener => listener()) }
  const getSnapshot = () => state
  const subscribe = (listener: () => void) => { listeners.add(listener); return () => { listeners.delete(listener) } }
  const actions = {
    setSymbol(symbol: string) { requestId++; patch({ symbol, symbols: [...new Set([symbol, ...state.symbols])], snapshot: null, loading: false }) },
    setInterval(interval: string) { requestId++; patch({ interval, snapshot: null, loading: false }) },
    async applyCustomSymbol(input: string) {
      try {
        const symbol = normalizeSymbol(input)
        actions.setSymbol(symbol)
        patch({ symbols: [...new Set([symbol, ...state.symbols])] })
        await actions.load()
      } catch (error) { patch({ error: errorMessage(error) }) }
    },
    async load() {
      const id = ++requestId
      const { symbol, interval } = state
      const context = `${symbol}:${interval}`
      patch({ loading: true, error: '', ...(context !== state.loadedContext ? { snapshot: null } : {}) })
      try {
        const snapshot = await MarketApi.snapshot(symbol, interval)
        if (id !== requestId) return
        patch({ snapshot, loadedContext: context, updatedAt: new Date() })
      } catch (error) { if (id === requestId) patch({ error: errorMessage(error) }) }
      finally { if (id === requestId) patch({ loading: false }) }
    },
    async loadSymbols() {
      try { patch({ symbols: [...new Set([state.symbol, ...await MarketApi.symbols()])] }) }
      catch { /* Defaults and custom pair entry remain available. */ }
    },
    setSignal(signal: MarketSnapshot['signal']) {
      if (state.snapshot && signal.symbol === state.symbol && signal.interval === state.interval && signal.strategyName === 'trend-following')
        patch({ snapshot: { ...state.snapshot, signal } })
    }
  }
  return { getSnapshot, subscribe, ...actions }
}
export const marketStore = createMarketStore()
export function useMarket() {
  return { ...useSyncExternalStore(marketStore.subscribe, marketStore.getSnapshot), ...marketStore }
}
