import type { BacktestResult } from '../types/index.ts'
import { MetricCard, Panel, money, percent } from './ui.tsx'
export function BacktestResults({ result }: { result: BacktestResult }) {
  const points = result.equityCurve
  const values = points.map(p => p.equity), low = Math.min(...values), span = Math.max(...values) - low || 1
  const path = points.map((p, i) => `${i ? 'L' : 'M'}${12 + i / Math.max(1, values.length - 1) * 776},${190 - (p.equity - low) / span * 170}`).join(' ')
  return <>
    <p className="subtle">{new Date(result.dataStart).toLocaleString()} – {new Date(result.dataEnd).toLocaleString()} · {result.candleCount} candles including warmup</p>
    <div className="metrics"><MetricCard label="Return" value={percent(result.totalReturnPercent)} tone={result.totalReturnPercent >= 0 ? 'good' : 'bad'} /><MetricCard label="Trades" value={String(result.numberOfTrades)} /><MetricCard label="Win Rate" value={percent(result.winRate)} /><MetricCard label="Max Drawdown" value={percent(result.maxDrawdownPercent)} /><MetricCard label="Profit Factor" value={result.profitFactor?.toFixed(2) ?? 'N/A (no losses)'} /><MetricCard label="Average Trade" value={money(result.averageTrade)} /></div>
    <Panel title="Equity curve"><svg viewBox="0 0 800 210" className="equity-chart" role="img" aria-label="Backtest equity curve"><defs><linearGradient id="equity-fill" x1="0" y1="0" x2="0" y2="1"><stop stopColor="#69dfc2" stopOpacity=".25" /><stop offset="1" stopColor="#69dfc2" stopOpacity="0" /></linearGradient></defs><path d={`${path} L788,205 L12,205 Z`} fill="url(#equity-fill)" /><path d={path} fill="none" stroke="#69dfc2" strokeWidth="2" /></svg><div className="ticket-summary"><span>Start: {money(points[0]?.equity)}</span><strong>End: {money(points.at(-1)?.equity)}</strong></div></Panel>
    <Panel title="Completed Trades" className="table-panel"><table><thead><tr><th>Opened</th><th>Closed</th><th>Quantity</th><th>Entry</th><th>Exit</th><th>Net PnL</th></tr></thead><tbody>{result.trades.map((t, i) => <tr key={i}><td>{new Date(t.openedAt).toLocaleString()}</td><td>{new Date(t.closedAt).toLocaleString()}</td><td>{t.quantity.toFixed(8)}</td><td>{money(t.entryPrice)}</td><td>{money(t.exitPrice)}</td><td className={t.pnl >= 0 ? 'good' : 'bad'}>{money(t.pnl)}</td></tr>)}{!result.trades.length && <tr><td colSpan={6} className="empty-cell">No completed trades in this period.</td></tr>}</tbody></table></Panel>
  </>
}
