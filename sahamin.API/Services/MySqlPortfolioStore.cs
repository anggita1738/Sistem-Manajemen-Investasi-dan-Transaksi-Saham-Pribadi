using MySqlConnector;
using sahamin.API.Models;

namespace sahamin.API.Services;

public sealed class MySqlPortfolioStore : IPortfolioStore
{
    private readonly string _connectionString;

    public MySqlPortfolioStore(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("Sahamin")
            ?? throw new InvalidOperationException("Connection string 'Sahamin' is not configured.");
    }

    public PortfolioSummary GetSummary(string username)
    {
        username = username.Trim();
        var holdings = new List<HoldingSummary>();

        using var connection = CreateConnection();
        connection.Open();

        var customerId = TryGetCustomerId(connection, username);
        var asOfDate = GetAsOfDate(connection);

        if (customerId == null)
        {
            return new PortfolioSummary(username, 100_000_000m, 100_000_000m, holdings, asOfDate);
        }

        decimal cashBalance = 100_000_000m;
        using (var cashCmd = connection.CreateCommand())
        {
            cashCmd.CommandText = @"
SELECT COALESCE(SUM(CASE WHEN side = 'BUY' THEN -(quantity * price) ELSE (quantity * price) END), 0)
FROM trades
WHERE customer_id = @customerId;";
            cashCmd.Parameters.AddWithValue("@customerId", customerId.Value);
            var netCashObj = cashCmd.ExecuteScalar();
            if (netCashObj != null && netCashObj != DBNull.Value)
            {
                cashBalance += Convert.ToDecimal(netCashObj);
            }
        }

        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT
  s.ticker,
  s.name,
  p.net_qty AS quantity,
  COALESCE(lp.sell_price, 0) AS sell_price,
  (p.net_qty * COALESCE(lp.sell_price, 0)) AS position_value
FROM (
  SELECT
    t.stock_id,
    SUM(CASE WHEN t.side = 'BUY' THEN t.quantity ELSE -t.quantity END) AS net_qty
  FROM trades t
  WHERE t.customer_id = @customerId
  GROUP BY t.stock_id
) p
JOIN stocks s ON s.stock_id = p.stock_id
LEFT JOIN (
  SELECT sp.stock_id, sp.sell_price
  FROM stock_prices sp
  JOIN (
    SELECT stock_id, MAX(price_date) AS max_price_date
    FROM stock_prices
    GROUP BY stock_id
  ) latest
    ON latest.stock_id = sp.stock_id
   AND latest.max_price_date = sp.price_date
) lp ON lp.stock_id = p.stock_id
WHERE p.net_qty > 0
ORDER BY position_value DESC;";
        command.Parameters.AddWithValue("@customerId", customerId.Value);

        using var reader = command.ExecuteReader();
        var ordTicker = reader.GetOrdinal("ticker");
        var ordName = reader.GetOrdinal("name");
        var ordQuantity = reader.GetOrdinal("quantity");
        var ordSellPrice = reader.GetOrdinal("sell_price");
        var ordPositionValue = reader.GetOrdinal("position_value");

        while (reader.Read())
        {
            var ticker = reader.GetString(ordTicker);
            var name = reader.GetString(ordName);
            var quantity = reader.GetDecimal(ordQuantity);
            var sellPrice = reader.GetDecimal(ordSellPrice);
            var positionValue = reader.GetDecimal(ordPositionValue);

            holdings.Add(new HoldingSummary(ticker, name, quantity, sellPrice, positionValue));
        }

        var holdingsValue = holdings.Sum(h => h.PositionValue);
        var total = holdingsValue + cashBalance;
        return new PortfolioSummary(username, total, cashBalance, holdings, asOfDate);
    }

    public IReadOnlyList<TradeDto> GetTrades(string username)
    {
        username = username.Trim();

        using var connection = CreateConnection();
        connection.Open();

        var customerId = TryGetCustomerId(connection, username);
        if (customerId == null)
        {
            return Array.Empty<TradeDto>();
        }

        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT
  t.trade_id,
  s.ticker,
  s.name,
  t.quantity,
  t.price,
  t.side,
  t.trade_date
FROM trades t
JOIN stocks s ON s.stock_id = t.stock_id
WHERE t.customer_id = @customerId
ORDER BY t.trade_date DESC, t.trade_id DESC;";
        command.Parameters.AddWithValue("@customerId", customerId.Value);

        using var reader = command.ExecuteReader();
        var ordTradeId = reader.GetOrdinal("trade_id");
        var ordTicker = reader.GetOrdinal("ticker");
        var ordName = reader.GetOrdinal("name");
        var ordQuantity = reader.GetOrdinal("quantity");
        var ordPrice = reader.GetOrdinal("price");
        var ordSide = reader.GetOrdinal("side");
        var ordTradeDate = reader.GetOrdinal("trade_date");

        var trades = new List<TradeDto>();
        while (reader.Read())
        {
            var tradeId = reader.GetInt32(ordTradeId);
            var ticker = reader.GetString(ordTicker);
            var name = reader.GetString(ordName);
            var quantity = reader.GetDecimal(ordQuantity);
            var price = reader.GetDecimal(ordPrice);
            var side = reader.GetString(ordSide);
            var tradeDate = DateOnly.FromDateTime(reader.GetDateTime(ordTradeDate));

            trades.Add(new TradeDto(tradeId, username, ticker, name, quantity, price, side, tradeDate));
        }

        return trades;
    }

    public bool TryAddTrade(TradeRequest request, out string error, out TradeDto? trade)
    {
        trade = null;

        if (!ValidateRequest(request, out error, out var side, out var ticker, out var tradeDate))
        {
            return false;
        }

        using var connection = CreateConnection();
        connection.Open();

        var stockInfo = GetOrCreateStock(connection, ticker);
        var customerId = GetOrCreateCustomerId(connection, request.Username.Trim());

        using var command = connection.CreateCommand();
        command.CommandText = @"
INSERT INTO trades (customer_id, stock_id, trade_date, side, quantity, price)
VALUES (@customerId, @stockId, @tradeDate, @side, @quantity, @price);";

        command.Parameters.AddWithValue("@customerId", customerId);
        command.Parameters.AddWithValue("@stockId", stockInfo.StockId);
        command.Parameters.AddWithValue("@tradeDate", tradeDate.ToDateTime(TimeOnly.MinValue));
        command.Parameters.AddWithValue("@side", side);
        command.Parameters.AddWithValue("@quantity", request.Quantity);
        command.Parameters.AddWithValue("@price", request.Price);
        command.ExecuteNonQuery();

        var tradeId = checked((int)command.LastInsertedId);
        trade = new TradeDto(tradeId, request.Username.Trim(), stockInfo.Ticker, stockInfo.Name, request.Quantity, request.Price, side, tradeDate);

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

        using var connection = CreateConnection();
        connection.Open();

        var customerId = TryGetCustomerId(connection, request.Username.Trim());
        if (customerId == null)
        {
            error = "Trade not found.";
            return false;
        }

        var stockInfo = GetOrCreateStock(connection, ticker);

        using var command = connection.CreateCommand();
        command.CommandText = @"
UPDATE trades
SET
  stock_id = @stockId,
  trade_date = @tradeDate,
  side = @side,
  quantity = @quantity,
  price = @price
WHERE trade_id = @tradeId
  AND customer_id = @customerId;";

        command.Parameters.AddWithValue("@stockId", stockInfo.StockId);
        command.Parameters.AddWithValue("@tradeDate", tradeDate.ToDateTime(TimeOnly.MinValue));
        command.Parameters.AddWithValue("@side", side);
        command.Parameters.AddWithValue("@quantity", request.Quantity);
        command.Parameters.AddWithValue("@price", request.Price);
        command.Parameters.AddWithValue("@tradeId", tradeId);
        command.Parameters.AddWithValue("@customerId", customerId.Value);

        var affected = command.ExecuteNonQuery();
        if (affected <= 0)
        {
            error = "Trade not found.";
            return false;
        }

        trade = new TradeDto(tradeId, request.Username.Trim(), stockInfo.Ticker, stockInfo.Name, request.Quantity, request.Price, side, tradeDate);
        error = string.Empty;
        return true;
    }

    public bool TryDeleteTrade(int tradeId, string username, out string error)
    {
        username = username.Trim();

        using var connection = CreateConnection();
        connection.Open();

        var customerId = TryGetCustomerId(connection, username);
        if (customerId == null)
        {
            error = "Trade not found.";
            return false;
        }

        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM trades WHERE trade_id = @tradeId AND customer_id = @customerId;";
        command.Parameters.AddWithValue("@tradeId", tradeId);
        command.Parameters.AddWithValue("@customerId", customerId.Value);

        var affected = command.ExecuteNonQuery();
        if (affected <= 0)
        {
            error = "Trade not found.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private MySqlConnection CreateConnection() => new(_connectionString);

    private static int? TryGetCustomerId(MySqlConnection connection, string username)
    {
        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT customer_id
FROM customers
WHERE LOWER(full_name) = LOWER(@username)
   OR LOWER(email) = LOWER(@username)
LIMIT 1;";
        command.Parameters.AddWithValue("@username", username);

        var result = command.ExecuteScalar();
        if (result == null || result is DBNull)
        {
            return null;
        }

        return Convert.ToInt32(result);
    }

    private static int GetOrCreateCustomerId(MySqlConnection connection, string username)
    {
        var existing = TryGetCustomerId(connection, username);
        if (existing.HasValue)
        {
            return existing.Value;
        }

        var fullName = username;
        var email = username.Contains('@', StringComparison.Ordinal)
            ? username
            : $"{username}@local";

        for (var attempt = 0; attempt < 3; attempt++)
        {
            using var insert = connection.CreateCommand();
            insert.CommandText = "INSERT INTO customers (full_name, email) VALUES (@fullName, @email);";
            insert.Parameters.AddWithValue("@fullName", fullName);
            insert.Parameters.AddWithValue("@email", email);

            try
            {
                insert.ExecuteNonQuery();
                return checked((int)insert.LastInsertedId);
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                email = $"{username}+{Guid.NewGuid().ToString("N")[..8]}@local";
            }
        }

        throw new InvalidOperationException("Unable to create customer record.");
    }

    private static StockInfo GetOrCreateStock(MySqlConnection connection, string ticker)
    {
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT stock_id, ticker, name FROM stocks WHERE ticker = @ticker LIMIT 1;";
            command.Parameters.AddWithValue("@ticker", ticker);

            using var reader = command.ExecuteReader();
            if (reader.Read())
            {
                return new StockInfo(reader.GetInt32(0), reader.GetString(1), reader.GetString(2));
            }
        }

        // Doesn't exist, create it
        using (var insert = connection.CreateCommand())
        {
            insert.CommandText = "INSERT INTO stocks (ticker, name) VALUES (@ticker, @name);";
            insert.Parameters.AddWithValue("@ticker", ticker);
            insert.Parameters.AddWithValue("@name", ticker);

            try
            {
                insert.ExecuteNonQuery();
                return new StockInfo(checked((int)insert.LastInsertedId), ticker, ticker);
            }
            catch (MySqlException ex) when (ex.Number == 1062) // Duplicate entry
            {
                // Another thread might have inserted it
                using var command = connection.CreateCommand();
                command.CommandText = "SELECT stock_id, ticker, name FROM stocks WHERE ticker = @ticker LIMIT 1;";
                command.Parameters.AddWithValue("@ticker", ticker);

                using var reader = command.ExecuteReader();
                if (reader.Read())
                {
                    return new StockInfo(reader.GetInt32(0), reader.GetString(1), reader.GetString(2));
                }
                throw;
            }
        }
    }

    private static DateOnly GetAsOfDate(MySqlConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT MAX(price_date) FROM stock_prices;";
        var result = command.ExecuteScalar();

        if (result == null || result is DBNull)
        {
            return DateOnly.FromDateTime(DateTime.Today);
        }

        if (result is DateTime dt)
        {
            return DateOnly.FromDateTime(dt);
        }

        return DateOnly.FromDateTime(Convert.ToDateTime(result));
    }

    private static bool ValidateRequest(
        TradeRequest request,
        out string error,
        out string side,
        out string ticker,
        out DateOnly tradeDate)
    {
        side = "BUY";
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

        if (!TryNormalizeSide(request.Side, out side))
        {
            error = "Side must be BUY or SELL.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static bool TryNormalizeSide(string side, out string normalized)
    {
        if (side.Equals("BUY", StringComparison.OrdinalIgnoreCase))
        {
            normalized = "BUY";
            return true;
        }

        if (side.Equals("SELL", StringComparison.OrdinalIgnoreCase))
        {
            normalized = "SELL";
            return true;
        }

        normalized = "BUY";
        return false;
    }

    private static string NormalizeTicker(string ticker)
    {
        return ticker?.Trim().ToUpperInvariant() ?? string.Empty;
    }

    private readonly record struct StockInfo(int StockId, string Ticker, string Name);
}
