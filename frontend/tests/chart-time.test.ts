import { expect, it } from 'vitest'
import { TickMarkType, type Time } from 'lightweight-charts'
import { formatCandleTime, formatChartTick } from '../src/utils/chartTime.ts'
const epoch = (value: string) => Date.parse(value) / 1000 as Time
it('matches the reported SELL candle to 06:15 local start and 06:30 confirmation', () => {
  expect(formatChartTick(epoch('2026-12-03T04:15:00Z'), TickMarkType.Time, 'Europe/Chisinau')).toBe('06:15')
  expect(formatCandleTime('2026-12-03T04:30:00Z', 'Europe/Chisinau')).toContain('06:30')
})
it('matches the reported BUY candle to 03:45 local start and 04:00 confirmation', () => {
  expect(formatChartTick(epoch('2026-12-03T01:45:00Z'), TickMarkType.Time, 'Europe/Chisinau')).toBe('03:45')
  expect(formatCandleTime('2026-12-03T02:00:00Z', 'Europe/Chisinau')).toContain('04:00')
})
it('converts display labels without shifting candle or marker timestamps and respects daylight saving', () => {
  const value = epoch('2026-07-03T04:15:00Z')
  expect(formatChartTick(value, TickMarkType.Time, 'Europe/Chisinau')).toBe('07:15')
  expect(value).toBe(Date.parse('2026-07-03T04:15:00Z') / 1000)
  expect(formatChartTick(value, TickMarkType.Time, 'UTC')).toBe('04:15')
})
