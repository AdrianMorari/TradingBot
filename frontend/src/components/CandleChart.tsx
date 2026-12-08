import { useEffect, useRef } from 'react'
import { CandlestickSeries, ColorType, LineSeries, createChart, createSeriesMarkers, type IChartApi, type ISeriesApi, type ISeriesMarkersPluginApi, type Time, type TickMarkType, type SeriesMarker } from 'lightweight-charts'
import { chartTimeZone, formatCandleTime, formatChartTick } from '../utils/chartTime.ts'
import type { Candle, ChartArrow, IndicatorSnapshot } from '../types/index.ts'
type Props = { candles: Candle[]; indicators?: IndicatorSnapshot[]; markers?: ChartArrow[]; height?: number; showSignals?: boolean; showTrendOverlay?: boolean; context?: string }
type ChartState = { chart: IChartApi; candles: ISeriesApi<'Candlestick'>; fast: ISeriesApi<'Line'>; slow: ISeriesApi<'Line'>; markers: ISeriesMarkersPluginApi<Time>; observer: ResizeObserver }
const time = (value: string) => Math.floor(Date.parse(value) / 1000) as Time
export default function CandleChart({ candles, indicators = [], markers = [], height = 430, showSignals = true, showTrendOverlay = true, context = '' }: Props) {
  const element = useRef<HTMLDivElement>(null), canvas = useRef<HTMLCanvasElement>(null)
  const state = useRef<ChartState | null>(null), fitted = useRef(''), draw = useRef<() => void>(() => {})
  useEffect(() => {
    if (!element.current) return
    if (!state.current) {
      const chart = createChart(element.current, {
        autoSize: true, height, layout: { background: { type: ColorType.Solid, color: 'transparent' }, textColor: '#91a6bb', fontFamily: 'Inter, system-ui, sans-serif', fontSize: 11 },
        grid: { vertLines: { color: 'rgba(130,160,190,.055)' }, horzLines: { color: 'rgba(130,160,190,.07)' } },
        localization: { timeFormatter: (value: Time) => formatCandleTime(value) },
        rightPriceScale: { minimumWidth: 70, borderVisible: false }, timeScale: { borderVisible: false, timeVisible: true, tickMarkFormatter: (value: Time, type: TickMarkType) => formatChartTick(value, type) },
        crosshair: { vertLine: { color: '#53758e' }, horzLine: { color: '#53758e' } }
      })
      const candleSeries = chart.addSeries(CandlestickSeries, { upColor: '#56d9b5', downColor: '#f17f91', wickUpColor: '#56d9b5', wickDownColor: '#f17f91', borderVisible: false })
      const fast = chart.addSeries(LineSeries, { color: '#70cfff', lineWidth: 2, priceLineVisible: false, lastValueVisible: false })
      const slow = chart.addSeries(LineSeries, { color: '#d6ae79', lineWidth: 2, priceLineVisible: false, lastValueVisible: false })
      chart.timeScale().subscribeVisibleTimeRangeChange(() => draw.current())
      const observer = new ResizeObserver(() => requestAnimationFrame(() => draw.current()))
      observer.observe(element.current)
      state.current = { chart, candles: candleSeries, fast, slow, markers: createSeriesMarkers(candleSeries, []), observer }
    }
    const current = state.current
    current.candles.setData(candles.map(c => ({ time: time(c.openTime), open: c.open, high: c.high, low: c.low, close: c.close })))
    current.fast.setData(indicators.filter(p => p.ema9 != null).map(p => ({ time: time(p.timestamp), value: p.ema9! })))
    current.slow.setData(indicators.filter(p => p.ema21 != null).map(p => ({ time: time(p.timestamp), value: p.ema21! })))
    const chartMarkers: SeriesMarker<Time>[] = showSignals ? markers.map(marker => ({
      time: time(marker.timestamp), position: marker.action === 'Buy' ? 'belowBar' : 'aboveBar',
      color: marker.action === 'Buy' ? '#56d9b5' : '#f17f91', shape: marker.action === 'Buy' ? 'arrowUp' : 'arrowDown'
    })) : []
    current.markers.setMarkers(chartMarkers)
    draw.current = () => {
      if (!canvas.current || !element.current || !state.current) return
      const rect = element.current.getBoundingClientRect(), ratio = devicePixelRatio || 1
      const ctx = canvas.current.getContext('2d')
      if (!ctx) return
      canvas.current.width = Math.round(rect.width * ratio); canvas.current.height = Math.round(rect.height * ratio)
      canvas.current.style.width = `${rect.width}px`; canvas.current.style.height = `${rect.height}px`
      ctx.setTransform(ratio, 0, 0, ratio, 0, 0); ctx.clearRect(0, 0, rect.width, rect.height)
      if (!showTrendOverlay) return
      const points = indicators.filter(p => p.ema9 != null && p.ema21 != null)
      points.forEach((p, i) => {
        const x = current.chart.timeScale().timeToCoordinate(time(p.timestamp))
        const next = points[i + 1], nextX = next ? current.chart.timeScale().timeToCoordinate(time(next.timestamp)) : rect.width - 70
        if (x == null || nextX == null) return
        ctx.fillStyle = p.ema9! >= p.ema21! ? 'rgba(65,200,166,.045)' : 'rgba(240,115,140,.045)'
        ctx.fillRect(x, 0, Math.max(1, nextX - x), rect.height - 28)
      })
    }
    if (candles.length && fitted.current !== (context || candles[0].openTime)) {
      current.chart.timeScale().fitContent(); fitted.current = context || candles[0].openTime
    }
    draw.current()
  }, [candles, indicators, markers, height, showSignals, showTrendOverlay, context])
  useEffect(() => () => { state.current?.observer.disconnect(); state.current?.markers.detach(); state.current?.chart.remove(); state.current = null; draw.current = () => {} }, [])
  return <><p className="chart-time-note">Times: {chartTimeZone} · Candle start · Alerts after candle close</p><div className="chart-frame"><canvas className="trend-overlay" ref={canvas} aria-hidden="true" /><div ref={element} className="chart" style={{ height }} />{!candles.length && <p className="chart-empty">No chart data available.</p>}<div className="chart-legend"><span><i className="legend-line fast" />EMA 9</span><span><i className="legend-line slow" />EMA 21</span>{showSignals && <span>↗↘ EMA crosses</span>}</div></div></>
}
