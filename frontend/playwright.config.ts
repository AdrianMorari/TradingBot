import { defineConfig } from '@playwright/test'
export default defineConfig({
  testDir: './e2e', fullyParallel: false, workers: 1,
  use: { baseURL: 'http://127.0.0.1:5174', headless: true, trace: 'retain-on-failure' },
  webServer: [
    {
      command: `${process.env.TRADINGBOT_DOTNET ?? 'dotnet'} bin/Debug/net10.0/TradingBot.Api.dll --urls http://127.0.0.1:5001`,
      cwd: '../src/TradingBot.Api', url: 'http://127.0.0.1:5001/health', timeout: 60000,
      env: { Telegram__Enabled: 'false', Telegram__BotToken: '', Telegram__ChatId: '', ConnectionStrings__Default: `Data Source=/tmp/tradingbot-e2e-${process.pid}.db;Pooling=False`, Cors__Origins__0: 'http://127.0.0.1:5174' }
    },
    {
      command: 'npm run dev -- --port 5174 --bypass-lock', url: 'http://127.0.0.1:5174', timeout: 60000,
      env: { TRADINGBOT_API_URL: 'http://127.0.0.1:5001' }
    }
  ]
})
