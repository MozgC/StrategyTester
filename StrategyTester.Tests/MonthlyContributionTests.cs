using System.Collections.Concurrent;
using static StrategyTester.Tests.TestUtil;

namespace StrategyTester.Tests;

[TestFixture]
public class MonthlyContributionTests
{
	private static readonly Func<(RunReport best, RunReport last), bool> HigherProfit =
		x => x.last.FinalProfitRatio > x.best.FinalProfitRatio;

	private static IEnumerable<StrategyBase> Contributing(decimal amountEachMonth) =>
	[
		new DcaStrategy("X", amountEachMonth),
		new BuyLowSellHighStrategy("X", amountEachMonth, 10, 10m),
		new SaveCashInvestWhenDropStrategy("X", amountEachMonth, 10, 30),
		new MACrossOverStrategy("X", 3, 6, amountEachMonth: amountEachMonth),
		new BuyWhenDownStrategy("X", 10, 0, amountEachMonth: amountEachMonth),
	];

	private static int Lines(string log) => log.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;

	private static List<StockPrice> Flat(DateTime from, DateTime to, decimal price) =>
		Enumerable.Range(0, (to - from).Days + 1).Select(i => new StockPrice(from.AddDays(i), price)).ToList();

	[Test]
	public void EveryStrategy_AtConstantPrice_EndsWithExactlyTheCashPutIn()
	{
		// 15 Jan .. 20 Apr: deposits on 1 Feb, 1 Mar, 1 Apr only
		var data = Flat(new DateTime(2024, 1, 15), new DateTime(2024, 4, 20), 10m);

		foreach (var strategy in Contributing(100m))
		{
			var r = strategy.Run(data, true);

			Assert.That(r.FinalInvestment,    Is.EqualTo(1300m),                     strategy.Name);
			Assert.That(r.TotalInvested,      Is.EqualTo(1300m),                     strategy.Name);
			Assert.That(r.FinalProfitRatio,   Is.EqualTo(1m).Within(0.0000001m),     strategy.Name);
			Assert.That(r.MaxDrawdownPercent, Is.EqualTo(0m).Within(0.0000001m),     strategy.Name);
		}
	}

	[Test]
	public void EveryStrategy_GetsNoDepositInTheStartingMonth()
	{
		foreach (var strategy in Contributing(100m))
			Assert.That(strategy.Run(Daily(10m, 10m, 10m), true).TotalDeposited, Is.EqualTo(0m), strategy.Name);
	}

	[Test]
	public void ContinuationRun_GetsTheDepositOnItsFirstDay()
	{
		var r = new DcaStrategy("X", 100m).Run(Daily(10m, 10m), false, isContinuation: true);

		Assert.That(r.TotalDeposited, Is.EqualTo(100m));
	}

	[Test]
	public void NegativeAmountsAreRejected()
	{
		Assert.That(() => new DcaStrategy("X", -1m), Throws.InstanceOf<ArgumentOutOfRangeException>());
		Assert.That(() => new BuyAndHoldStrategy("X").Run(Daily(10m), true, -1m),     Throws.InstanceOf<ArgumentOutOfRangeException>());
		Assert.That(() => new BuyAndHoldStrategy("X").Run(Daily(10m), true, 1m, -1m), Throws.InstanceOf<ArgumentOutOfRangeException>());
	}

	[Test]
	public void Deposit_DoesNotHideADrawdown()
	{
		// 1000 halves to 500, then 1000 arrives: the balance is 1500 but the money is down 50%
		var r = new ScriptedStrategy(amountEachMonth: 1000m) { EnterAlways = true }.Run(Monthly(10m, 5m), true);

		Assert.That(r.FinalInvestment,    Is.EqualTo(1500m));
		Assert.That(r.MaxDrawdownPercent, Is.EqualTo(50m));
		Assert.That(r.FinalProfitRatio,   Is.EqualTo(0.5m));
	}

	[Test]
	public void ProfitRatio_IsTimeWeighted()
	{
		// The price goes 10 -> 5 -> 10, so 1 unit of money ends where it started, although deposits made a profit
		var r = new ScriptedStrategy(amountEachMonth: 1000m) { EnterAlways = true }.Run(Monthly(10m, 5m, 10m), true);

		Assert.That(r.FinalInvestment,  Is.EqualTo(4000m));
		Assert.That(r.TotalInvested,    Is.EqualTo(3000m));
		Assert.That(r.FinalProfitRatio, Is.EqualTo(1m));
		Assert.That(r.Xirr,             Is.GreaterThan(0m));
	}

	[Test]
	public void StartingWithNothing_Works()
	{
		var (result, _) = new DcaStrategy("X", 100m).Execute(Monthly(10m, 20m, 25m), 0m);
		var r           = new DcaStrategy("X", 100m).Run(Monthly(10m, 20m, 25m), true, 0m, 0m);

		Assert.That(result,               Is.EqualTo(225m));
		Assert.That(r.FinalProfitRatio,   Is.EqualTo(1.25m));
		Assert.That(r.MaxDrawdownPercent, Is.EqualTo(0m));
	}

	[Test]
	public void Xirr_OfASingleAmountIsItsAnnualReturn()
	{
		var start = new DateTime(2021, 1, 1);

		Assert.That(Helpers.GetXirrPercent(start, 1000m, [], start.AddDays(365), 1100m), Is.EqualTo(10m).Within(0.000001m));
		Assert.That(Helpers.GetXirrPercent(start, 1000m, [(start.AddDays(100), 500m)], start.AddDays(365), 1500m), Is.EqualTo(0m).Within(0.000001m));
		Assert.That(Helpers.GetXirrPercent(start, 0m, [], start.AddDays(365), 0m), Is.Null);
	}

	[Test]
	public void BuyLowSellHigh_DepositWhileHoldingStaysInCash()
	{
		var (result, _) = new BuyLowSellHighStrategy("X", 100m, 10, 10m).Execute(Monthly(10m, 5m), 1000m);

		Assert.That(result, Is.EqualTo(100m * 5m + 100m));
	}

	[Test]
	public void BuyLowSellHigh_SavedDepositsAreInvestedWithTheSaleProceeds()
	{
		// Jan: buy 100 @10. Feb: +100, 12 >= 11 -> sell, cash 1300. Mar: +100, 6 is the period low -> buy with 1400
		var (result, _) = new BuyLowSellHighStrategy("X", 100m, 10, 10m).Execute(Monthly(10m, 12m, 6m), 1000m);

		Assert.That(result, Is.EqualTo(1400m).Within(0.0000001m));
	}

	[Test]
	public void BuyLowSellHigh_WithNoInitialInvestment_StartsBuyingFromDeposits()
	{
		var (result, log) = new BuyLowSellHighStrategy("X", 100m, 10, 10m).Execute(Monthly(10m, 5m, 5.2m), 0m);

		Assert.That(result,     Is.EqualTo(20m * 5.2m + 100m));
		Assert.That(Lines(log), Is.EqualTo(1));
	}

	[Test]
	public void BuyWhenDown_NeverInvestsMoreThanTheCurrentLevelAllows()
	{
		var data = new List<StockPrice>
		{
			new(new DateTime(2024, 1, 1),  100m), // peak, 9000 cash
			new(new DateTime(2024, 1, 10),  90m), // 1/3 of 9000  -> buy 3000
			new(new DateTime(2024, 2, 1),   90m), // +1000, 1/3 of 10000 -> buy 333.33
			new(new DateTime(2024, 2, 10),  80m), // 2/3 of 10000 -> buy 3333.33
			new(new DateTime(2024, 3, 1),   88m), // +1000, only 12% down -> nothing
			new(new DateTime(2024, 3, 10),  80m), // 2/3 of 11000 -> buy 666.67
			new(new DateTime(2024, 3, 20),  70m), // all of 11000 -> buy 3666.67
		};

		decimal[] expectedCash = [9000m, 6000m, 20000m / 3, 10000m / 3, 13000m / 3, 11000m / 3, 0m];

		var strategy = new BuyWhenDownStrategy("X", 10, 0, 30, 1000m);

		for (int days = 1; days <= data.Count; days++)
			Assert.That(strategy.Run(data.Take(days).ToList(), false, 9000m, 9000m).FinalCash,
				Is.EqualTo(expectedCash[days - 1]).Within(0.000001m), $"after day #{days}");
	}

	[Test]
	public void WalkForward_DepositsEveryMonthExceptTheVeryFirst()
	{
		var data   = Flat(new DateTime(2020, 1, 1), new DateTime(2022, 12, 31), 10m);
		var tester = new WalkForwardTester(() => new StrategyBase[] { new DcaStrategy("X", 100m) }, HigherProfit);

		var result = tester.Run(data, 1000m, 12, 12, _ => true);

		Assert.That(result.OOSRunReports.Select(r => r.Deposits.Count), Is.EqualTo(new[] { 11, 12 }));
		Assert.That(result.TotalInvested,    Is.EqualTo(3300m));
		Assert.That(result.FinalInvestment,  Is.EqualTo(3300m));
		Assert.That(result.FinalProfitRatio, Is.EqualTo(1m).Within(0.0000001m));
		Assert.That(result.Xirr,             Is.EqualTo(0m).Within(0.000001m));
	}

	[Test]
	public void WalkForward_BuyWhenDownKeepsThePeakBetweenWindows()
	{
		// 2021 falls to 85 (one level). 2022 falls to 79: 21% below the 2021 peak of 100, but only 7% below its own start.
		var data = Flat(new DateTime(2020, 1, 1), new DateTime(2021, 6, 30), 100m)
			.Concat(Flat(new DateTime(2021, 7, 1), new DateTime(2022, 6, 30), 85m))
			.Concat(Flat(new DateTime(2022, 7, 1), new DateTime(2022, 12, 31), 79m))
			.ToList();
		var tester = new WalkForwardTester(() => new StrategyBase[] { new BuyWhenDownStrategy("X", 10, 0, 30) }, HigherProfit);

		var result = tester.Run(data, 1000m, 12, 12, _ => true);

		Assert.That(result.OOSRunReports.Last().FinalCash, Is.EqualTo(1000m / 3).Within(0.000001m));
	}

	[Test]
	public void MonteCarlo_AppliesTheSameDeposits()
	{
		var data   = Flat(new DateTime(2020, 1, 1), new DateTime(2020, 6, 30), 10m);
		var report = new DcaStrategy("X", 100m).Run(data, true);
		var wfr    = new WalkForwardResult([report], [], new ConcurrentDictionary<(decimal x, decimal y), List<decimal>>(), 1);

		var result = MonteCarloTester.Run(wfr, data, 5).Single();

		Assert.That(result.MedianProfitRatio,        Is.EqualTo(1m).Within(0.0000001m));
		Assert.That(result.ProbabilityOfMakingMoney, Is.EqualTo(0m));
	}
}
