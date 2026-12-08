import { useEffect, useRef, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { Button, Checkbox, Glass, Input, Select } from 'glisse'
import { ArrowUpRight, FlaskConical, Zap } from 'lucide-react'
import { BacktestApi, StrategyApi, errorMessage } from '../api/client.ts'
import { useMarket } from '../stores/market.ts'
import { normalizeSymbol } from '../utils/symbol.ts'
import type { BacktestResult, StrategyDescriptor, StrategySignal } from '../types/index.ts'
import { BacktestResults } from '../components/BacktestResults.tsx'
import { Choice, Notice, NumberField, PageHeading, Panel, SignalBadge, intervals, items, money } from '../components/ui.tsx'
const guides: Record<string, { label: string; market: string; triggers: string[]; confirms: string[]; risk: string }> = {
  'trend-following': { label: 'Trend Following', market: 'Directional markets moving with the larger trend.', triggers: ['EMA 9 crosses above EMA 21 for entry', 'Exit on a bearish cross, high RSI, or loss of EMA 50'], confirms: ['Price above EMA 200', 'RSI between 45 and 70', 'Volume above its moving average'], risk: 'Can lag or churn in sideways markets.' },
  'mean-reversion': { label: 'Mean Reversion', market: 'Range-bound markets that return toward average price.', triggers: ['Buy near the lower Bollinger Band with RSI below 30', 'Sell at the middle band with RSI above 55'], confirms: ['Low EMA 200 slope', 'Price stretched from its average'], risk: 'Avoid strong trends; oversold conditions can persist.' },
  breakout: { label: 'Breakout', market: 'Momentum following a fresh high.', triggers: ['Buy when close breaks the recent 20-candle high', 'Exit below the recent high by roughly one ATR'], confirms: ['Volume at least 1.5× its moving average', 'Sufficient ATR volatility'], risk: 'False breakouts are common. Backtest before using a signal.' }
}
export default function Strategies() {
  const market = useMarket(), navigate = useNavigate()
  const [strategies, setStrategies] = useState<StrategyDescriptor[]>([]), [selected, setSelected] = useState('trend-following'), [signals, setSignals] = useState<StrategySignal[]>([]), [compare, setCompare] = useState(true)
  const [settings, setSettings] = useState({ limit: 500, initialBalance: 10000, feePercent: .1, slippagePercent: .03 })
  const [loading, setLoading] = useState(false), [testing, setTesting] = useState(false), [result, setResult] = useState<BacktestResult | null>(null), [error, setError] = useState('')
  const [custom, setCustom] = useState(market.symbol), evaluationId = useRef(0), backtestId = useRef(0), context = useRef('')
  const key = `${market.symbol}:${market.interval}:${selected}`; context.current = key
  useEffect(() => { let live = true; void market.loadSymbols(); StrategyApi.list().then(value => { if (live) setStrategies(value) }).catch(e => { if (live) setError(errorMessage(e)) }); return () => { live = false; evaluationId.current++; backtestId.current++ } }, [])
  useEffect(() => { setResult(null); setTesting(false); backtestId.current++ }, [key])
  useEffect(() => { if (strategies.length) void evaluate() }, [strategies, market.symbol, market.interval])
  async function evaluate() {
    const id = ++evaluationId.current, captured = `${market.symbol}:${market.interval}`
    setLoading(true); setError(''); setSignals([])
    try {
      const names = compare ? strategies.map(s => s.name) : [selected]
      const evaluated = await Promise.all(names.map(name => StrategyApi.evaluate(market.symbol, market.interval, name, settings.limit)))
      if (id === evaluationId.current && context.current.startsWith(captured + ':')) setSignals(evaluated)
    } catch (e) { if (id === evaluationId.current) setError(errorMessage(e)) }
    finally { if (id === evaluationId.current) setLoading(false) }
  }
  async function runBacktest() {
    if (testing) return
    const id = ++backtestId.current, captured = key
    setTesting(true); setResult(null); setError('')
    try { const value = await BacktestApi.run({ symbol: market.symbol, interval: market.interval, strategyName: selected, ...settings }); if (id === backtestId.current && captured === context.current) setResult(value) }
    catch (e) { if (id === backtestId.current) setError(errorMessage(e)) }
    finally { if (id === backtestId.current) setTesting(false) }
  }
  const signal = signals.find(s => s.strategyName === selected && s.symbol === market.symbol && s.interval === market.interval)
  const guide = guides[selected]
  function draft() {
    if (!signal || signal.action === 'Hold') return
    try {
      const buy = signal.action === 'Buy', distance = Math.max(signal.price * .015, .01)
      localStorage.setItem('paper-order-draft', JSON.stringify({ symbol: signal.symbol, side: buy ? 'Buy' : 'Sell', quantity: 0, price: signal.price, stopLoss: buy ? signal.price - distance : 0, takeProfit: buy ? signal.price + distance * 2 : 0 }))
      navigate('/paper')
    } catch (e) { setError(errorMessage(e)) }
  }
  return <><PageHeading title="Strategies" description="Understand the rules. Compare the signals. Make your own call." /><div className="market-controls"><Select aria-label="Market symbol" items={items(market.symbols)} value={market.symbol} onValueChange={market.setSymbol} /><Input aria-label="Custom pair" value={custom} onValueChange={setCustom} onKeyDown={e => { if (e.key === 'Enter') { try { market.setSymbol(normalizeSymbol(custom)) } catch (error) { setError(errorMessage(error)) } } }} /><Select aria-label="Candle interval" items={items(intervals)} value={market.interval} onValueChange={market.setInterval} /><label className="check-control"><Checkbox checked={compare} onCheckedChange={setCompare} />Compare all</label><Button variant="filled" icon={<Zap />} loading={loading} onClick={() => evaluate()}>Evaluate</Button></div><Notice error={error} />
    <div className="strategy-cards">{strategies.map(s => <Glass key={s.name} interactive role="button" tabIndex={0} aria-pressed={selected === s.name} className={`strategy-card ${selected === s.name ? 'active' : ''}`} onClick={() => setSelected(s.name)} onKeyDown={e => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); setSelected(s.name) } }}><span><strong>{guides[s.name]?.label ?? s.name}</strong><small>{guides[s.name]?.market ?? s.description}</small></span>{signals.find(signal => signal.strategyName === s.name) && <SignalBadge action={signals.find(signal => signal.strategyName === s.name)!.action} />}</Glass>)}</div>
    <div className="strategy-grid"><Panel><div className="panel-heading"><div><span className="eyebrow">THE PLAYBOOK</span><h2>{guide?.label ?? selected}</h2><p className="subtle">{guide?.market}</p></div>{signal && <SignalBadge action={signal.action} />}</div><div className="strategy-rules"><section><h3>Entry and exit rules</h3><ul>{guide?.triggers.map(rule => <li key={rule}>{rule}</li>)}</ul></section><section><h3>Confirmation filters</h3><ul>{guide?.confirms.map(rule => <li key={rule}>{rule}</li>)}</ul></section></div>{signal && <div className="signal-panel"><span className="eyebrow">LATEST SIGNAL</span><h3>{signal.action} {signal.symbol} at {money(signal.price)}</h3><p>{signal.reason}</p></div>}<p className="help-text">{guide?.risk}</p><div className="strategy-actions"><Button icon={<FlaskConical />} loading={testing} onClick={() => runBacktest()}>Quick Backtest</Button><Button variant="filled" icon={<ArrowUpRight />} disabled={!signal || signal.action === 'Hold'} onClick={draft}>Draft Paper Order</Button></div></Panel><Panel title="Evaluation Settings"><div className="stack"><Choice label="Strategy" values={strategies.map(s => s.name)} value={selected} onValueChange={setSelected} />{([['limit', 'Candle Limit', 220, 1000, 50], ['initialBalance', 'Backtest Balance', 1, undefined, 100], ['feePercent', 'Fee %', 0, 10, .01], ['slippagePercent', 'Slippage %', 0, 99, .01]] as const).map(([name, label, min, max, step]) => <NumberField key={name} label={label} value={settings[name]} onValueChange={v => setSettings(s => ({ ...s, [name]: v }))} min={min} max={max} step={step} />)}</div></Panel></div>{result && <BacktestResults result={result} />}</>
}
