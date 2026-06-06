import unittest

from investment_system import InvestmentManager


class InvestmentManagerTests(unittest.TestCase):
    def test_record_buy_updates_position_and_cost(self) -> None:
        manager = InvestmentManager()
        manager.record_transaction("AAPL", "buy", quantity=10, price=100.0, fee=5.0)

        self.assertEqual(manager.positions["AAPL"], 10)
        self.assertEqual(manager.financial_performance({"AAPL": 100.0})["invested_capital"], 1005.0)

    def test_sell_updates_realized_profit_loss(self) -> None:
        manager = InvestmentManager()
        manager.record_transaction("AAPL", "buy", quantity=10, price=100.0, fee=0.0)
        manager.record_transaction("AAPL", "sell", quantity=4, price=120.0, fee=2.0)

        self.assertEqual(manager.positions["AAPL"], 6)
        self.assertAlmostEqual(manager.realized_profit_loss, 78.0)

    def test_financial_performance_reports_unrealized_and_total(self) -> None:
        manager = InvestmentManager()
        manager.record_transaction("AAPL", "buy", quantity=10, price=100.0, fee=0.0)
        manager.record_transaction("AAPL", "sell", quantity=5, price=110.0, fee=0.0)

        performance = manager.financial_performance({"AAPL": 130.0})

        self.assertEqual(
            performance,
            {
                "invested_capital": 500.0,
                "market_value": 650.0,
                "realized_profit_loss": 50.0,
                "unrealized_profit_loss": 150.0,
                "total_profit_loss": 200.0,
            },
        )

    def test_sell_more_than_owned_raises_error(self) -> None:
        manager = InvestmentManager()
        manager.record_transaction("AAPL", "buy", quantity=2, price=100.0)

        with self.assertRaises(ValueError):
            manager.record_transaction("AAPL", "sell", quantity=3, price=120.0)

    def test_default_fee_is_zero(self) -> None:
        manager = InvestmentManager()
        tx = manager.record_transaction("BBCA", "buy", quantity=1, price=1000.0)
        self.assertEqual(tx.fee, 0.0)


if __name__ == "__main__":
    unittest.main()
