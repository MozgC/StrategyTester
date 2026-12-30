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

	public override IReadOnlyList<(string Name, string Value)> Parameters => []; // nothing is optimized

	protected override bool CalcDailyParametersAndDecideIfCanBuyOrSell(int currentIndex) => true;

	protected override bool ShouldEnter() => IsMonthStart;

	protected override bool ShouldExit() => false;

	/// <summary>DCA has no parameters to optimize, so its grid has one entry.</summary>
	public static WalkForwardSetup WalkForwardSetup => new(
		StrategyName:       "DCA",
		GenerateStrategies: (ticker, amountEachMonth) => [new DcaStrategy(ticker, amountEachMonth)],
		InSampleFilter:     _ => true,
		OutOfSampleFilter:  r => r.FinalProfitRatio > 1,
		IsLastBetter:       x => x.last.FinalInvestment > x.best.FinalInvestment);
}
