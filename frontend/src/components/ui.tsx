import { Glass, Input, Select, Switch, type InputProps } from 'glisse'
import { useEffect, useId, useState, type ReactNode } from 'react'
export const intervals = ['5m', '15m', '1h', '4h', '1d']
export const items = (values: string[]) => values.map(value => ({ value, label: value }))
export const money = (value?: number | null) => value == null ? '—' : `$${value.toLocaleString(undefined, { maximumFractionDigits: 2 })}`
export const amount = (value?: number | null) => value == null ? '—' : value.toLocaleString(undefined, { maximumFractionDigits: 8 })
export const percent = (value: number) => `${value.toFixed(2)}%`
export function PageHeading({ title, eyebrow, description, children }: { title: string; eyebrow?: string; description: string; children?: ReactNode }) {
  return <header className="page-heading"><div><span className="eyebrow">{eyebrow ?? 'YOUR WORKSPACE'}</span><h1>{title}</h1><p>{description}</p></div>{children}</header>
}
export function Panel({ children, className = '', title }: { children: ReactNode; className?: string; title?: string }) {
  return <section className={`panel ${className}`}>{title && <h2>{title}</h2>}{children}</section>
}
export function MetricCard({ label, value, tone, icon }: { label: string; value: string; tone?: string; icon?: ReactNode }) {
  return <Glass variant="regular" className="metric"><div className="metric-label"><span>{label}</span>{icon}</div><strong className={tone}>{value}</strong></Glass>
}
export function Notice({ error, success }: { error?: string; success?: string }) {
  return <>{error && <p className="error" role="alert">{error}</p>}{success && <p className="success" role="status">{success}</p>}</>
}
export function Field({ label, help, children }: { label: string; help?: string; children: ReactNode }) {
  return <label className="field"><span>{label}</span>{children}{help && <small>{help}</small>}</label>
}
export function NumberField({ label, value, onValueChange, help, ...props }: Omit<InputProps, 'value' | 'onValueChange'> & { label: string; value: number; onValueChange: (value: number) => void; help?: string }) {
  const [text, setText] = useState(String(value)), [focused, setFocused] = useState(false)
  useEffect(() => { if (!focused) setText(String(value)) }, [value, focused])
  return <Field label={label} help={help}><Input aria-label={label} type="number" {...props} value={text} onFocus={() => setFocused(true)} onBlur={() => setFocused(false)} onValueChange={input => { setText(input); onValueChange(Number(input)) }} /></Field>
}
export function Choice({ label, value, values, onValueChange }: { label: string; value: string; values: string[]; onValueChange: (value: string) => void }) {
  return <Field label={label}><Select aria-label={label} value={value} items={items(values)} onValueChange={onValueChange} /></Field>
}
export function Toggle({ label, checked, onCheckedChange }: { label: string; checked: boolean; onCheckedChange: (value: boolean) => void }) {
  const id = useId()
  return <div className="toggle-control"><label htmlFor={id}>{label}</label><Switch id={id} aria-label={label} checked={checked} onCheckedChange={onCheckedChange} /></div>
}
export function SignalBadge({ action }: { action: string }) {
  const tone = action === 'Buy' ? 'buy' : action === 'Sell' || action === 'Exit' ? 'sell' : 'hold'
  return <span className={`signal-badge ${tone}`}><span className="signal-dot" />{action}</span>
}
