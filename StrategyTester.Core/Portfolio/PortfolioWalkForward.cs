namespace StrategyTester;

public record PortfolioStrategy(string Name, IReadOnlyList<RebalanceParameters> Grid)
{
	private static readonly decimal[] BuyThresholds  = [0m, 0.005m, 0.01m, 0.02m, 0.05m, 0.10m];
	private static readonly decimal[] SellThresholds = [0.02m, 0.05m, 0.10m, 0.15m];
	private static readonly decimal[] Tilts          = [0.25m, 0.5m, 1m, 2m];
	private static readonly int[]     SmaLengths     = [50, 100, 200];

	public static PortfolioStrategy NoRebalancing => new("No rebalancing", [new(RebalanceMode.NoRebalancing)]);

	public static PortfolioStrategy BuyUnderweight => new("Buy underweight", Plain(RebalanceMode.BuyUnderweight, BuyThresholds));

	public static PortfolioStrategy SellOverweight => new("Sell overweight", Plain(RebalanceMode.SellOverweight, SellThresholds));

	public static PortfolioStrategy BuyCheap => new("Buy cheap", Tilted(RebalanceMode.BuyCheap, BuyThresholds));

	public static PortfolioStrategy SellExpensiveBuyCheap => new("Sell exp., buy cheap", Tilted(RebalanceMode.SellExpensiveBuyCheap, SellThresholds));

	private static List<RebalanceParameters> Plain(RebalanceMode mode, decimal[] thresholds) =>
		[.. from threshold in thresholds select new RebalanceParameters(mode, threshold)];

	private static List<RebalanceParameters> Tilted(RebalanceMode mode, decimal[] thresholds) =>
		[.. from threshold in thresholds
		    from tilt in Tilts
		    from smaDays in SmaLengths
		    select new RebalanceParameters(mode, threshold, tilt, smaDays)];
}

public record PortfolioResult(
	string                                                    Name,
	IReadOnlyList<(DateTime Date, decimal Value)>             DailyValues,
	IReadOnlyList<(DateTime Date, decimal Amount)>            Deposits,
	IReadOnlyList<(DateTime Start, RebalanceParameters Used)> Parameters,
	decimal                                                   InitialInvestment,
	int                                                       Trades)
{
	public decimal FinalValue    => DailyValues[^1].Value;
	public decimal TotalInvested => InitialInvestment + Deposits.Sum(x => x.Amount);

	public decimal? Xirr => Helpers.GetXirrPercent(DailyValues[0].Date, InitialInvestment, Deposits, DailyValues[^1].Date, FinalValue);

	/// <summary>Largest time-weighted fall from a peak, in percent: deposits don't count as gains.</summary>
	public decimal MaxDrawdownPercent
	{
		get
		{
			var     deposits = Deposits.ToDictionary(x => x.Date, x => x.Amount);
			decimal previous = InitialInvestment;
			decimal index = 1, peak = 1, maxDrawdown = 0;

			foreach (var (date, value) in DailyValues)
			{
				if (previous > 0)
					index *= (value - deposits.GetValueOrDefault(date)) / previous;

				previous    = value;
				peak        = Math.Max(peak, index);
				maxDrawdown = Math.Max(maxDrawdown, (peak - index) / peak * 100);
			}

			return maxDrawdown;
		}
	}

	public static string ToTable(IEnumerable<PortfolioResult> results) => string.Join(Environment.NewLine,
		results
			.OrderByDescending(x => x.FinalValue)
			.Select(x => $"{x.Name,-22}{x.FinalValue,18:C}{x.Xirr,10:N1}{x.MaxDrawdownPercent,10:N1}{x.Trades,8}")
			.Prepend($"{"Strategy",-22}{"Final value",18}{"XIRR %",10}{"Max DD %",10}{"Trades",8}"));
}

/// <summary>
/// Picks the parameters with the highest final value in-sample and uses them for the following out-of-sample period,
/// continuing the same account from period to period.
/// </summary>
public static class PortfolioWalkForward
{
	public static PortfolioResult Run(
		PortfolioData     data,
		PortfolioStrategy strategy,
		decimal           initialInvestment,
		decimal           amountEachMonth,
		int               inSampleMonths    = 48,
		int               outOfSampleMonths = 12)
	{
		var days    = Enumerable.Range(0, data.Days).ToDictionary(data.Date);
		var windows = WalkForwardTester.GetInSampleAndOutSampleData(data.Series[0], inSampleMonths, outOfSampleMonths).ToList();

		if (windows.Count == 0)
			throw new ArgumentException($"Not enough data: need at least {inSampleMonths + outOfSampleMonths} months.", nameof(data));

		var dailyValues = new List<(DateTime Date, decimal Value)>();
		var deposits    = new List<(DateTime Date, decimal Amount)>();
		var used        = new List<(DateTime, RebalanceParameters)>();
		int trades      = 0;

		PortfolioAccount? account = null;

		foreach (var window in windows)
		{
			var best = strategy.Grid[0];

			if (strategy.Grid.Count > 1)
			{
				int start = days[window.InSample[0].Date];
				int end   = days[window.InSample[^1].Date] + 1;

				var finalValues = strategy.Grid
					.AsParallel().AsOrdered()
					.Select(p => PortfolioSimulator.Run(data, p, start, end, initialInvestment, amountEachMonth).FinalValue)
					.ToList();

				best = strategy.Grid[finalValues.IndexOf(finalValues.Max())]; // the first one of equals
			}

			var run = PortfolioSimulator.Run(data, best, days[window.OutOfSample[0].Date], days[window.OutOfSample[^1].Date] + 1,
				initialInvestment, amountEachMonth, account);

			account = run.Account;
			trades += run.Trades;
			used.Add((window.OutOfSample[0].Date, best));
			dailyValues.AddRange(run.DailyValues);
			deposits.AddRange(run.Deposits);
		}

		return new PortfolioResult(strategy.Name, dailyValues, deposits, used, initialInvestment, trades);
	}
}
