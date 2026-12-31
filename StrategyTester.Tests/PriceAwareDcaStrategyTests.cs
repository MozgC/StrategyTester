using static StrategyTester.Tests.TestUtil;

namespace StrategyTester.Tests;

public class PriceAwareDcaStrategyTests
{
	// 2 day average, 5% band, nothing when high, 3 amounts when low
	private static PriceAwareDcaStrategy Strategy() => new("X", smaDays: 2, band: 0.05m, highShare: 0, lowMultiple: 3, amountEachMonth: 100);

	[Test]
	public void SavesCashWhileHighAndSpendsItWhenLow()
	{
		// Normal, high, low: buys 100, nothing, then 3 amounts limited by the cash
		var report = Strategy().Run(Monthly(10m, 20m, 10m), true, 100, 100);

		Assert.That(report.TotalTradeCount, Is.EqualTo(2));
		Assert.That(report.FinalShares, Is.EqualTo(30m));
		Assert.That(report.FinalCash, Is.Zero);
	}

	[Test]
	public void BuysOnlyTheDifferenceWhenThePriceFallsWithinTheMonth()
	{
		var report = Strategy().Run(Daily(10m, 10m, 8m, 6m), true, 1000, 1000);

		// 100 at the normal price, 200 more when low, nothing further that month
		Assert.That(report.TotalTradeCount, Is.EqualTo(2));
		Assert.That(report.FinalCash, Is.EqualTo(700m));
	}

	[Test]
	public void ParameterGridCoversAllCombinations()
	{
		Assert.That(PriceAwareDcaStrategy.ParameterGrid("X").Count(), Is.EqualTo(4 * 4 * 4 * 5));
	}
}
