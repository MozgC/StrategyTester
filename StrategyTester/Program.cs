using System.Diagnostics;

namespace StrategyTester
{
	partial class Program
	{
		// ======== Choose what to test ========
		private const  string           Security = "QQQ";
		private static WalkForwardSetup Setup    => MACrossOverStrategy.WalkForwardSetup;  // or BuyWhenDownStrategy.WalkForwardSetup
		//private static WalkForwardSetup Setup    => BuyWhenDownStrategy.WalkForwardSetup;

		// true = test rebalancing a portfolio of several securities (see Program.Rebalancing.cs) instead of everything below
		private static readonly bool TestRebalancing = false;

		// true = compare the strategies below instead of testing the single Setup above
		private static readonly bool CompareStrategies = true;
		private static WalkForwardSetup[] SetupsToCompare => [
			DcaStrategy.WalkForwardSetup, 
			PriceAwareDcaStrategy.WalkForwardSetup,
			BuyWhenDownStrategy.WalkForwardSetup, 
			MACrossOverStrategy.WalkForwardSetup,
			RsiDipStrategy.WalkForwardSetup,
			..HulbertSetups
		];

		// Paid data from Hulbert Ratings, not in git. To update it, replace the file with the one from the latest email.
		private static readonly string SentimentFile = Path.Combine(AppContext.BaseDirectory, "Data", "NasdaqSentiment.csv");

		private static readonly Lazy<SentimentSeries?> Sentiment = new(() => File.Exists(SentimentFile) ? SentimentSeries.Load(SentimentFile) : null);

		private static WalkForwardSetup[] HulbertSetups => Sentiment.Value is { } sentiment
			? [HulbertNasdaqSentimentStrategy.WalkForwardSetup(sentiment)]
			: [];

		private const decimal InitialInvestment  = 1000;
		private const decimal AmountEachMonth    = 1000;
		private const decimal AnnualInterestRate = 0; // percent a year earned on cash, 5 = 5%
		// =====================================

		private const int                  _holdingPeriodDays = 30; // used by Program.OldAndDirty.cs
		private static IStockPriceProvider _client;

		[STAThread]
		static void Main(string[] args)
		{
			Console.OutputEncoding = System.Text.Encoding.UTF8;
			Console.InputEncoding  = System.Text.Encoding.UTF8;

			if (TestRebalancing)
			{
				RunRebalancing();
				Console.Read();
				return;
			}

			string security = Security;
			var    setup    = Setup;

			Console.WriteLine("Security: " + security);
			Console.WriteLine("Strategy: " + (CompareStrategies ? string.Join(" vs ", SetupsToCompare.Select(x => x.StrategyName)) : setup.StrategyName));
			decimal initialInvestment  = InitialInvestment;
			Console.WriteLine($"Initial investment: {initialInvestment:C}");
			decimal amountEachMonth    = AmountEachMonth;
			Console.WriteLine($"Amount each month: {amountEachMonth:C}");
			Console.WriteLine($"Interest on cash: {AnnualInterestRate}% a year");

			Console.WriteLine(Sentiment.Value is { } sentiment
				? $"Sentiment data: {sentiment.FirstDate:yyyy-MM-dd} - {sentiment.LastDate:yyyy-MM-dd}"
				: $"No sentiment data ({SentimentFile}), skipping the Hulbert strategy.");

			_client = new YahooFinanceProvider();
			var dataPoints = _client.GetLast10YearsOfPrices(security);

			DateTime? fromDate = new DateTime(2014, 5, 22);
			Console.WriteLine("Starting from: " + fromDate);
			DateTime? toDate = new DateTime(2029, 1, 1);

			dataPoints = dataPoints.SkipWhile(dp => dp.Date < fromDate).Where(dp => dp.Date < toDate).ToList();

			if (CompareStrategies)
			{
				var comparison = StrategyComparer.Compare(
					new ComparisonSettings(security, dataPoints, initialInvestment, amountEachMonth, AnnualInterestRate),
					SetupsToCompare);

				PrintComparison(comparison);
				ScottPlotHelper.DrawComparison(comparison);

				Console.Read();
				return;
			}

			var walkForwardResult = RunWalkForward(setup, security, initialInvestment, amountEachMonth, dataPoints);
			
			Console.WriteLine($"Total invested: {walkForwardResult.TotalInvested:C}, final: {walkForwardResult.FinalInvestment:C}, XIRR %: {walkForwardResult.Xirr:N}");
			
			// Buy & Hold takes no deposits, so with monthly deposits the fair benchmark is DCA
			StrategyBase benchmark = amountEachMonth > 0
				? new DcaStrategy(security, amountEachMonth)
				: new BuyAndHoldStrategy(security);

			Console.WriteLine(Environment.NewLine + $"{benchmark.Name}:");
			var benchmarkReport = benchmark.Run(dataPoints.SkipWhile(x => x.Date <= walkForwardResult.OOSRunReports[0].StartDate).ToList(), true, initialInvestment, initialInvestment,
				annualInterestRate: AnnualInterestRate);
			Console.WriteLine($"{benchmarkReport.FinalInvestment:C}, XIRR %: {benchmarkReport.Xirr:N}");

			Console.WriteLine(Environment.NewLine + "Starting monkey tests..." + Environment.NewLine);
			
			var monkeyTester = new MonkeyTester();
			int oosStartIndex = dataPoints.TakeWhile(x => x.Date < walkForwardResult.OOSRunReports[0].StartDate).Count();
			var monkeyTestResults = monkeyTester.Run(dataPoints, walkForwardResult.OOSRunReports.Last().Strategy, initialInvestment, oosStartIndex, AnnualInterestRate);
			
			Console.WriteLine("Monkey test results:" + Environment.NewLine);
			Console.WriteLine($"90% of monkey tests with random entry returned below {monkeyTestResults.RandomEnter90PercentFinalInvestment:C}");
			Console.WriteLine($"90% of monkey tests with random exit returned below {monkeyTestResults.RandomExit90PercentFinalInvestment:C}");
			Console.WriteLine($"90% of monkey tests with random entry and exit returned below {monkeyTestResults.RandomEnterAndExit90PercentFinalInvestment:C}");
			
			Console.WriteLine();
			
			Console.WriteLine($"Is our strategy better than 90% of monkey test runs with random entry? - {walkForwardResult.FinalInvestment > monkeyTestResults.RandomEnter90PercentFinalInvestment}");
			Console.WriteLine($"Is our strategy better than 90% of monkey test runs with random exit? - {walkForwardResult.FinalInvestment > monkeyTestResults.RandomExit90PercentFinalInvestment}");
			Console.WriteLine($"Is our strategy better than 90% of monkey test runs with random entry and exit? - {walkForwardResult.FinalInvestment > monkeyTestResults.RandomEnterAndExit90PercentFinalInvestment}");
			
			const int monteCarloSimulations = 2500;
			Console.Write(Environment.NewLine + $"Starting Monte Carlo Simulations ({monteCarloSimulations} permutations)..." + Environment.NewLine);

			var mctResults = MonteCarloTester.Run(walkForwardResult, dataPoints, monteCarloSimulations);

			Console.Write(Environment.NewLine + "Results:" + Environment.NewLine);

			foreach (var mctResult in mctResults)
			{
				Console.WriteLine($"OOS Period: {mctResult.OriginalOOSReport.StartDate:Y} - {mctResult.OriginalOOSReport.EndDate:Y}");
				Console.WriteLine($"Median Drawdown: {mctResult.MedianDrawdown/100:P}");
				Console.WriteLine($"Median Profit Ratio: {mctResult.MedianProfitRatio:N}");
				Console.WriteLine($"Median Return to Drawdown ratio: {mctResult.MedianReturnToDrawdownRatio:N}");
				Console.WriteLine($"Probability of making money: {mctResult.ProbabilityOfMakingMoney:P}");
				
				Console.WriteLine();
			}

			ScottPlotHelper.DrawEquityCurve(security, walkForwardResult.OOSRunsPassedOOSFilterCount / (decimal)walkForwardResult.OOSRunReports.Count, walkForwardResult.OOSEquityCurve);
			var heatmapStrategy = walkForwardResult.OOSRunReports[0].Strategy;
			ScottPlotHelper.ShowHeatMap(security, walkForwardResult.InSampleHeatMap, heatmapStrategy.HeatmapAxisLabels, heatmapStrategy.HeatmapValueLabel, false);

			Console.Read();
		}

		private static void PrintComparison(ComparisonResult comparison)
		{
			var reports = comparison.Strategies[0].Result.OOSRunReports;

			Console.WriteLine(Environment.NewLine + $"Out-of-sample {reports[0].StartDate:yyyy-MM-dd} - {reports.Last().EndDate:yyyy-MM-dd}, total invested {comparison.TotalInvested[^1].Value:C}" + Environment.NewLine);
			Console.WriteLine(comparison.ToTable());

			foreach (var (name, result) in comparison.Strategies)
				Console.WriteLine(Environment.NewLine + name + Environment.NewLine + result.ParametersTable());
		}

		private static WalkForwardResult RunWalkForward(WalkForwardSetup setup, string ticker, decimal initialInvestment, decimal amountEachMonth, IList<StockPrice> dataPoints)
		{
			var walkForwardTester = new WalkForwardTester(() => setup.GenerateStrategies(ticker, amountEachMonth), setup.IsLastBetter);

			return walkForwardTester.Run(
				dataPoints, 
				initialInvestment, 
				setup.InSampleMonths, 
				setup.OutOfSampleMonths, 
				setup.InSampleFilter, 
				setup.OutOfSampleFilter,
				AnnualInterestRate);
		}
	}
}