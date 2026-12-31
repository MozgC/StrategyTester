using static StrategyTester.Tests.TestUtil;

namespace StrategyTester.Tests;

public class PortfolioTests
{
	private static PortfolioData Data(IList<StockPrice> a, IList<StockPrice> b) => PortfolioData.Align([("A", a), ("B", b)]);

	[Test]
	public void Align_KeepsOnlyCommonDays()
	{
		var data = Data(Daily(1m, 2m, 3m), Daily(Start.AddDays(1), 5m, 6m, 7m));

		Assert.That(data.Days, Is.EqualTo(2));
		Assert.That(data.Series[0][0].ClosingPrice, Is.EqualTo(2m));
	}

	[Test]
	public void NewAccountStartsAtTheBaseWeights()
	{
		var run = PortfolioSimulator.Run(Data(Daily(10m), Daily(20m)), new(RebalanceMode.NoRebalancing), 0, 1, 1000, 0);

		Assert.That(run.Account.Shares, Is.EqualTo(new[] { 50m, 25m }));
		Assert.That(run.FinalValue, Is.EqualTo(1000m));
	}

	[Test]
	public void BuyUnderweight_BuysWhatIsBehindAndNeverSells()
	{
		var run = PortfolioSimulator.Run(Data(Monthly(10m, 20m), Monthly(10m, 10m)), new(RebalanceMode.BuyUnderweight), 0, 2, 1000, 500);

		// A is worth 1000 and B 500 when the 500 arrive: all of them go to B
		Assert.That(run.Account.Shares, Is.EqualTo(new[] { 50m, 100m }));
	}

	[Test]
	public void SellOverweight_TrimsTheWinner()
	{
		var run = PortfolioSimulator.Run(Data(Monthly(10m, 20m), Monthly(10m, 10m)), new(RebalanceMode.SellOverweight, 0.05m), 0, 2, 1000, 0);

		Assert.That(run.Account.Shares, Is.EqualTo(new[] { 37.5m, 75m }));
		Assert.That(run.Trades, Is.EqualTo(4));
	}

	[Test]
	public void SellOverweight_DoesNotSellAtALoss()
	{
		// B halves, so A is overweight, but A itself is below its purchase price
		var run = PortfolioSimulator.Run(Data(Monthly(10m, 9m), Monthly(10m, 5m)), new(RebalanceMode.SellOverweight, 0.05m), 0, 2, 1000, 0);

		Assert.That(run.Account.Shares, Is.EqualTo(new[] { 50m, 50m }));
	}

	[Test]
	public void ActsOnAnyDayOfTheMonth()
	{
		var rule = new RebalanceParameters(RebalanceMode.SellOverweight, 0.05m, HoldingPeriodDays: 0);
		var run  = PortfolioSimulator.Run(Data(Daily(10m, 20m), Daily(10m, 10m)), rule, 0, 2, 1000, 0);

		Assert.That(run.Account.Shares, Is.EqualTo(new[] { 37.5m, 75m }));
	}

	[TestCase(29, 50)]
	[TestCase(30, 37.5)]
	public void DoesNotSellSoonAfterBuying(int daysLater, decimal expectedShares)
	{
		var a = new[] { new StockPrice(new(2020, 1, 1), 10m), new StockPrice(new DateTime(2020, 1, 1).AddDays(daysLater), 20m) };
		var b = new[] { new StockPrice(new(2020, 1, 1), 10m), new StockPrice(new DateTime(2020, 1, 1).AddDays(daysLater), 10m) };

		var run = PortfolioSimulator.Run(Data(a, b), new(RebalanceMode.SellOverweight, 0.05m), 0, 2, 1000, 0);

		Assert.That(run.Account.Shares[0], Is.EqualTo(expectedShares));
	}

	[Test]
	public void CashWaitsUntilSomethingIsFarEnoughBehind()
	{
		// The contribution leaves each security about 5 points short, less than the threshold, until B falls
		var a    = new[] { new StockPrice(new(2020, 1, 31), 10m), new StockPrice(new(2020, 2, 3), 10m), new StockPrice(new(2020, 2, 4), 10m) };
		var b    = new[] { new StockPrice(new(2020, 1, 31), 10m), new StockPrice(new(2020, 2, 3), 10m), new StockPrice(new(2020, 2, 4), 6m) };
		var data = Data(a, b);
		var rule = new RebalanceParameters(RebalanceMode.BuyUnderweight, 0.10m);

		Assert.That(PortfolioSimulator.Run(data, rule, 0, 2, 1000, 100).Account.Cash, Is.EqualTo(100m));
		Assert.That(PortfolioSimulator.Run(data, rule, 0, 3, 1000, 100).Account.Cash, Is.EqualTo(0m).Within(0.01m));
	}

	[Test]
	public void TiltGivesTheCheaperSecurityMoreWeight()
	{
		var up   = Enumerable.Range(0, 70).Select(i => 100m + i + i % 2).ToArray();
		var down = Enumerable.Range(0, 70).Select(i => 200m - i + i % 2).ToArray();
		var data = Data(Daily(up), Daily(down));

		var weights = PortfolioSimulator.TargetWeights(data, new(RebalanceMode.BuyCheap, 0.05m, 1, 50), 69);

		Assert.That(weights[1], Is.GreaterThan(weights[0]));
		Assert.That(weights.Sum(), Is.EqualTo(1m).Within(0.0000001m));
	}

	[Test]
	public void WalkForward_ContinuesTheAccountBetweenPeriods()
	{
		var prices = Enumerable.Repeat(10m, 8).ToArray();
		var result = PortfolioWalkForward.Run(Data(Monthly(prices), Monthly(prices)), PortfolioStrategy.SellOverweight, 1000, 100, inSampleMonths: 2, outOfSampleMonths: 2);

		Assert.That(result.TotalInvested, Is.EqualTo(1500m)); // 5 deposits in the 6 out-of-sample months
		Assert.That(result.FinalValue, Is.EqualTo(1500m));
		Assert.That(result.Parameters, Has.Count.EqualTo(3));
	}

	[Test]
	public void YahooProviderReadsAdjustedCloseAndSkipsEmptyDays()
	{
		var prices = YahooAdjustedPriceProvider.Parse(
			"""{"chart":{"result":[{"timestamp":[1767105000,1767191400],"indicators":{"adjclose":[{"adjclose":[12.5,null]}]}}]}}""");

		Assert.That(prices.Select(x => x.ClosingPrice), Is.EqualTo(new[] { 12.5m }));
	}
}
