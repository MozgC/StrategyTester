namespace StrategyTester;

/// <summary>What all the compared strategies have in common.</summary>
public record ComparisonSettings(
	string            Ticker,
	IList<StockPrice> DataPoints,
	decimal           InitialInvestment  = 1000,
	decimal           AmountEachMonth    = 0,
	decimal           AnnualInterestRate = 0, // percent a year earned on cash, 5 = 5%
	int               InSampleMonths     = 48,
	int               OutOfSampleMonths  = 12)
{
	/// <summary>Picks the best parameters in-sample: the higher the better. Default: the final value of the account.</summary>
	public Func<RunReport, decimal> OptimizeBy { get; init; } = r => r.FinalInvestment;
}

public record ComparedStrategy(string Name, WalkForwardResult Result);

public record ComparisonResult(ComparisonSettings Settings, IReadOnlyList<ComparedStrategy> Strategies)
{
	/// <summary>The strategies by final value, the best one first.</summary>
	public IReadOnlyList<ComparedStrategy> Ranked => Strategies.OrderByDescending(x => x.Result.FinalInvestment).ToList();

	/// <summary>The summary table as fixed-width text: a header and one line per strategy, in the order of Ranked.</summary>
	public string ToTable()
	{
		var lines = Ranked
			.Select(x => $"{x.Name,-22}{x.Result.FinalInvestment,18:C}{x.Result.Xirr,10:N1}{x.Result.YearlyReturnPercent,10:N1}{x.Result.MaxDrawdownPercent,10:N1}{x.Result.TotalTradeCount,8}")
			.Prepend($"{"Strategy",-22}{"Final value",18}{"XIRR %",10}{"Yearly %",10}{"Max DD %",10}{"Trades",8}");

		return string.Join(Environment.NewLine, lines);
	}

	/// <summary>Initial investment plus the deposits made so far, for every out-of-sample day. The same for all strategies.</summary>
	public IReadOnlyList<(DateTime Date, decimal Value)> TotalInvested
	{
		get
		{
			var     result   = Strategies[0].Result;
			var     deposits = result.OOSRunReports.SelectMany(x => x.Deposits).ToDictionary(x => x.Date, x => x.Amount);
			decimal total    = result.OOSRunReports[0].InitialInvestment;

			return result.DailyValues.Select(x => (x.Date, total += deposits.GetValueOrDefault(x.Date))).ToList();
		}
	}
}

/// <summary>
/// Walk-forward tests several strategies under the same conditions: same money, same in-sample and out-of-sample windows,
/// same criterion for the best parameters. Each strategy keeps its own parameter grid and filters.
/// The window sizes of the setups themselves are ignored.
/// </summary>
public static class StrategyComparer
{
	public static ComparisonResult Compare(ComparisonSettings settings, params WalkForwardSetup[] setups)
	{
		ArgumentOutOfRangeException.ThrowIfZero(setups.Length, nameof(setups));

		var results = new List<ComparedStrategy>();

		foreach (var setup in setups)
		{
			Console.WriteLine(Environment.NewLine + $"=== {setup.StrategyName} ===");

			var tester = new WalkForwardTester(
				() => setup.GenerateStrategies(settings.Ticker, settings.AmountEachMonth),
				x => settings.OptimizeBy(x.last) > settings.OptimizeBy(x.best));

			var result = tester.Run(
				settings.DataPoints,
				settings.InitialInvestment,
				settings.InSampleMonths,
				settings.OutOfSampleMonths,
				setup.InSampleFilter,
				setup.OutOfSampleFilter,
				settings.AnnualInterestRate);

			results.Add(new ComparedStrategy(setup.StrategyName, result));
		}

		return new ComparisonResult(settings, results);
	}
}
