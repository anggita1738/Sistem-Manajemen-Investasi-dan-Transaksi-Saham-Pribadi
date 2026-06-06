using sahamin.API.Models;

namespace sahamin.API.Services;

public interface IPortfolioStore
{
    PortfolioSummary GetSummary(string username);

    IReadOnlyList<TradeDto> GetTrades(string username);

    bool TryAddTrade(TradeRequest request, out string error, out TradeDto? trade);

    bool TryUpdateTrade(int tradeId, TradeRequest request, out string error, out TradeDto? trade);

    bool TryDeleteTrade(int tradeId, string username, out string error);
}
