import { HubConnectionBuilder } from '@microsoft/signalr'
import { backendUrl } from '../api/urls.ts'
import { useEffect, useRef, useState } from 'react'
import type { PaperTrade, StrategySignal } from '../types/index.ts'
type Handlers = { onSignal?: (signal: StrategySignal) => void; onTrade?: (trade: PaperTrade) => void; onReset?: () => void; onReconnect?: () => void }
export function useMarketHub(handlers: Handlers = {}) {
  const latest = useRef(handlers)
  latest.current = handlers
  const [connected, setConnected] = useState(false)
  useEffect(() => {
    const connection = new HubConnectionBuilder().withUrl(backendUrl('/hubs/market')).withAutomaticReconnect().build()
    let stopped = false, retry: ReturnType<typeof setTimeout> | undefined
    connection.on('strategySignal', signal => latest.current.onSignal?.(signal))
    connection.on('paperTrade', trade => latest.current.onTrade?.(trade))
    connection.on('paperReset', () => latest.current.onReset?.())
    connection.onreconnecting(() => setConnected(false))
    connection.onreconnected(() => { setConnected(true); latest.current.onReconnect?.() })
    connection.onclose(() => { if (!stopped) { setConnected(false); retry = setTimeout(start, 5000) } })
    async function start() {
      if (stopped) return
      try { await connection.start(); if (!stopped) setConnected(true) }
      catch { if (!stopped) retry = setTimeout(start, 5000) }
    }
    void start()
    return () => { stopped = true; clearTimeout(retry); void connection.stop() }
  }, [])
  return { connected }
}
