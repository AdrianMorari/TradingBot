import { useMarketRefresh } from '../hooks/useMarketRefresh.ts'
import { Notice, PageHeading, Panel } from '../components/ui.tsx'
import CandleChart from '../components/CandleChart.tsx'
export default function MarketAnalysis() {
  const market = useMarketRefresh(), points = market.snapshot?.indicators ?? [], latest = points.at(-1)
  const values = [ ['EMA 9', latest?.ema9], ['EMA 21', latest?.ema21], ['EMA 50', latest?.ema50], ['EMA 200', latest?.ema200], ['RSI 14', latest?.rsi14], ['MACD', latest?.macd], ['MACD signal', latest?.macdSignal], ['ATR 14', latest?.atr14], ['VWAP', latest?.vwap], ['Stochastic RSI', latest?.stochRsi] ] as const
  return <><PageHeading title={`Market Analysis · ${market.symbol}`} description={`A closer look at price structure and momentum on the ${market.interval} interval.`} /><Notice error={market.error} /><div className="page-grid"><Panel title="Price & moving averages"><CandleChart candles={market.snapshot?.candles ?? []} indicators={points} markers={market.snapshot?.markers} context={`${market.symbol}:${market.interval}`} height={500} /></Panel><Panel title="Indicators"><p className="subtle">Latest candle · {market.interval}</p><dl className="indicator-list">{values.map(([label, value]) => <div key={label}><dt>{label}</dt><dd>{value?.toFixed(2) ?? '—'}</dd></div>)}</dl></Panel></div></>
}
