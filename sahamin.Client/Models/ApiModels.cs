namespace sahamin.Client.Models;

public record RegisterRequest(string Username, string Password);

public record LoginRequest(string Username, string Password);

public record ApiResponse<T>(bool Success, string Message, T? Data);

public record AuthPayload(string Username);

public record PortfolioSummary(
    string Username,
    decimal TotalWealth,
    decimal CashBalance,
    List<HoldingSummary> Holdings,
    DateOnly AsOfDate);

public record HoldingSummary(
    string Ticker,
    string Name,
    decimal Quantity,
    decimal SellPrice,
    decimal PositionValue);

public record TradeRequest(
    string Username,
    string Ticker,
    decimal Quantity,
    decimal Price,
    string Side,
    DateOnly TradeDate);

public record TradeDto(
    int TradeId,
    string Username,
    string Ticker,
    string Name,
    decimal Quantity,
    decimal Price,
    string Side,
    DateOnly TradeDate);
