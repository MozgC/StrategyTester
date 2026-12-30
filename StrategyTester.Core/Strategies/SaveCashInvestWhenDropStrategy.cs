namespace StrategyTester;

/// <summary>
/// Each month we save X dollars, when the stock price drops by Y percent from the maximum in Z days, we invest all cash
/// </summary>
public class SaveCashInvestWhenDropStrategy : StrategyBase
{
	private readonly int _priceDropPercent;
	private readonly int _compareToMaxPriceInDaysPeriod;
	private          int _currentIndex;

	public SaveCashInvestWhenDropStrategy(string ticker, decimal amountEachMonth, int priceDropPercent, int compareToMaxPriceInDaysPeriod)
		: base(
			ticker,
			"SaveCashInvestWhenDropStrategy",
			$"Amount to save each month: {amountEachMonth:C}, Min Price Drop Percent: {priceDropPercent}%, Compare to maximum price in {compareToMaxPriceInDaysPeriod} days.",
			$"Amount each month = {amountEachMonth:C}, Drop % = {priceDropPercent}, Days = {compareToMaxPriceInDaysPeriod}",
			amountEachMonth)
	{
		_priceDropPercent              = priceDropPercent;
		_compareToMaxPriceInDaysPeriod = compareToMaxPriceInDaysPeriod;
	}

	protected override bool CalcDailyParametersAndDecideIfCanBuyOrSell(int currentIndex)
	{
		_currentIndex = currentIndex;
		return true;
	}

	protected override bool ShouldEnter()
	{
		var dp = DataPoints[_currentIndex];

		if (!IsMonthStart || dp.Date.Subtract(TimeSpan.FromDays(_compareToMaxPriceInDaysPeriod)) <= DataPoints[0].Date)
			return false;

		var (_, maxPrice) = StrategyHelpers.GetMinAndMaxPriceForPeriod(DataPoints, _currentIndex, _compareToMaxPriceInDaysPeriod);

		return dp.ClosingPrice <= maxPrice * ((decimal)(100 - _priceDropPercent) / 100);
	}

	protected override bool ShouldExit() => false;
}
