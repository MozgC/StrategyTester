namespace StrategyTester;

/// <summary>Buys once on day 1 and never again, so it takes no monthly deposits.</summary>
public class BuyAndHoldStrategy : StrategyBase
{
	public BuyAndHoldStrategy(string ticker) : base(ticker, "Buy & Hold", "Buy on the first day and hold", "")
	{
	}

	protected override bool CalcDailyParametersAndDecideIfCanBuyOrSell(int currentIndex) => true;

	protected override bool ShouldEnter() => false;

	protected override bool ShouldExit() => false;
}
