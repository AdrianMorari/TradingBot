import type { ChartArrow } from '../types/index.ts'
import { chartTimeZone, formatCandleTime } from '../utils/chartTime.ts'
import { Panel, SignalBadge } from './ui.tsx'
export default function RecentArrows({ markers, interval }: { markers: ChartArrow[]; interval: string }) {
  const recent = markers.slice(-6).reverse()
  return <Panel title={`Recent ${interval} arrows`} className="table-panel">
    <p className="subtle">{chartTimeZone} · Chart arrows mark the candle start. BTCUSDT 15m Telegram alerts follow confirmation.</p>
    <table><thead><tr><th>Signal</th><th>Candle start</th><th>Confirmed at</th></tr></thead><tbody>
      {recent.map(marker => <tr key={marker.timestamp}><td><SignalBadge action={marker.action} /></td><td>{formatCandleTime(marker.timestamp)}</td><td>{formatCandleTime(marker.confirmedAt)}</td></tr>)}
      {!recent.length && <tr><td colSpan={3} className="empty-cell">No confirmed arrows in this range.</td></tr>}
    </tbody></table>
  </Panel>
}
