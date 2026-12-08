export function normalizeSymbol(input: string): string {
  const raw = input.trim().toUpperCase()
  if (!raw || !/^[A-Z0-9]{2,20}$/.test(raw)) throw new Error('Enter a valid pair, for example BTCUSDT.')
  // A bare base asset such as BTC or ETH is quoted in USDT.
  const quoted = ['USDT', 'USDC', 'BTC', 'ETH', 'BNB'].some(quote => raw.length > quote.length && raw.endsWith(quote))
  const symbol = quoted ? raw : `${raw}USDT`
  if (symbol.length > 20) throw new Error('The pair name is too long.')
  return symbol
}
