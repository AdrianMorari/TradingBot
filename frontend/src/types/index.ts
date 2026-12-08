export type OrderSide = 'Buy' | 'Sell'

export interface Candle {
  openTime: string
  closeTime: string
  open: number
  high: number
  low: number
  close: number
  volume: number
  quoteVolume: number
  numberOfTrades: number
}

export interface IndicatorSnapshot {
  timestamp: string
  ema9?: number | null
  ema21?: number | null
  ema50?: number | null
  ema200?: number | null
  rsi14?: number | null
  macd?: number | null
  macdSignal?: number | null
  macdHistogram?: number | null
  bollingerUpper?: number | null
  bollingerMiddle?: number | null
  bollingerLower?: number | null
  atr14?: number | null
  vwap?: number | null
  volumeMa?: number | null
  stochRsi?: number | null
}

export interface StrategySignal {
  strategyName: string
  symbol: string
  interval: string
  action: 'Hold' | 'Buy' | 'Sell' | 'Exit'
  price: number
  reason: string
  createdAt: string
}

export interface Ticker {
  symbol: string
  price: number
  priceChangePercent: number
  volume: number
}

export interface PaperAccount { cashBalance: number; equity: number; dailyRealizedPnl: number }
export interface PaperPosition { id: number; symbol: string; quantity: number; entryPrice: number; stopLoss?: number | null; takeProfit?: number | null }
export interface PaperTrade { id: number; symbol: string; side: OrderSide; quantity: number; price: number; fee: number; realizedPnl: number; createdAt: string }
export interface StrategyDescriptor { name: string; description: string }
export interface BacktestResult { totalReturnPercent: number; numberOfTrades: number; winRate: number; profitFactor: number | null; maxDrawdownPercent: number; averageTrade: number; equityCurve: { timestamp: string; equity: number }[]; trades: BacktestTrade[]; dataStart: string; dataEnd: string; candleCount: number }

export interface RiskOptions {
  maxRiskPerTradePercent: number
  maxOpenPositions: number
  maxDailyLossPercent: number
  riskRewardRatio: number
  emergencyStop: boolean
}
export interface Settings {
  binanceTestnetEnabled: boolean
  marketDataTestnetEnabled: boolean
  realTradingEnabled: boolean
  binanceKeysConfigured: boolean
  risk: RiskOptions
  disclaimer: string
}
export interface OrderRequest {
  symbol: string
  side: OrderSide
  quantity: number
  price: number
  stopLoss: number | null
  takeProfit: number | null
}
export interface BacktestRequest {
  symbol: string
  interval: string
  strategyName: string
  initialBalance: number
  feePercent: number
  slippagePercent: number
  start?: string
  end?: string
}
export interface BacktestTrade {
  symbol: string
  quantity: number
  entryPrice: number
  exitPrice: number
  pnl: number
  openedAt: string
  closedAt: string
}
export interface ChartArrow { timestamp: string; action: 'Buy' | 'Sell'; confirmedAt: string }

export interface MarketSnapshot {
  candles: Candle[]
  markers: ChartArrow[]
  indicators: IndicatorSnapshot[]
  ticker: Ticker
  signal: StrategySignal
}

export interface TelegramStatus {
  enabled: boolean
  configured: boolean
  symbol: string
  interval: string
  strategies: string[]
}
