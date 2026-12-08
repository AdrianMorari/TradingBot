import { expect, it, vi } from 'vitest'
import { render } from '@testing-library/react'
import CandleChart from '../src/components/CandleChart.tsx'
const { setMarkers } = vi.hoisted(() => ({ setMarkers: vi.fn() }))
vi.mock('lightweight-charts', () => ({
  CandlestickSeries: {}, LineSeries: {}, ColorType: { Solid: 'solid' }, TickMarkType: { Year: 0, Month: 1, DayOfMonth: 2, Time: 3, TimeWithSeconds: 4 },
  createSeriesMarkers: () => ({ setMarkers, detach: vi.fn() }),
  createChart: () => ({
    addSeries: () => ({ setData: vi.fn() }),
    timeScale: () => ({ subscribeVisibleTimeRangeChange: vi.fn(), fitContent: vi.fn(), timeToCoordinate: () => null }),
    remove: vi.fn()
  })
}))
it('renders the shared API arrows instead of independently deriving another signal', () => {
  const timestamp = '2026-12-02T12:00:00Z'
  const { rerender } = render(<CandleChart showTrendOverlay={false} candles={[]}
    indicators={[{ timestamp: '2026-12-02T11:45:00Z', ema9: 101, ema21: 100 }, { timestamp, ema9: 99, ema21: 100 }]}
    markers={[{ timestamp, confirmedAt: '2026-12-02T12:15:00Z', action: 'Buy' }]} />)
  expect(setMarkers).toHaveBeenLastCalledWith([{ time: Date.parse(timestamp) / 1000, position: 'belowBar', color: '#56d9b5', shape: 'arrowUp' }])
  rerender(<CandleChart showTrendOverlay={false} candles={[]} markers={[{ timestamp, confirmedAt: '2026-12-02T12:15:00Z', action: 'Sell' }]} />)
  expect(setMarkers).toHaveBeenLastCalledWith([{ time: Date.parse(timestamp) / 1000, position: 'aboveBar', color: '#f17f91', shape: 'arrowDown' }])
  rerender(<CandleChart showTrendOverlay={false} showSignals={false} candles={[]} markers={[{ timestamp, confirmedAt: '2026-12-02T12:15:00Z', action: 'Sell' }]} />)
  expect(setMarkers).toHaveBeenLastCalledWith([])
})
