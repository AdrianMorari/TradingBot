import { useEffect } from 'react'
import { marketStore, useMarket } from '../stores/market.ts'
export function useMarketRefresh() {
  const market = useMarket()
  useEffect(() => {
    void marketStore.loadSymbols()
    void marketStore.load()
    const timer = setInterval(() => { if (!document.hidden && !marketStore.getSnapshot().loading) void marketStore.load() }, 30000)
    return () => clearInterval(timer)
  }, [market.symbol, market.interval])
  return market
}
