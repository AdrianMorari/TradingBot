import { useEffect, useRef, useState } from 'react'
import { Button, Input, Select } from 'glisse'
import { Play } from 'lucide-react'
import { BacktestApi, StrategyApi, errorMessage } from '../api/client.ts'
import type { BacktestRequest, BacktestResult, StrategyDescriptor } from '../types/index.ts'
import { BacktestResults } from '../components/BacktestResults.tsx'
import { Choice, Field, Notice, NumberField, PageHeading, Panel, intervals } from '../components/ui.tsx'
import { normalizeSymbol } from '../utils/symbol.ts'
export default function Backtesting() {
  const [form, setForm] = useState<BacktestRequest>({ symbol: 'BTCUSDT', interval: '1h', strategyName: 'trend-following', initialBalance: 10000, feePercent: .1, slippagePercent: .03 })
  const [strategies, setStrategies] = useState<StrategyDescriptor[]>([]), [result, setResult] = useState<BacktestResult | null>(null)
  const [start, setStart] = useState(''), [end, setEnd] = useState(''), [loading, setLoading] = useState(false), [error, setError] = useState('')
  const busy = useRef(false)
  useEffect(() => { let live = true; StrategyApi.list().then(value => { if (live) setStrategies(value) }).catch(e => { if (live) setError(errorMessage(e)) }); return () => { live = false } }, [])
  const update = <K extends keyof BacktestRequest>(key: K, value: BacktestRequest[K]) => setForm(f => ({ ...f, [key]: value }))
  async function run() {
    if (busy.current) return
    busy.current = true; setLoading(true); setError(''); setResult(null)
    try { setResult(await BacktestApi.run({ ...form, symbol: normalizeSymbol(form.symbol), start: start ? new Date(start).toISOString() : undefined, end: end ? new Date(end).toISOString() : undefined })) }
    catch (e) { setError(errorMessage(e)) }
    finally { busy.current = false; setLoading(false) }
  }
  return <><PageHeading title="Backtesting" description="Put a strategy through its paces before putting it to work." /><Notice error={error} /><Panel><form onSubmit={e => { e.preventDefault(); void run() }}><div className="ticket-fields"><Field label="Symbol"><Input aria-label="Symbol" value={form.symbol} onValueChange={v => update('symbol', v)} required /></Field><Choice label="Interval" value={form.interval} values={intervals} onValueChange={v => update('interval', v)} /><Field label="Strategy"><Select aria-label="Strategy" value={form.strategyName} items={strategies.map(s => ({ value: s.name, label: s.name }))} onValueChange={v => update('strategyName', v)} /></Field><NumberField label="Initial balance (USD)" value={form.initialBalance} onValueChange={v => update('initialBalance', v)} min="1" step=".01" required /><NumberField label="Fee (%) per fill" value={form.feePercent} onValueChange={v => update('feePercent', v)} min="0" max="10" step=".01" required /><NumberField label="Slippage (%) per fill" value={form.slippagePercent} onValueChange={v => update('slippagePercent', v)} min="0" max="99.99" step=".01" required /><Field label="Start (local time, optional)"><Input aria-label="Start (local time, optional)" type="datetime-local" value={start} onValueChange={setStart} /></Field><Field label="End (local time, optional)"><Input aria-label="End (local time, optional)" type="datetime-local" value={end} onValueChange={setEnd} /></Field></div><div className="form-actions"><span className="subtle">Closed candles. Next-open fills. Fees included.</span><Button variant="filled" icon={<Play />} loading={loading} disabled={!strategies.length} type="submit">Run Backtest</Button></div></form></Panel><p className="help-text">Without dates, uses the latest 1,000 candles. Date ranges support 10,000 trading candles plus 220 warmup candles. Remaining positions close at the end.</p>{result && <BacktestResults result={result} />}</>
}
