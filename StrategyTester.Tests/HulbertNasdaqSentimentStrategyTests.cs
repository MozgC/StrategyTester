using static StrategyTester.Tests.TestUtil;

namespace StrategyTester.Tests;

[TestFixture]
public class HulbertNasdaqSentimentStrategyTests
{
	private static SentimentSeries Sentiment(params decimal[] values) =>
		new(values.Select((v, i) => (Start.AddDays(i), v)));

	private static RunReport Run(SentimentSeries sentiment, decimal buyBelow, decimal? sellAbove, params decimal[] prices) =>
		new HulbertNasdaqSentimentStrategy("X", sentiment, buyBelow, sellAbove).Run(Daily(prices), true, 100, 100);

	[Test]
	public void Parse_ReadsHulbertCsv()
	{
		var series = SentimentSeries.Parse(["Sentiment Date,Nasdaq,Nasdaq Comp", "04/10/2000,-62.50 %,3998.26", "04/11/2000,4.90 %,3909.21", ""]);

		Assert.That(series.Count,                                    Is.EqualTo(2));
		Assert.That(series.ValueBefore(new DateTime(2000, 4, 11)),   Is.EqualTo(-62.50m));
		Assert.That(series.ValueBefore(new DateTime(2000, 4, 12)),   Is.EqualTo(4.90m));
	}

	[Test]
	public void ValueBefore_IgnoresTheSameDayAndStaleValues()
	{
		var series = Sentiment(-50);

		Assert.That(series.ValueBefore(Start),                        Is.Null);
		Assert.That(series.ValueBefore(Start.AddDays(1).AddHours(9)), Is.EqualTo(-50m));
		Assert.That(series.ValueBefore(Start.AddDays(7)),             Is.EqualTo(-50m));
		Assert.That(series.ValueBefore(Start.AddDays(8)),             Is.Null);
	}

	[Test]
	public void Run_CountsSignalsCloseTogetherAsOneEpisode()
	{
		// signals on days 0, 1 and 22 (21 days apart) make one episode, day 44 (22 days later) starts another
		var values = Enumerable.Range(0, 50).Select(i => i is 0 or 1 or 22 or 44 ? -30m : 0m).ToArray();
		var prices = Enumerable.Repeat(10m, 50).ToArray();
		var strategy = new HulbertNasdaqSentimentStrategy("X", Sentiment(values), -20);

		strategy.Run(Daily(prices), true, 100, 100);
		Assert.That(strategy.BuyEpisodes, Is.EqualTo(2));

		strategy.Run(Daily(prices), true, 100, 100); // counted afresh on every run
		Assert.That(strategy.BuyEpisodes, Is.EqualTo(2));
	}

	[TestCase(2, false)]
	[TestCase(3, true)]
	public void InSampleFilter_NeedsThreeEpisodes(int episodes, bool passes)
	{
		var values = Enumerable.Range(0, 100).Select(i => i % 30 == 0 && i / 30 < episodes ? -30m : 0m).ToArray();
		var sentiment = Sentiment(values);

		var report = Run(sentiment, -20, null, Enumerable.Repeat(10m, 100).ToArray());

		Assert.That(HulbertNasdaqSentimentStrategy.WalkForwardSetup(sentiment).InSampleFilter(report), Is.EqualTo(passes));
	}

	[Test]
	public void Run_BuysTheDayAfterTheSignal()
	{
		var report = Run(Sentiment(50, -30, 50, 50), -20, null, 10, 10, 20, 40);

		Assert.That(report.FinalShares,      Is.EqualTo(5m)); // bought at 20, the day after -30
		Assert.That(report.FinalInvestment,  Is.EqualTo(200m));
		Assert.That(report.TotalTradeCount,  Is.EqualTo(1));
	}

	[Test]
	public void Run_SellsAboveTheSellLevel()
	{
		var sentiment = Sentiment(-30, 80, 0, 0);

		var sells = Run(sentiment, -20, 60, 10, 10, 20, 5);
		var holds = Run(sentiment, -20, null, 10, 10, 20, 5);

		Assert.That(sells.FinalCash,       Is.EqualTo(200m));
		Assert.That(sells.TotalTradeCount, Is.EqualTo(2));
		Assert.That(holds.FinalInvestment, Is.EqualTo(50m));
	}

	[Test]
	public void Run_DepositsWaitForTheNextSignal()
	{
		var data      = Monthly(10, 10, 10, 10);
		var sentiment = new SentimentSeries(data.Select((dp, i) => (dp.Date.AddDays(-1), i == 1 ? -30m : 0m)));

		var report = new HulbertNasdaqSentimentStrategy("X", sentiment, -20, null, 100).Run(data, true, 100, 100);

		Assert.That(report.FinalShares, Is.EqualTo(20m));  // initial money and the first deposit
		Assert.That(report.FinalCash,   Is.EqualTo(200m)); // the two later deposits
	}

	[Test]
	public void Constructor_RejectsSellLevelNotAboveBuyLevel() =>
		Assert.That(() => new HulbertNasdaqSentimentStrategy("X", Sentiment(0), 10, 10), Throws.ArgumentException);

	[Test]
	public void ParameterGrid_HasEveryBuyLevelWithAndWithoutSelling()
	{
		var grid = HulbertNasdaqSentimentStrategy.ParameterGrid("X", Sentiment(0)).Cast<HulbertNasdaqSentimentStrategy>().ToList();

		Assert.That(grid,                                 Has.Count.EqualTo(55 * 31)); // buy -70..-16, sell 65..94 or never
		Assert.That(grid.Count(x => x.SellAbove == null), Is.EqualTo(55));
	}

	[Test]
	public void Parameters_DescribeTheBuyAndSellLevels()
	{
		var neverSells = new HulbertNasdaqSentimentStrategy("X", Sentiment(0), -20);
		var sells      = new HulbertNasdaqSentimentStrategy("X", Sentiment(0), -20, 90);

		Assert.That(neverSells.Parameters, Is.EqualTo(new[] { ("Buy below", "-20%"), ("Sell above", "never") }));
		Assert.That(sells.Parameters,      Is.EqualTo(new[] { ("Buy below", "-20%"), ("Sell above", "90%") }));
	}
}
