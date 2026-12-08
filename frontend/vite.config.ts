import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'
export default defineConfig({
  plugins: [react()],
  build: { rolldownOptions: { output: { codeSplitting: { groups: [
    { name: 'glisse', test: /node_modules\/glisse\// },
    { name: 'react', test: /node_modules\/(?:react|react-dom|scheduler|react-router|react-router-dom)\// }
  ] } } } },
  server: { port: 6000, strictPort: true, proxy: {
    '/api': process.env.TRADINGBOT_API_URL ?? 'http://localhost:5000',
    '/hubs': { target: process.env.TRADINGBOT_API_URL ?? 'http://localhost:5000', ws: true }
  } }
})
