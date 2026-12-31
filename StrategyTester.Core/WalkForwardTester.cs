using System.Collections.Concurrent;

namespace StrategyTester
{
	public class WalkForwardTester
	{
		private readonly Func<IEnumerable<StrategyBase>>                  _getStrategiesWithDifferentParams;
		private readonly Func<(RunReport best, RunReport last), bool> _areLastResultsBetter;
		
		public WalkForwardTester(
			Func<IEnumerable<StrategyBase>>                  getGetStrategiesWithDifferentParamsWithDifferentParams, 
			Func<(RunReport best, RunReport last), bool> areLastResultsBetter)
		{
			_getStrategiesWithDifferentParams  = getGetStrategiesWithDifferentParamsWithDifferentParams;
			_areLastResultsBetter              = areLastResultsBetter;
		}

		public WalkForwardResult Run(
			IList<StockPrice>      allData, 
			decimal                initialInvestment, 
			int                    inSampleMonths, 
			int                    outOfSampleMonths, 
			Func<RunReport, bool>  iisFilter,
			Func<RunReport, bool>? oosFilter = null,
			decimal                annualInterestRate = 0)
		{
			var equityCurve                 = new List<(DateTime, decimal)>();
			List<RunReport> oosReports      = new ();
			var heatMap                     = new ConcurrentDictionary<(decimal x, decimal y), List<decimal>>();
			int ooSRunsPassedOOSFilterCount = 0;
			decimal initialShares           = 0;
			decimal initialCash             = initialInvestment;
			StockPrice? lastBuy             = null;
			decimal? initialCostBasis       = null;
			object? initialState            = null;
			decimal startingInvestment      = initialInvestment;
			bool firstOosRun                = true;
			
			Console.Write(Environment.NewLine + "Beginning Walk-Forward..." + Environment.NewLine);

			var windows = GetInSampleAndOutSampleData(allData, inSampleMonths, outOfSampleMonths).ToList();

			if (windows.Count == 0)
			{
				int months = allData.Select(x => (x.Date.Year, x.Date.Month)).Distinct().Count();
				string range = allData.Count == 0 ? "no data" : $"{allData[0].Date:yyyy-MM} - {allData[^1].Date:yyyy-MM}";

				throw new ArgumentException(
					$"Not enough data for walk-forward: need at least {inSampleMonths + outOfSampleMonths} months " +
					$"({inSampleMonths} in-sample + {outOfSampleMonths} out-of-sample), got {months} ({range}).", nameof(allData));
			}

			var history = allData.OrderBy(x => x.Date).ToList();

			foreach (var inSampleAndOutSampleData in windows)
			{
				if (equityCurve.Count == 0)
					equityCurve.Add((inSampleAndOutSampleData.OutOfSample[0].Date, initialInvestment));
				
				Console.WriteLine(Environment.NewLine + $"Optimization from {inSampleAndOutSampleData.InSample[0].Date:yyyy-MM} till {inSampleAndOutSampleData.InSample.Last().Date:yyyy-MM}...");
				
				// All the earlier prices come along with each window, so that indicators are warmed up from its first day
				var (inSample,    inSampleStart) = WithHistory(history, inSampleAndOutSampleData.InSample);
				var (outOfSample, oosStart)      = WithHistory(history, inSampleAndOutSampleData.OutOfSample);

				var (bestStrategy, _) = FindBestStrategyOnInSample(inSample, iisFilter, heatMap, startingInvestment, inSampleStart, annualInterestRate);

				if (bestStrategy == null)
					throw new Exception("No best strategy has been found, most likely all results failed the InSample filter.");
				
				Console.WriteLine($"Best strategy: {bestStrategy.ParametersDescription}");

				var oosRunReport  = bestStrategy.Run(outOfSample, firstOosRun, initialInvestment, initialCash, initialShares, lastBuy, initialCostBasis,
					isContinuation: !firstOosRun, initialState: initialState,
					startIndex: oosStart, annualInterestRate: annualInterestRate);

				bool passedOOSFilter = oosFilter == null || oosFilter(oosRunReport);
				
				if (passedOOSFilter)
					ooSRunsPassedOOSFilterCount++;
				
				// next OOS run will continue from current OOS run's final investment
				initialCash       = oosRunReport.FinalCash;
				initialShares     = oosRunReport.FinalShares;
				lastBuy           = oosRunReport.LastBuy;
				initialCostBasis  = oosRunReport.FinalCostBasis;
				initialInvestment = oosRunReport.FinalInvestment;
				initialState      = oosRunReport.FinalState;

				oosReports .Add(oosRunReport);
				equityCurve.Add((inSampleAndOutSampleData.OutOfSample.Last().Date, oosRunReport.FinalInvestment));
				firstOosRun = false;
				
				Console.WriteLine($"OOS run from {inSampleAndOutSampleData.OutOfSample[0].Date:yyyy-MM} till {inSampleAndOutSampleData.OutOfSample.Last().Date:yyyy-MM}: {oosRunReport.InitialInvestment:C} -> {oosRunReport.FinalInvestment:C}, Passed OOS Filter = {passedOOSFilter}");
			}

			return new WalkForwardResult(oosReports, equityCurve, heatMap, ooSRunsPassedOOSFilterCount);
		}
		
		// The list is built once per window and shared by all the strategies, so they also share the cached indicators
		private static (List<StockPrice> dataPoints, int startIndex) WithHistory(List<StockPrice> history, IList<StockPrice> window)
		{
			int startIndex = history.IndexOf(window[0]);

			return (history.GetRange(0, startIndex + window.Count), startIndex);
		}

		public class InSampleAndOutSampleData
		{
			public IList<StockPrice> InSample    { get; }
			public IList<StockPrice> OutOfSample { get; }
			
			public InSampleAndOutSampleData(IList<StockPrice> inSample, IList<StockPrice> outOfSample)
			{
				InSample    = inSample;
				OutOfSample = outOfSample;
			}
		}

		public static IEnumerable<InSampleAndOutSampleData> GetInSampleAndOutSampleData(
			IList<StockPrice> allData,
			int               inSampleMonths, 
			int               outOfSampleMonths)
		{
			var monthlyGroups = allData
				.GroupBy(x => new { x.Date.Year, x.Date.Month })
				.OrderBy(g => g.Key.Year).ThenBy(g => g.Key.Month)
				.Select (g => g.OrderBy(x => x.Date).ToList())
				.ToList ();
			
			for (int oosStartMonth = inSampleMonths; oosStartMonth + outOfSampleMonths <= monthlyGroups.Count; oosStartMonth += outOfSampleMonths)
			{
				int inSampleEndMonth  = oosStartMonth;  // End of In-Sample

				// On last iteration use a longer OOS period.
				// For example, if now is February 2026 and we have 48 months IS period & 12 months OOS period,
				// then the last InSample period should be January 2021 - December 2024,
				// and the last OOS period should be January 2025 - February 2026 (14 months).
				bool lastIteration = oosStartMonth + 2 * outOfSampleMonths > monthlyGroups.Count;

				int oosEndMonth = lastIteration
					? monthlyGroups.Count
					: oosStartMonth + outOfSampleMonths;

				// Prepare InSample data

				// Unanchored:
				// var isData = monthlyGroups.Take(isEndMonth).SelectMany(x => x).ToList();

				// Anchored:
				var isData = monthlyGroups.Skip(oosStartMonth - inSampleMonths).Take(inSampleMonths).SelectMany(x => x).ToList();

				// OOS test
				var oosData = monthlyGroups
					.Skip(inSampleEndMonth)
					.Take(oosEndMonth - inSampleEndMonth)
					.SelectMany(x => x)
					.ToList();

				yield return new InSampleAndOutSampleData(isData, oosData);
			}
		}

		public (StrategyBase?, RunReport?) FindBestStrategyOnInSample(
			IList<StockPrice> inSample,
			Func<RunReport, bool> iisFilter,
			ConcurrentDictionary<(decimal x, decimal y), List<decimal>> heatmap,
			decimal initialInvestment  = 1000, // matters when the strategies take monthly deposits
			int     startIndex         = 0,
			decimal annualInterestRate = 0)
		{
			RunReport?    bestRunReport = null;
			StrategyBase? bestStrategy  = null;
			long          bestIndex     = -1;
			var           bestLock      = new object();

			var strategies = _getStrategiesWithDifferentParams().ToList();

			// Heatmap entries are collected by grid position and added afterwards, so they don't depend on thread timing
			var heatmapEntries = new ((decimal x, decimal y) key, decimal value)?[strategies.Count];

			Parallel.For(0, strategies.Count, i =>
			{
				var strategy  = strategies[i];
				var runReport = strategy.Run(inSample, true, initialInvestment, initialInvestment, startIndex: startIndex, annualInterestRate: annualInterestRate);

				if (!iisFilter(runReport))
					return;

				heatmapEntries[i] = (runReport.HeatmapKey, runReport.HeatmapValue);

				// Update the best candidate under a lock to make read/compare/write atomic.
				lock (bestLock)
				{
					// Of equally good strategies the first one in the grid wins, whichever finishes first
					if (bestRunReport == null
						|| _areLastResultsBetter((bestRunReport, runReport))
						|| (i < bestIndex && !_areLastResultsBetter((runReport, bestRunReport))))
					{
						bestRunReport = runReport;
						bestStrategy  = strategy;
						bestIndex     = i;
					}
				}
			});

			foreach (var entry in heatmapEntries)
			{
				if (entry is not var (key, value))
					continue;

				var list = heatmap.GetOrAdd(key, _ => new List<decimal>());
				lock (list)
				{
					list.Add(value);
				}
			}

			return (bestStrategy, bestRunReport);
		}
	}
}
