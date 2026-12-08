import { lazy, Suspense, useEffect, useState } from 'react'
import { Link, Navigate, Route, Routes, useLocation } from 'react-router-dom'
import { Activity, ArrowUpRight, ChartCandlestick, FlaskConical, LayoutDashboard, Send, Settings2, ShieldCheck, Sparkles, Wallet } from 'lucide-react'
import { Sidebar, SidebarContent, SidebarFooter, SidebarGroup, SidebarGroupContent, SidebarGroupLabel, SidebarHeader, SidebarInset, SidebarMenu, SidebarMenuButton, SidebarMenuItem, SidebarProvider, SidebarTrigger, Spinner, Toolbar, ToolbarTitle, useSidebar } from 'glisse'
import { useMarketHub } from './hooks/useMarketHub.ts'
import { marketStore } from './stores/market.ts'
const Dashboard = lazy(() => import('./pages/Dashboard.tsx'))
const MarketAnalysis = lazy(() => import('./pages/MarketAnalysis.tsx'))
const Strategies = lazy(() => import('./pages/Strategies.tsx'))
const Backtesting = lazy(() => import('./pages/Backtesting.tsx'))
const PaperTrading = lazy(() => import('./pages/PaperTrading.tsx'))
const Settings = lazy(() => import('./pages/Settings.tsx'))
const navigation = [
  { path: '/', name: 'Dashboard', icon: LayoutDashboard }, { path: '/analysis', name: 'Analysis', icon: ChartCandlestick },
  { path: '/strategies', name: 'Strategies', icon: Activity }, { path: '/backtesting', name: 'Backtesting', icon: FlaskConical },
  { path: '/paper', name: 'Paper Trading', icon: Wallet }, { path: '/settings', name: 'Settings', icon: Settings2 }
]
export default function App() {
  const { pathname } = useLocation()
  const [sidebarOpen, setSidebarOpen] = useState(() => window.innerWidth >= 900)
  useEffect(() => {
    const query = window.matchMedia('(min-width: 900px)')
    const update = () => setSidebarOpen(query.matches)
    query.addEventListener('change', update)
    return () => query.removeEventListener('change', update)
  }, [])
  const { connected } = useMarketHub({ onSignal: marketStore.setSignal })
  const current = navigation.find(item => item.path === pathname)
  return <>
    <img className="app-backdrop" data-glisse-backdrop="" src="/aurora.svg" alt="" aria-hidden="true" />
    <SidebarProvider className="workspace" open={sidebarOpen} onOpenChange={setSidebarOpen} breakpoint={900}>
      <Sidebar className="app-sidebar" collapsible="offcanvas">
        <SidebarHeader><Link to="/" className="brand" aria-label="TradingBot home"><span className="brand-mark"><ChartCandlestick /></span><span>TradingBot<small>MARKET WORKSPACE</small></span></Link></SidebarHeader>
        <SidebarContent><SidebarGroup><SidebarGroupLabel>WORKSPACE</SidebarGroupLabel><SidebarGroupContent><SidebarMenu>
          <NavigationRows pathname={pathname} />
        </SidebarMenu></SidebarGroupContent></SidebarGroup></SidebarContent>
        <SidebarFooter><div className="sidebar-note"><div><Send /><span>TELEGRAM ALERTS</span></div><strong>BTCUSDT <span>15m</span></strong><Link to="/settings">Manage notifications <ArrowUpRight /></Link></div><div className="sidebar-bottom"><ShieldCheck /><span>Paper trading workspace</span></div></SidebarFooter>
      </Sidebar>
      <SidebarInset className="workspace-main">
        <div className="topbar"><Toolbar aria-label="Workspace toolbar" items={[<SidebarTrigger key="trigger" aria-label="Toggle navigation" />, <ToolbarTitle key="title" title={current?.name ?? 'Workspace'} subtitle="TradingBot" />, 'spacer', <span key="status" className="connection"><span className={`status ${connected ? '' : 'offline'}`} />{connected ? 'Live notifications connected' : 'Connecting notifications…'}</span>, <span key="mode" className="mode-pill"><ShieldCheck />Paper Mode</span>]} /></div>
        <div className="page-content"><Suspense fallback={<div className="page-loading"><Spinner /> Loading workspace…</div>}><Routes>
          <Route path="/" element={<Dashboard />} /><Route path="/analysis" element={<MarketAnalysis />} /><Route path="/strategies" element={<Strategies />} /><Route path="/backtesting" element={<Backtesting />} /><Route path="/paper" element={<PaperTrading />} /><Route path="/settings" element={<Settings />} /><Route path="*" element={<Navigate to="/" replace />} />
        </Routes></Suspense></div>
        <footer><span><ShieldCheck />Paper execution only. Educational and research use.</span><span>TradingBot <Sparkles /> Glisse</span></footer>
      </SidebarInset>
    </SidebarProvider>
  </>
}

function NavigationRows({ pathname }: { pathname: string }) {
  const { isMobile, setOpenMobile } = useSidebar()
  return navigation.map(({ path, name, icon: Icon }) => <SidebarMenuItem key={path}><SidebarMenuButton render={<Link to={path} onClick={() => { if (isMobile) setOpenMobile(false) }} />} isActive={pathname === path}><Icon aria-hidden="true" /><span>{name}</span></SidebarMenuButton></SidebarMenuItem>)
}
