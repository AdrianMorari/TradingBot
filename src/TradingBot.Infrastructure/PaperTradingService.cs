using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TradingBot.Application;
using TradingBot.Domain;

namespace TradingBot.Infrastructure;

public sealed class PaperTradingService(TradingBotDbContext db, IRiskSettingsService settings,
    IOptions<PaperTradingOptions> options, IBinanceMarketDataClient market, TimeProvider clock) : IPaperTradingService
{
    private readonly PaperTradingOptions _options = options.Value;

    public async Task<PaperAccount> GetAccountAsync(CancellationToken ct)
    {
        // Fetch quotes before taking the SQLite write lock, then re-read the account and positions atomically.
        var symbols = await db.PaperPositions.AsNoTracking().Select(p => p.Symbol).Distinct().ToListAsync(ct);
        var quotes = new Dictionary<string, decimal>();
        foreach (var symbol in symbols) quotes[symbol] = (await market.GetTickerAsync(symbol, ct)).Price;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var account = await EnsureAccountAsync(ct);
        var positions = await db.PaperPositions.AsNoTracking().ToListAsync(ct);
        account.Equity = account.CashBalance + positions.Sum(p => p.Quantity * quotes.GetValueOrDefault(p.Symbol, p.EntryPrice));
        account.MaxEquity = Math.Max(account.MaxEquity, account.Equity);
        account.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return account;
    }

    public async Task<IReadOnlyList<PaperPosition>> GetPositionsAsync(CancellationToken ct) =>
        await db.PaperPositions.AsNoTracking().OrderByDescending(p => p.Id).ToListAsync(ct);
    public async Task<IReadOnlyList<PaperTrade>> GetTradesAsync(CancellationToken ct) =>
        await db.PaperTrades.AsNoTracking().OrderByDescending(t => t.Id).Take(200).ToListAsync(ct);

    public async Task<PaperTrade> PlaceOrderAsync(OrderRequest request, CancellationToken ct)
    {
        Validation.Order(request);
        var symbol = Validation.Symbol(request.Symbol);
        // SQLite's immediate transaction serializes orders and resets across request scopes/processes.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var account = await EnsureAccountAsync(ct);
        var positions = await db.PaperPositions.OrderBy(p => p.Id).ToListAsync(ct);
        var price = request.Price!.Value;
        var execution = price * (1m + (request.Side == OrderSide.Buy ? 1 : -1) * _options.SlippagePercent / 100m);
        decimal quantity, fee, pnl = 0;
        if (request.Side == OrderSide.Buy)
        {
            var risk = new RiskManager(Options.Create(await settings.GetAsync(ct)));
            var decision = risk.Evaluate(account.CashBalance, positions.Count, account.DailyRealizedPnl,
                execution, request.StopLoss, 0, OrderSide.Buy);
            if (!decision.IsAllowed) throw new TradingConflictException(decision.Reason);
            if (request.TakeProfit.HasValue && request.TakeProfit <= execution)
                throw new ArgumentException("Buy take profit must be above the execution price including slippage.");
            if (request.Quantity > decision.PositionSize) throw new TradingConflictException("Requested quantity exceeds the risk limit. Reduce it or use zero for automatic size.");
            quantity = request.Quantity == 0 ? decision.PositionSize : request.Quantity;
            var notional = quantity * execution;
            fee = notional * _options.FeePercent / 100m;
            if (account.CashBalance < notional + fee) throw new TradingConflictException("Insufficient paper cash balance.");
            account.CashBalance -= notional + fee;
            var position = new PaperPosition { Symbol = symbol, Quantity = quantity, EntryPrice = execution,
                EntryFeeRemaining = fee, StopLoss = decision.StopLoss, TakeProfit = request.TakeProfit ?? decision.TakeProfit,
                OpenedAt = clock.GetUtcNow() };
            db.PaperPositions.Add(position);
            positions.Add(position);
        }
        else
        {
            var lots = positions.Where(p => p.Symbol == symbol).ToList();
            var available = lots.Sum(p => p.Quantity);
            if (available <= 0) throw new TradingConflictException("No open paper position for symbol.");
            if (request.Quantity > available) throw new TradingConflictException("Requested quantity exceeds the open position.");
            quantity = request.Quantity == 0 ? available : request.Quantity;
            var remaining = quantity;
            foreach (var lot in lots)
            {
                var sold = Math.Min(remaining, lot.Quantity);
                var entryFee = lot.EntryFeeRemaining * sold / lot.Quantity;
                pnl += sold * (execution - lot.EntryPrice) - entryFee;
                lot.EntryFeeRemaining -= entryFee;
                lot.Quantity -= sold;
                remaining -= sold;
                if (lot.Quantity == 0) { db.PaperPositions.Remove(lot); positions.Remove(lot); }
                if (remaining == 0) break;
            }
            var proceeds = quantity * execution;
            fee = proceeds * _options.FeePercent / 100m;
            pnl -= fee;
            account.CashBalance += proceeds - fee;
            account.DailyRealizedPnl += pnl;
        }
        account.Equity = account.CashBalance + positions.Sum(p => p.Quantity * (p.Symbol == symbol ? execution : p.EntryPrice));
        account.MaxEquity = Math.Max(account.MaxEquity, account.Equity);
        account.UpdatedAt = clock.GetUtcNow();
        var trade = new PaperTrade { Symbol = symbol, Side = request.Side, Quantity = quantity, Price = execution,
            Fee = fee, Slippage = Math.Abs(execution - price), RealizedPnl = pnl, CreatedAt = clock.GetUtcNow() };
        db.PaperTrades.Add(trade);
        db.AuditLogs.Add(new AuditLog { Mode = TradeMode.Paper, Action = $"Paper {request.Side}", Symbol = symbol,
            Details = FormattableString.Invariant($"Quantity={quantity}, Price={execution}, Fee={fee}, PnL={pnl}") });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return trade;
    }

    public async Task ResetAsync(CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        db.PaperPositions.RemoveRange(await db.PaperPositions.ToListAsync(ct));
        db.PaperTrades.RemoveRange(await db.PaperTrades.ToListAsync(ct));
        var account = await EnsureAccountAsync(ct);
        account.InitialBalance = account.CashBalance = account.Equity = account.MaxEquity = _options.InitialBalance;
        account.DailyRealizedPnl = 0;
        account.DailyPnlDate = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        account.UpdatedAt = clock.GetUtcNow();
        db.AuditLogs.Add(new AuditLog { Mode = TradeMode.Paper, Action = "Paper reset", Details = "Paper account reset; audit history retained." });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    private async Task<PaperAccount> EnsureAccountAsync(CancellationToken ct)
    {
        var account = await db.PaperAccounts.SingleOrDefaultAsync(ct);
        if (account is null)
        {
            account = new PaperAccount { Id = 1, InitialBalance = _options.InitialBalance, CashBalance = _options.InitialBalance,
                Equity = _options.InitialBalance, MaxEquity = _options.InitialBalance };
            db.PaperAccounts.Add(account);
        }
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        if (account.DailyPnlDate != today) { account.DailyRealizedPnl = 0; account.DailyPnlDate = today; }
        return account;
    }
}
