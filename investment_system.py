from __future__ import annotations

from dataclasses import dataclass, field
from datetime import datetime, timezone
from typing import Dict, List, Literal


TransactionType = Literal["buy", "sell"]


@dataclass(frozen=True)
class Transaction:
    symbol: str
    transaction_type: TransactionType
    quantity: int
    price: float
    fee: float = 0.0
    timestamp: datetime = field(default_factory=lambda: datetime.now(timezone.utc))

    @property
    def total(self) -> float:
        return self.quantity * self.price + self.fee


class InvestmentManager:
    def __init__(self) -> None:
        self.transactions: List[Transaction] = []
        self.positions: Dict[str, int] = {}
        self._position_costs: Dict[str, float] = {}
        self.realized_profit_loss: float = 0.0

    def record_transaction(
        self,
        symbol: str,
        transaction_type: TransactionType,
        quantity: int,
        price: float,
        fee: float = 0.0,
    ) -> Transaction:
        symbol = symbol.upper().strip()
        if not symbol:
            raise ValueError("symbol must not be empty")
        if transaction_type not in {"buy", "sell"}:
            raise ValueError("transaction_type must be 'buy' or 'sell'")
        if quantity <= 0:
            raise ValueError("quantity must be positive")
        if price <= 0:
            raise ValueError("price must be positive")
        if fee < 0:
            raise ValueError("fee must be non-negative")

        tx = Transaction(
            symbol=symbol,
            transaction_type=transaction_type,
            quantity=quantity,
            price=price,
            fee=fee,
        )

        current_quantity = self.positions.get(symbol, 0)
        current_cost = self._position_costs.get(symbol, 0.0)

        if transaction_type == "buy":
            self.positions[symbol] = current_quantity + quantity
            self._position_costs[symbol] = current_cost + tx.total
        else:
            if quantity > current_quantity:
                raise ValueError("cannot sell more shares than currently owned")
            average_cost = current_cost / current_quantity
            cost_removed = average_cost * quantity
            proceeds = quantity * price - fee
            self.realized_profit_loss += proceeds - cost_removed
            new_quantity = current_quantity - quantity
            self.positions[symbol] = new_quantity
            self._position_costs[symbol] = current_cost - cost_removed

        self.transactions.append(tx)
        return tx

    def portfolio_market_value(self, market_prices: Dict[str, float]) -> float:
        value = 0.0
        for symbol, quantity in self.positions.items():
            if quantity <= 0:
                continue
            if symbol not in market_prices:
                continue
            value += quantity * market_prices[symbol]
        return value

    def financial_performance(self, market_prices: Dict[str, float]) -> Dict[str, float]:
        invested_capital = sum(
            self._position_costs.get(symbol, 0.0)
            for symbol, quantity in self.positions.items()
            if quantity > 0
        )
        market_value = self.portfolio_market_value(market_prices)
        unrealized_profit_loss = market_value - invested_capital
        total_profit_loss = self.realized_profit_loss + unrealized_profit_loss

        return {
            "invested_capital": round(invested_capital, 2),
            "market_value": round(market_value, 2),
            "realized_profit_loss": round(self.realized_profit_loss, 2),
            "unrealized_profit_loss": round(unrealized_profit_loss, 2),
            "total_profit_loss": round(total_profit_loss, 2),
        }
