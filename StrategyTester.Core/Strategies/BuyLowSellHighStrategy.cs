namespace StrategyTester;

/// <summary>
/// Buys on day 1, sells when the price is percentDiff above the buy price, buys again near the low of the period.
/// Monthly deposits wait as cash for the next buy signal, so they don't move the current sell target.
/// </summary>
public class BuyLowSellHighStrategy : StrategyBase
{
	private readonly int     _periodInDays;
	private readonly decimal _percentDiff;
	private          int     _currentIndex;

	public BuyLowSellHighStrategy(string ticker, decimal amountEachMonth, int periodInDays, decimal percentDiff)
		: base(
			ticker,
			$"Buy low & sell high ({periodInDays} days, {percentDiff}%)",
			$"Sell when up {percentDiff}%, buy again near the {periodInDays}-day low",
			$"Days = {periodInDays}, Percent = {percentDiff}",
			amountEachMonth)
	{
		_periodInDays     = periodInDays;
		_percentDiff      = percentDiff;
		HoldingPeriodDays = 0;
	}

	protected override bool CalcDailyParametersAndDecideIfCanBuyOrSell(int currentIndex)
	{
		_currentIndex = currentIndex;
		return true;
	}

	protected override bool ShouldEnter()
	{
		if (Shares > 0 || _currentIndex == StartIndex)
			return false;

		var (min, max) = StrategyHelpers.GetMinAndMaxPriceForPeriod(DataPoints, _currentIndex, _periodInDays);

		return DataPoints[_currentIndex].ClosingPrice <= (max - min) / 10 + min;
	}

	protected override bool ShouldExit() =>
		LastBuy != null && DataPoints[_currentIndex].ClosingPrice >= LastBuy.ClosingPrice * (1 + _percentDiff / 100);
}
