import { useState } from 'react'
import { Link } from 'react-router-dom'
import { Button, Input, Select, SegmentedControl } from 'glisse'
import { ArrowUpRight, ChartNoAxesCombined, Clock3, RefreshCw, Search, TrendingUp, Waves } from 'lucide-react'
import { useMarketRefresh } from '../hooks/useMarketRefresh.ts'
import { MetricCard, Notice, PageHeading, Panel, SignalBadge, Toggle, intervals, items } from '../components/ui.tsx'
import CandleChart from '../components/CandleChart.tsx'
import RecentArrows from '../components/RecentArrows.tsx'
export default function Dashboard() {
  const market = useMarketRefresh()
  const [custom, setCustom] = useState(''), [showSignals, setShowSignals] = useState(true), [showTrend, setShowTrend] = useState(true)
  const data = market.snapshot
  const latestArrow = data?.markers?.at(-1)
  return <>
    <PageHeading title="Market overview" eyebrow="A CLEARER VIEW OF THE MARKET" description="Your market, indicators, and signals. All in one place."><span className="session-badge"><span className="status" />Public market data</span></PageHeading>
    <div className="market-controls">
      <div className="market-pair"><span className="coin-icon">₿</span><Select aria-label="Market symbol" value={market.symbol} items={items(market.symbols)} onValueChange={market.setSymbol} size="lg" /></div>
      <div className="custom-pair"><Input aria-label="Custom pair" placeholder="Find a pair" value={custom} onValueChange={setCustom} icon={<Search />} onKeyDown={e => { if (e.key === 'Enter') void market.applyCustomSymbol(custom) }} /><Button icon={<ArrowUpRight />} aria-label="Apply custom symbol" onClick={() => market.applyCustomSymbol(custom)} /></div>
      <div className="interval-segmented"><SegmentedControl aria-label="Candle interval" items={items(intervals)} value={market.interval} onValueChange={market.setInterval} /></div><div className="interval-select"><Select aria-label="Candle interval" items={items(intervals)} value={market.interval} onValueChange={market.setInterval} /></div>
      <Button aria-label="Refresh market data" icon={<RefreshCw />} loading={market.loading} onClick={() => market.load()} />
    </div>
    <Notice error={market.error} />
    <div className="metrics"><MetricCard label="Current Price" value={data ? `$${data.ticker.price.toLocaleString()}` : '—'} icon={<ChartNoAxesCombined />} /><MetricCard label="24h Change" value={data ? `${data.ticker.priceChangePercent.toFixed(2)}%` : '—'} tone={data && data.ticker.priceChangePercent >= 0 ? 'good' : 'bad'} icon={<TrendingUp />} /><MetricCard label="Volume" value={data ? data.ticker.volume.toLocaleString() : '—'} icon={<Waves />} /><MetricCard label="Latest Chart Arrow" value={latestArrow?.action ?? '—'} tone={latestArrow?.action === 'Buy' ? 'good' : latestArrow?.action === 'Sell' ? 'bad' : ''} icon={<ActivityIcon />} /></div>
    <Panel className="chart-panel"><div className="panel-heading"><div><span className="eyebrow">PRICE ACTION</span><h2>{market.symbol} <span className="subtle">/ {market.interval}</span></h2></div><div className="chart-options"><Toggle label="EMA crosses" checked={showSignals} onCheckedChange={setShowSignals} /><Toggle label="Trend zones" checked={showTrend} onCheckedChange={setShowTrend} /></div></div><CandleChart candles={data?.candles ?? []} indicators={data?.indicators} markers={data?.markers} context={`${market.symbol}:${market.interval}`} showSignals={showSignals} showTrendOverlay={showTrend} /><div className="chart-bottom"><span><Clock3 />{market.updatedAt ? `Updated ${market.updatedAt.toLocaleTimeString()}` : market.loading ? 'Loading market data…' : 'Waiting for market data'}</span><span>Refreshes every 30 seconds</span></div></Panel>
    <RecentArrows markers={data?.markers ?? []} interval={market.interval} />
    <div className="dashboard-bottom"><Panel><div className="panel-heading"><div><span className="eyebrow">CHART SIGNAL</span><h2>Latest confirmed arrow</h2></div>{latestArrow && <SignalBadge action={latestArrow.action} />}</div><p className="subtle">{latestArrow ? `${latestArrow.action === 'Buy' ? 'Green upward' : 'Red downward'} arrow · ${market.symbol} · ${market.interval}. ${market.symbol === 'BTCUSDT' && market.interval === '15m' ? 'Telegram follows these confirmed arrows, once per new arrow.' : 'Telegram notifications are only enabled for BTCUSDT 15m.'}` : 'Waiting for a confirmed chart arrow.'}</p><Link className="text-link" to="/strategies">Explore strategies <ArrowUpRight /></Link></Panel><Panel><span className="eyebrow">STAY IN THE LOOP</span><h2>Signals, delivered.</h2><p className="subtle">BTCUSDT · 15-minute alerts · Telegram</p><Link className="text-link" to="/settings">Notification settings <ArrowUpRight /></Link></Panel></div>
  </>
}
function ActivityIcon() { return <ChartNoAxesCombined /> }
