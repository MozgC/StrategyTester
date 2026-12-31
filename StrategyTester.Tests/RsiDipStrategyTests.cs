using static StrategyTester.Tests.TestUtil;

namespace StrategyTester.Tests;

public class RsiDipStrategyTests
{
	[Test]
	public void RelativeStrengthIndexSeries_UsesWilderSmoothing()
	{
		var rsi = IndicatorFunctions.RelativeStrengthIndexSeries(Daily(10m, 12m, 11m, 8m), 2);

		Assert.That(rsi[2], Is.EqualTo(100m * 1 / 1.5m));     // gain 1, loss 0.5
		Assert.That(rsi[3], Is.EqualTo(100m * 0.5m / 2.25m)); // gain 0.5, loss 1.75
	}

	[Test]
	public void RelativeStrengthIndexSeries_FlatPricesAreNeutral()
	{
		var rsi = IndicatorFunctions.RelativeStrengthIndexSeries(Daily(10m, 10m, 10m), 2);

		Assert.That(rsi[2], Is.EqualTo(50m));
	}

	[Test]
	public void BuysTheDipAboveTheAverageAndNeverSells()
	{
		var strategy = new RsiDipStrategy("X", smaDays: 5, rsiDays: 2, buyBelow: 60);

		var report = strategy.Run(Daily(10m, 11m, 12m, 13m, 14m, 15m, 16m, 15m, 20m, 5m), true, 1000, 1000);

		Assert.That(report.TotalTradeCount, Is.EqualTo(1));
		Assert.That(report.LastBuy.ClosingPrice, Is.EqualTo(15m));
		Assert.That(report.FinalCash, Is.Zero);
	}

	[Test]
	public void DoesNotBuyBelowTheAverage()
	{
		var strategy = new RsiDipStrategy("X", smaDays: 5, rsiDays: 2, buyBelow: 60);

		var report = strategy.Run(Daily(20m, 19m, 18m, 17m, 16m, 15m, 14m), true, 1000, 1000);

		Assert.That(report.TotalTradeCount, Is.Zero);
		Assert.That(report.FinalCash, Is.EqualTo(1000m));
	}

	[Test]
	public void ParameterGridCoversAllCombinations()
	{
		Assert.That(RsiDipStrategy.ParameterGrid("X").Count(), Is.EqualTo(21 * 13 * 10));
	}
}
