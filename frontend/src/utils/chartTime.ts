import { TickMarkType, type Time } from 'lightweight-charts'

export const chartTimeZone = Intl.DateTimeFormat().resolvedOptions().timeZone
const formatters = new Map<string, Intl.DateTimeFormat>()
function format(value: Time, options: Intl.DateTimeFormatOptions, timeZone: string) {
  const key = JSON.stringify([timeZone, options])
  let formatter = formatters.get(key)
  if (!formatter) {
    formatter = new Intl.DateTimeFormat('en-GB', { ...options, timeZone })
    formatters.set(key, formatter)
  }
  const date = typeof value === 'number' ? new Date(value * 1000)
    : typeof value === 'string' ? new Date(value)
    : new Date(Date.UTC(value.year, value.month - 1, value.day))
  return formatter.format(date)
}
export function formatChartTick(value: Time, type: TickMarkType, timeZone = chartTimeZone) {
  if (type === TickMarkType.Year) return format(value, { year: 'numeric' }, timeZone)
  if (type === TickMarkType.Month) return format(value, { month: 'short' }, timeZone)
  if (type === TickMarkType.DayOfMonth) return format(value, { day: 'numeric', month: 'short' }, timeZone)
  return format(value, { hour: '2-digit', minute: '2-digit', ...(type === TickMarkType.TimeWithSeconds ? { second: '2-digit' as const } : {}), hourCycle: 'h23' }, timeZone)
}
export function formatCandleTime(value: Time, timeZone = chartTimeZone) {
  return format(value, { day: '2-digit', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit', hourCycle: 'h23' }, timeZone)
}
