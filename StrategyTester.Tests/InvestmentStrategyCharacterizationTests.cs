using static StrategyTester.Tests.TestUtil;

namespace StrategyTester.Tests;

/// <summary>Pins down results of Buy &amp; Hold, DCA, Save Cash and Buy Low Sell High from before they moved to StrategyBase.</summary>
[TestFixture]
public class InvestmentStrategyCharacterizationTests
{
	[Test]
	public void BuyAndHold_IgnoresMonthBoundaries()
	{
		var (result, log) = new BuyAndHoldStrategy("X").Execute(Monthly(10m, 5m, 20m), 1000m);

		Assert.That(result, Is.EqualTo(2000m));
		Assert.That(log.Split('\n', StringSplitOptions.RemoveEmptyEntries), Has.Length.EqualTo(1));
	}

	[Test]
	public void Dca_WithNoInitialInvestment_BuysOnlyMonthlyAmounts()
	{
		var (result, _) = new DcaStrategy("X", 100m).Execute(Monthly(10m, 20m, 25m), 0m);

		Assert.That(result, Is.EqualTo((5m + 4m) * 25m));
	}

	[Test]
	public void Dca_LogsOneBuyPerContribution()
	{
		var (_, log) = new DcaStrategy("X", 100m).Execute(Monthly(10m, 20m, 25m), 1000m);

		Assert.That(log.Split('\n', StringSplitOptions.RemoveEmptyEntries), Has.Length.EqualTo(3));
	}

	[Test]
	public void SaveCash_WithNoInitialInvestment_DoesNotLogADayOneBuy()
	{
		var (result, log) = new SaveCashInvestWhenDropStrategy("X", 100m, 10, 30).Execute(Monthly(100m, 100m, 100m), 0m);

		Assert.That(result, Is.EqualTo(200m));
		Assert.That(log,    Is.Empty);
	}

	[Test]
	public void BuyLowSellHigh_EndsInCashAfterSelling()
	{
		var (result, log) = new BuyLowSellHighStrategy("X", 0m, 10, 10m).Execute(Daily(10m, 12m, 13m), 1000m);

		Assert.That(result, Is.EqualTo(1200m));
		Assert.That(log.Split('\n', StringSplitOptions.RemoveEmptyEntries), Has.Length.EqualTo(2));
	}
}
