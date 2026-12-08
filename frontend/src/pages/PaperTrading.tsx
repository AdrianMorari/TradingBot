import { useCallback, useEffect, useRef, useState } from 'react'
import { Button, Dialog, Input, Select } from 'glisse'
import { ArrowDownUp, RotateCcw, Send, ShieldCheck } from 'lucide-react'
import { PaperApi, errorMessage } from '../api/client.ts'
import { useMarketHub } from '../hooks/useMarketHub.ts'
import { normalizeSymbol } from '../utils/symbol.ts'
import type { OrderSide, PaperAccount, PaperPosition, PaperTrade } from '../types/index.ts'
import { Field, MetricCard, Notice, NumberField, PageHeading, Panel, SignalBadge, amount, items, money } from '../components/ui.tsx'
type Ticket = { symbol: string; side: OrderSide; quantity: number; price: number; stopLoss: number; takeProfit: number }
const emptyTicket: Ticket = { symbol: 'BTCUSDT', side: 'Buy', quantity: 0, price: 0, stopLoss: 0, takeProfit: 0 }
export default function PaperTrading() {
  const [account, setAccount] = useState<PaperAccount | null>(null), [positions, setPositions] = useState<PaperPosition[]>([]), [trades, setTrades] = useState<PaperTrade[]>([])
  const [order, setOrder] = useState<Ticket>(emptyTicket), [loading, setLoading] = useState(false), [resetOpen, setResetOpen] = useState(false), [error, setError] = useState(''), [notice, setNotice] = useState('')
  const busy = useRef(false), version = useRef(0)
  const load = useCallback(async () => {
    const id = ++version.current
    const [a, p, t] = await Promise.allSettled([PaperApi.account(), PaperApi.positions(), PaperApi.trades()])
    if (id !== version.current) return
    if (a.status === 'fulfilled') setAccount(a.value)
    if (p.status === 'fulfilled') setPositions(p.value)
    if (t.status === 'fulfilled') setTrades(t.value)
    const failures = [a, p, t].filter(item => item.status === 'rejected')
    if (failures.length) setError(`Account refresh incomplete: ${failures.map(item => errorMessage(item.reason)).join('; ')}`)
  }, [])
  useMarketHub({ onTrade: () => { if (!busy.current) void load() }, onReset: () => { if (!busy.current) void load() }, onReconnect: () => { if (!busy.current) void load() } })
  useEffect(() => {
    try {
      const draft = localStorage.getItem('paper-order-draft')
      if (draft) {
        const parsed = JSON.parse(draft)
        const ticket: Ticket = { symbol: String(parsed.symbol ?? 'BTCUSDT'), side: parsed.side === 'Sell' ? 'Sell' : 'Buy', quantity: Number(parsed.quantity ?? 0), price: Number(parsed.price ?? 0), stopLoss: Number(parsed.stopLoss ?? 0), takeProfit: Number(parsed.takeProfit ?? 0) }
        if (![ticket.quantity, ticket.price, ticket.stopLoss, ticket.takeProfit].every(n => Number.isFinite(n) && n >= 0)) throw new Error('Invalid draft')
        setOrder(ticket); setNotice('Draft loaded from the Strategies signal.')
      }
    } catch { setError('The saved order draft is invalid or storage is unavailable.') }
    finally { try { localStorage.removeItem('paper-order-draft') } catch { /* Storage can be unavailable. */ } }
    void load()
    return () => { version.current++ }
  }, [load])
  const update = <K extends keyof Ticket>(key: K, value: Ticket[K]) => setOrder(o => ({ ...o, [key]: value }))
  async function submit() {
    if (busy.current) return
    busy.current = true; version.current++; setLoading(true); setError(''); setNotice('')
    try {
      const trade = await PaperApi.order({ ...order, symbol: normalizeSymbol(order.symbol), stopLoss: order.stopLoss > 0 ? order.stopLoss : null, takeProfit: order.takeProfit > 0 ? order.takeProfit : null })
      setNotice(`${trade.side} ${amount(trade.quantity)} ${trade.symbol} at ${money(trade.price)}`)
      await load()
    } catch (e) { setError(errorMessage(e)) }
    finally { busy.current = false; setLoading(false) }
  }
  async function reset() {
    if (busy.current) return
    busy.current = true; version.current++; setLoading(true); setError(''); setNotice('')
    try { await PaperApi.reset(); setResetOpen(false); setNotice('Paper account reset.'); await load() }
    catch (e) { setError(errorMessage(e)) }
    finally { busy.current = false; setLoading(false) }
  }
  return <>
    <PageHeading title="Paper Trading" description="Build confidence with a simulated account and real market context."><span className="session-badge"><ShieldCheck />Simulation mode</span></PageHeading>
    <Notice error={error} success={notice} />
    <div className="metrics"><MetricCard label="Cash Balance" value={account ? `$${account.cashBalance.toFixed(2)}` : '—'} /><MetricCard label="Equity" value={account ? `$${account.equity.toFixed(2)}` : '—'} /><MetricCard label="Daily PnL" value={account ? `$${account.dailyRealizedPnl.toFixed(2)}` : '—'} tone={account && account.dailyRealizedPnl < 0 ? 'bad' : 'good'} /><MetricCard label="Open Positions" value={String(positions.length)} /></div>
    <div className="paper-grid"><Panel><form onSubmit={e => { e.preventDefault(); void submit() }}><div className="panel-heading"><div><span className="eyebrow">YOUR NEXT MOVE</span><h2>Paper Order Ticket</h2></div><Button icon={<RotateCcw />} destructive disabled={loading} onClick={() => setResetOpen(true)}>Reset</Button></div><div className="ticket-fields"><Field label="Symbol"><Input aria-label="Symbol" value={order.symbol} onValueChange={v => update('symbol', v)} required /></Field><Field label="Side"><Select aria-label="Side" value={order.side} items={items(['Buy', 'Sell'])} onValueChange={v => update('side', v as OrderSide)} /></Field><NumberField label="Quantity" value={order.quantity} onValueChange={v => update('quantity', v)} min="0" step=".00000001" help="0 = automatic buy size or close all lots on a sell." /><NumberField label="Execution Price" value={order.price} onValueChange={v => update('price', v)} min=".00000001" step="any" help="Manual reference price before directional slippage." required /><NumberField label="Stop Loss" value={order.stopLoss} onValueChange={v => update('stopLoss', v)} min="0" step="any" help="A buy stop must be below entry. Exits can use 0." /><NumberField label="Take Profit" value={order.takeProfit} onValueChange={v => update('takeProfit', v)} min="0" step="any" help="0 uses the configured reward/risk target." /></div><div className="ticket-summary"><span>Estimated notional</span><strong>{order.quantity > 0 ? money(order.quantity * order.price) : 'Auto sized after risk check'}</strong></div><Button variant="filled" className="wide-button" icon={<Send />} loading={loading} disabled={order.price <= 0} type="submit">Create Paper Order</Button></form></Panel><Panel title="Room to practice." className="paper-help"><span className="help-icon"><ArrowDownUp /></span><p>Every order is simulated. Practice entries, position sizing, and exits without sending orders to an exchange.</p><dl><div><dt>Risk comes first</dt><dd>Oversized buys are rejected. Use zero quantity for automatic sizing.</dd></div><div><dt>Realistic costs</dt><dd>Directional slippage and fees apply to every fill.</dd></div><div><dt>You control the exit</dt><dd>Stops and targets are saved references. Exits are manual; sells close lots in FIFO order.</dd></div></dl></Panel></div>
    <Panel title="Open Positions" className="table-panel"><table><thead><tr><th>Symbol</th><th>Quantity</th><th>Entry</th><th>Stop</th><th>Target</th></tr></thead><tbody>{positions.map(p => <tr key={p.id}><td><strong>{p.symbol}</strong></td><td>{amount(p.quantity)}</td><td>{money(p.entryPrice)}</td><td>{money(p.stopLoss)}</td><td>{money(p.takeProfit)}</td></tr>)}{!positions.length && <tr><td className="empty-cell" colSpan={5}>No open paper positions.</td></tr>}</tbody></table></Panel>
    <Panel title="Trade History" className="table-panel"><table><thead><tr><th>Side</th><th>Symbol</th><th>Quantity</th><th>Price</th><th>Fee</th><th>Realized PnL</th></tr></thead><tbody>{trades.map(t => <tr key={t.id}><td><SignalBadge action={t.side} /></td><td>{t.symbol}</td><td>{amount(t.quantity)}</td><td>{money(t.price)}</td><td>{money(t.fee)}</td><td className={t.realizedPnl >= 0 ? 'good' : 'bad'}>{money(t.realizedPnl)}</td></tr>)}{!trades.length && <tr><td colSpan={6} className="empty-cell">No paper trades yet.</td></tr>}</tbody></table></Panel>
    <Dialog open={resetOpen} onOpenChange={setResetOpen} title="Reset paper account?" description="This deletes positions and trade history and restores the initial balance. Audit history is retained." actions={<><Button disabled={loading} onClick={() => setResetOpen(false)}>Cancel</Button><Button destructive loading={loading} onClick={() => reset()}>Reset account</Button></>} />
  </>
}
