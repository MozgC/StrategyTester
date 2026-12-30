namespace StrategyTester;

public class DcaStrategy : StrategyBase
{
	public DcaStrategy(string ticker, decimal amountEachMonth)
		: base(
			ticker,
			"Dollar-Cost Averaging",
			$"Dollar-Cost Averaging, amount to invest each month: {amountEachMonth:C}",
			$"Amount each month = {amountEachMonth:C}",
			amountEachMonth)
	{
	}

	protected override bool CalcDailyParametersAndDecideIfCanBuyOrSell(int currentIndex) => true;

	protected override bool ShouldEnter() => IsMonthStart;

	protected override bool ShouldExit() => false;
}
