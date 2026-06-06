using sahamin.API.Models;

namespace sahamin.API.Services;

public class PortfolioStore : IPortfolioStore
{
    private readonly List<StockQuote> _quotes = new();
    private readonly List<Trade> _trades = new();
    private readonly object _gate = new();
    private int _nextTradeId = 1;

    public PortfolioStore()
    {
        _quotes.AddRange(new[]
        {
            new StockQuote("BBCA", "Bank Central Asia", 9000m, 9050m),
            new StockQuote("TLKM", "Telkom Indonesia", 4200m, 4250m),
            new StockQuote("ASII", "Astra International", 6400m, 6450m),
            new StockQuote("ANTM", "Aneka Tambang", 1800m, 1825m)
        });

        AddSeed("aan", "BBCA", 10000m, TradeSide.Buy, new DateOnly(2026, 5, 10), 8900m);
        AddSeed("aan", "BBCA", 2000m, TradeSide.Sell, new DateOnly(2026, 5, 18), 9050m);
        AddSeed("aan", "TLKM", 3000m, TradeSide.Buy, new DateOnly(2026, 5, 20), 4150m);
        AddSeed("budiyono", "ANTM", 200m, TradeSide.Buy, new DateOnly(2026, 5, 21), 1790m);
        AddSeed("cathline", "ASII", 150m, TradeSide.Buy, new DateOnly(2026, 5, 14), 6350m);
        AddSeed("cathline", "ASII", 20m, TradeSide.Sell, new DateOnly(2026, 5, 19), 6425m);
    }

    public PortfolioSummary GetSummary(string username)
    {
        username = username.Trim();
        var holdings = new List<HoldingSummary>();
        List<Trade> userTrades;

        lock (_gate)
        {
            userTrades = _trades
                .Where(t => t.Username.Equals(username, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        var grouped = userTrades
            .GroupBy(t => t.Ticker)
            .Select(group => new
            {
                Ticker = group.Key,
                Quantity = group.Sum(t => t.Side == TradeSide.Buy ? t.Quantity : -t.Quantity)
            })
            .Where(position => position.Quantity > 0)
            .ToList();

        foreach (var position in grouped)
        {
            var quote = _quotes.FirstOrDefault(q => q.Ticker.Equals(position.Ticker, StringComparison.OrdinalIgnoreCase));
            if (quote == null)
            {
                continue;
            }

            var positionValue = position.Quantity * quote.SellPrice;
            holdings.Add(new HoldingSummary(
                quote.Ticker,
                quote.Name,
                position.Quantity,
                quote.SellPrice,
                positionValue));
        }

        var holdingsValue = holdings.Sum(h => h.PositionValue);

        var cashBalance = 100_000_000m; // Saldo tunai awal
        foreach (var t in userTrades)
        {
            if (t.Side == TradeSide.Buy) cashBalance -= t.Quantity * t.Price;
            else cashBalance += t.Quantity * t.Price;
        }

        var total = holdingsValue + cashBalance;

        return new PortfolioSummary(
            username,
            total,
            cashBalance,
            holdings,
            DateOnly.FromDateTime(DateTime.Today));
    }

    public IReadOnlyList<TradeDto> GetTrades(string username)
    {
        username = username.Trim();

        lock (_gate)
        {
            return _trades
                .Where(t => t.Username.Equals(username, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(t => t.TradeDate)
                .ThenByDescending(t => t.TradeId)
                .Select(ToDto)
                .ToList();
        }
    }

    public bool TryAddTrade(TradeRequest request, out string error, out TradeDto? trade)
    {
        trade = null;
        if (!ValidateRequest(request, out error, out var side, out var ticker, out var tradeDate))
        {
            return false;
        }

        var quote = FindQuote(ticker);
        if (quote == null)
        {
            error = "Unknown ticker.";
            return false;
        }

        lock (_gate)
        {
            var newTrade = new Trade(
                _nextTradeId++,
                request.Username.Trim(),
                ticker,
                request.Quantity,
                side,
                tradeDate,
                request.Price);

            _trades.Add(newTrade);
            trade = ToDto(newTrade);
        }

        error = string.Empty;
        return true;
    }

    public bool TryUpdateTrade(int tradeId, TradeRequest request, out string error, out TradeDto? trade)
    {
        trade = null;
        if (!ValidateRequest(request, out error, out var side, out var ticker, out var tradeDate))
        {
            return false;
        }

        var quote = FindQuote(ticker);
        if (quote == null)
        {
            error = "Unknown ticker.";
            return false;
        }

        lock (_gate)
        {
            var index = _trades.FindIndex(t => t.TradeId == tradeId);
            if (index < 0)
            {
                error = "Trade not found.";
                return false;
            }

            var existing = _trades[index];
            if (!existing.Username.Equals(request.Username, StringComparison.OrdinalIgnoreCase))
            {
                error = "Trade not found.";
                return false;
            }

            var updated = existing with
            {
                Ticker = ticker,
                Quantity = request.Quantity,
                Side = side,
                TradeDate = tradeDate,
                Price = request.Price
            };

            _trades[index] = updated;
            trade = ToDto(updated);
        }

        error = string.Empty;
        return true;
    }

    public bool TryDeleteTrade(int tradeId, string username, out string error)
    {
        username = username.Trim();
        lock (_gate)
        {
            var index = _trades.FindIndex(t => t.TradeId == tradeId
                && t.Username.Equals(username, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
            {
                error = "Trade not found.";
                return false;
            }

            _trades.RemoveAt(index);
        }

        error = string.Empty;
        return true;
    }

    private TradeDto ToDto(Trade trade)
    {
        var quote = FindQuote(trade.Ticker);
        var name = quote?.Name ?? trade.Ticker;

        return new TradeDto(
            trade.TradeId,
            trade.Username,
            trade.Ticker,
            name,
            trade.Quantity,
            trade.Price,
            trade.Side == TradeSide.Buy ? "BUY" : "SELL",
            trade.TradeDate);
    }

    private StockQuote? FindQuote(string ticker)
    {
        return _quotes.FirstOrDefault(q => q.Ticker.Equals(ticker, StringComparison.OrdinalIgnoreCase));
    }

    private void AddSeed(
        string username,
        string ticker,
        decimal quantity,
        TradeSide side,
        DateOnly tradeDate,
        decimal price)
    {
        _trades.Add(new Trade(_nextTradeId++, username, ticker, quantity, side, tradeDate, price));
    }

    private static bool ValidateRequest(
        TradeRequest request,
        out string error,
        out TradeSide side,
        out string ticker,
        out DateOnly tradeDate)
    {
        side = TradeSide.Buy;
        ticker = NormalizeTicker(request.Ticker);
        tradeDate = request.TradeDate == default
            ? DateOnly.FromDateTime(DateTime.Today)
            : request.TradeDate;

        if (string.IsNullOrWhiteSpace(request.Username))
        {
            error = "Username is required.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(ticker))
        {
            error = "Ticker is required.";
            return false;
        }

        if (request.Quantity <= 0)
        {
            error = "Quantity must be greater than zero.";
            return false;
        }

        if (request.Price <= 0)
        {
            error = "Price must be greater than zero.";
            return false;
        }

        if (!TryParseSide(request.Side, out side))
        {
            error = "Side must be BUY or SELL.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static bool TryParseSide(string side, out TradeSide tradeSide)
    {
        if (side.Equals("BUY", StringComparison.OrdinalIgnoreCase))
        {
            tradeSide = TradeSide.Buy;
            return true;
        }

        if (side.Equals("SELL", StringComparison.OrdinalIgnoreCase))
        {
            tradeSide = TradeSide.Sell;
            return true;
        }

        tradeSide = TradeSide.Buy;
        return false;
    }

    private static string NormalizeTicker(string ticker)
    {
        return ticker?.Trim().ToUpperInvariant() ?? string.Empty;
    }

    private sealed record StockQuote(string Ticker, string Name, decimal BuyPrice, decimal SellPrice);

    private sealed record Trade(
        int TradeId,
        string Username,
        string Ticker,
        decimal Quantity,
        TradeSide Side,
        DateOnly TradeDate,
        decimal Price);

    private enum TradeSide
    {
        Buy,
        Sell
    }
}
