import { useEffect, useRef, useState } from 'react'
import { Button } from 'glisse'
import { Check, Send, ShieldCheck, SlidersHorizontal } from 'lucide-react'
import { NotificationApi, SettingsApi, errorMessage } from '../api/client.ts'
import type { RiskOptions, Settings as SettingsData, TelegramStatus } from '../types/index.ts'
import { Notice, NumberField, PageHeading, Panel, Toggle } from '../components/ui.tsx'
export default function Settings() {
  const [settings, setSettings] = useState<SettingsData | null>(null), [risk, setRisk] = useState<RiskOptions | null>(null), [telegram, setTelegram] = useState<TelegramStatus | null>(null)
  const [loading, setLoading] = useState(true), [error, setError] = useState(''), [telegramError, setTelegramError] = useState(''), [notice, setNotice] = useState('')
  const busy = useRef(false)
  useEffect(() => {
    let live = true
    SettingsApi.get().then(value => { if (live) { setSettings(value); setRisk({ ...value.risk }) } }).catch(e => { if (live) setError(errorMessage(e)) }).finally(() => { if (live) setLoading(false) })
    NotificationApi.telegram().then(value => { if (live) setTelegram(value) }).catch(e => { if (live) setTelegramError(errorMessage(e)) })
    return () => { live = false }
  }, [])
  const update = <K extends keyof RiskOptions>(key: K, value: RiskOptions[K]) => setRisk(r => r ? { ...r, [key]: value } : r)
  async function save() {
    if (!risk || busy.current) return
    busy.current = true; setLoading(true); setError(''); setNotice('')
    try { setRisk(await SettingsApi.save(risk)); setNotice('Risk settings saved. They apply to new orders immediately.') }
    catch (e) { setError(errorMessage(e)) }
    finally { busy.current = false; setLoading(false) }
  }
  return <><PageHeading title="Settings" description="A workspace that works the way you do." /><Notice error={error} success={notice} />
    <div className="settings-grid"><Panel title="Trading environment"><span className="section-icon"><ShieldCheck /></span><p className="subtle">Your execution and market-data configuration.</p>{settings && <dl className="indicator-list"><div><dt>Execution</dt><dd className="good">Paper only</dd></div><div><dt>Trading configuration</dt><dd>{settings.binanceTestnetEnabled ? 'Testnet' : 'Mainnet'}</dd></div><div><dt>Market data</dt><dd>{settings.marketDataTestnetEnabled ? 'Testnet' : 'Public mainnet'}</dd></div><div><dt>API keys</dt><dd>{settings.binanceKeysConfigured ? 'Configured' : 'Not configured'}</dd></div></dl>}<p className="help-text">Public market data works without API keys. Private credentials stay on the server.</p></Panel>
    <Panel title="Telegram Notifications"><span className="section-icon"><Send /></span><Notice error={telegramError} />{telegram && <><span className={`connection-label ${telegram.enabled && telegram.configured ? 'good' : ''}`}><span className={`status ${telegram.enabled && telegram.configured ? '' : 'offline'}`} />{telegram.enabled && telegram.configured ? 'Enabled' : 'Disabled'}</span><p>{telegram.symbol} · {telegram.interval} · {telegram.strategies.map(name => name === 'ema-cross' ? 'EMA chart arrows' : name).join(', ')}</p><p className="subtle">Bot credentials: {telegram.configured ? 'Configured' : 'Not configured'}</p><p className="help-text">Alerts match the chart arrows on closed 15-minute candles: green arrow = BUY, red arrow = SELL. Each new arrow is sent once.</p>{!telegram.configured && <p className="help-text">Configure the bot token and chat ID on the server, then enable alerts and restart the backend.</p>}</>}</Panel></div>
    <Panel><div className="panel-heading"><div><span className="eyebrow">YOUR GUARDRAILS</span><h2>Risk management</h2></div><SlidersHorizontal className="subtle" /></div>{risk && <form onSubmit={e => { e.preventDefault(); void save() }}><div className="ticket-fields"><NumberField label="Maximum risk per trade (%)" value={risk.maxRiskPerTradePercent} onValueChange={v => update('maxRiskPerTradePercent', v)} min=".01" max="25" step=".01" required /><NumberField label="Maximum open positions" value={risk.maxOpenPositions} onValueChange={v => update('maxOpenPositions', v)} min="1" max="100" step="1" required /><NumberField label="Maximum daily realized loss (%)" value={risk.maxDailyLossPercent} onValueChange={v => update('maxDailyLossPercent', v)} min=".01" max="100" step=".01" required /><NumberField label="Reward / risk ratio" value={risk.riskRewardRatio} onValueChange={v => update('riskRewardRatio', v)} min=".01" max="100" step=".01" required /></div><div className="form-actions"><Toggle label="Emergency stop: block new buys" checked={risk.emergencyStop} onCheckedChange={v => update('emergencyStop', v)} /><Button variant="filled" icon={<Check />} loading={loading} type="submit">Save Risk Settings</Button></div><p className="help-text">Emergency stop and position limits apply to new buys. You can always exit existing positions. Stop and target exits are manual.</p></form>}</Panel></>
}
