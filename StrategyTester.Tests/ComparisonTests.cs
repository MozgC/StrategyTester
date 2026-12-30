using static StrategyTester.Tests.TestUtil;

namespace StrategyTester.Tests;

[TestFixture]
public class ComparisonTests
{
	private static List<StockPrice> Wavy(int days) =>
		Daily(Enumerable.Range(0, days).Select(i => 100m + (decimal)Math.Round(30 * Math.Sin(i / 25.0), 2) + i * 0.02m).ToArray());

	[Test]
	public void Run_RecordsTheValueOfEveryDay()
	{
		var report = new ScriptedStrategy(enterDays: [1]).Run(Daily(10, 10, 20, 15), false, 100, 100);

		Assert.That(report.DailyValues.Select(x => x.Value), Is.EqualTo(new[] { 100m, 100m, 200m, 150m }));
	}

	[Test]
	public void Run_CashEarnsTheAnnualRate()
	{
		var data = new List<StockPrice> { new(new DateTime(2021, 1, 1), 10), new(new DateTime(2021, 7, 1), 10), new(new DateTime(2022, 1, 1), 10) };

		var report = new ScriptedStrategy().Run(data, false, 1000, 1000, annualInterestRate: 5);

		Assert.That(report.FinalInvestment,  Is.EqualTo(1050m).Within(0.0001m));
		Assert.That(report.FinalProfitRatio, Is.EqualTo(1.05m).Within(0.000001m));
	}

	[Test]
	public void Run_SharesEarnNoInterest()
	{
		var report = new BuyAndHoldStrategy("X").Run(Daily(10, 10, 10), true, 100, 100, annualInterestRate: 5);

		Assert.That(report.FinalInvestment, Is.EqualTo(100m));
	}

	[Test]
	public void Run_SittingInCashScoresZeroReturnToDrawdown()
	{
		var report = new ScriptedStrategy().Run(Wavy(400), false, 1000, 1000, annualInterestRate: 5);

		Assert.That(report.ReturnToDrawdownRatio, Is.Zero);
	}

	[Test]
	public void ParametersTable_HasOneLinePerOutOfSampleWindow()
	{
		var result = StrategyComparer.Compare(
			new ComparisonSettings("X", Wavy(120), InSampleMonths: 2, OutOfSampleMonths: 1),
			DcaStrategy.WalkForwardSetup, BuyWhenDownStrategy.WalkForwardSetup);

		var lines = result.Strategies[1].Result.ParametersTable().Split(Environment.NewLine);

		Assert.That(lines,    Has.Length.EqualTo(result.Strategies[1].Result.OOSRunReports.Count + 1));
		Assert.That(lines[0], Does.StartWith("Out-of-sample year starting  Down to buy"));
		Assert.That(lines[1], Does.StartWith($"{result.Strategies[1].Result.OOSRunReports[0].StartDate:yyyy-MM}"));
		Assert.That(result.Strategies[0].Result.ParametersTable(), Does.StartWith("No parameters"));
	}

	[Test]
	public void ToTable_ListsTheBestStrategyFirst()
	{
		var result = StrategyComparer.Compare(
			new ComparisonSettings("X", Wavy(120), AmountEachMonth: 100, InSampleMonths: 2, OutOfSampleMonths: 1),
			DcaStrategy.WalkForwardSetup, BuyWhenDownStrategy.WalkForwardSetup);

		var expected = result.Strategies.OrderByDescending(x => x.Result.FinalInvestment).Select(x => x.Name).ToList();
		var rows     = result.ToTable().Split(Environment.NewLine).Skip(1).ToList();

		Assert.That(result.Ranked.Select(x => x.Name), Is.EqualTo(expected));
		Assert.That(rows.Select((row, i) => row.StartsWith(expected[i])), Is.All.True);
	}

	[Test]
	public void Run_RejectsNegativeInterestRate() =>
		Assert.That(() => new ScriptedStrategy().Run(Daily(1, 2), false, annualInterestRate: -1), Throws.InstanceOf<ArgumentOutOfRangeException>());

	[Test]
	public void Run_StartsAtStartIndexAndUsesEarlierPricesOnlyAsHistory()
	{
		var data = Daily(5, 6, 10, 20);

		var report = new BuyAndHoldStrategy("X").Run(data, true, 100, 100, startIndex: 2);

		Assert.That(report.StartDate,         Is.EqualTo(data[2].Date));
		Assert.That(report.DailyValues.Count, Is.EqualTo(2));
		Assert.That(report.FinalInvestment,   Is.EqualTo(200m));
	}

	[Test]
	public void Run_WarmedUpMovingAverageCanTradeFromTheFirstDay()
	{
		var data = Daily(10, 9, 8, 7, 6, 20);

		int TradesFrom(IList<StockPrice> prices, int startIndex) =>
			new MACrossOverStrategy(UniqueTicker(), 2, 4).Run(prices, false, startIndex: startIndex).TotalTradeCount;

		Assert.That(TradesFrom(data, 5),                  Is.EqualTo(1));
		Assert.That(TradesFrom(data.Skip(5).ToList(), 0), Is.Zero);
	}

	[Test]
	public void BuyWhenDown_TakesThePeakFromHistory()
	{
		var data = Daily(100, 80, 80);

		var report = new BuyWhenDownStrategy("X", 10, 0, 30).Run(data, true, 900, 900, startIndex: 2);

		Assert.That(report.FinalCash, Is.EqualTo(300m)); // 20% down on the first day: two thirds invested
	}

	[Test]
	public void BuyWhenDown_IgnoresPeaksOlderThanTheLookback()
	{
		var data = new List<StockPrice>
		{
			new(new DateTime(2015, 1, 2), 100),
			new(new DateTime(2019, 6, 3), 80),
			new(new DateTime(2019, 7, 1), 80)
		};

		var report = new BuyWhenDownStrategy("X", 10, 0, 30).Run(data, true, 900, 900, startIndex: 2);

		Assert.That(report.TotalTradeCount, Is.Zero);
	}

	[Test]
	public void BuyWhenDown_CountsNonDownDaysInHistory()
	{
		var data = Daily(100, 80, 80, 80, 80);

		var report = new BuyWhenDownStrategy("X", 10, 3, 30).Run(data, true, 900, 900, startIndex: 4);

		Assert.That(report.TotalTradeCount, Is.EqualTo(1));
	}

	[Test]
	public void BuyWhenDown_ContinuedRunKeepsItsOwnPeak()
	{
		var strategy = new BuyWhenDownStrategy("X", 10, 0, 30);
		var first    = strategy.Run(Daily(50, 50), true, 900, 900);

		// History has a much higher price, but the account's own peak is 50, so 45 is just 10% down
		var second = strategy.Run(Daily(100, 50, 50, 45), true, first.FinalInvestment, first.FinalCash,
			isContinuation: true, initialState: first.FinalState, startIndex: 3);

		Assert.That(second.FinalCash, Is.EqualTo(600m));
	}

	[Test]
	public void Compare_UsesTheSameWindowsAndMoneyForAllStrategies()
	{
		var settings = new ComparisonSettings("X", Wavy(900), 1000, 100, InSampleMonths: 12, OutOfSampleMonths: 6);

		var comparison = StrategyComparer.Compare(settings, DcaStrategy.WalkForwardSetup, BuyWhenDownStrategy.WalkForwardSetup);

		var dca  = comparison.Strategies[0].Result;
		var down = comparison.Strategies[1].Result;

		Assert.That(comparison.Strategies.Select(x => x.Name), Is.EqualTo(new[] { "DCA", "Buy when down" }));
		Assert.That(down.DailyValues.Select(x => x.Date),      Is.EqualTo(dca.DailyValues.Select(x => x.Date)));
		Assert.That(down.TotalInvested,                        Is.EqualTo(dca.TotalInvested));
		Assert.That(comparison.TotalInvested[^1].Value,        Is.EqualTo(dca.TotalInvested));
		Assert.That(dca.DailyValues[^1].Value,                 Is.EqualTo(dca.FinalInvestment));

		var table = comparison.ToTable().Split(Environment.NewLine);

		Assert.That(table,    Has.Length.EqualTo(3));
		Assert.That(table[0], Does.StartWith("Strategy").And.EndWith("Trades"));
		Assert.That(table.Single(x => x.StartsWith("DCA")),           Does.Contain($"{dca.FinalInvestment:C}"));
		Assert.That(table.Single(x => x.StartsWith("Buy when down")), Does.EndWith($"{down.TotalTradeCount}"));
	}

	[Test]
	public void Compare_DrawdownSpansWindowsAndIgnoresDeposits()
	{
		var data     = Wavy(900);
		var settings = new ComparisonSettings("X", data, 1000, 0, InSampleMonths: 12, OutOfSampleMonths: 6);
		var result   = StrategyComparer.Compare(settings, DcaStrategy.WalkForwardSetup).Strategies[0].Result;

		// Without deposits DCA just holds, so its drawdown is that of the price over the whole out-of-sample period
		decimal peak = 0, expected = 0;

		foreach (var dp in data.Where(x => x.Date >= result.OOSRunReports[0].StartDate))
		{
			peak     = Math.Max(peak, dp.ClosingPrice);
			expected = Math.Max(expected, (peak - dp.ClosingPrice) / peak * 100);
		}

		Assert.That(result.MaxDrawdownPercent, Is.EqualTo(expected).Within(0.0001m));
	}

	[Test]
	public void Compare_OptimizeByPicksTheParameters()
	{
		var setup = new WalkForwardSetup(
			"Scripted",
			(_, _) => [new ScriptedStrategy(enterDays: [0]) { HeatmapX = 1, AllowBuyOnFirstDay = false }, new ScriptedStrategy() { HeatmapX = 2, AllowBuyOnFirstDay = false }],
			_ => true,
			_ => true,
			_ => false);

		var data = Daily(Enumerable.Range(0, 600).Select(i => 100m + i).ToArray()); // rising: investing beats cash

		int Chosen(ComparisonSettings settings) =>
			((ScriptedStrategy)StrategyComparer.Compare(settings, setup).Strategies[0].Result.OOSRunReports[0].Strategy).HeatmapX;

		var defaults = new ComparisonSettings("X", data, InSampleMonths: 12, OutOfSampleMonths: 6);

		Assert.That(Chosen(defaults),                                                   Is.EqualTo(1));
		Assert.That(Chosen(defaults with { OptimizeBy = r => -r.FinalInvestment }),     Is.EqualTo(2));
	}

	[Test]
	public void Compare_NeedsAtLeastOneStrategy() =>
		Assert.That(() => StrategyComparer.Compare(new ComparisonSettings("X", Wavy(900))), Throws.InstanceOf<ArgumentOutOfRangeException>());
}
