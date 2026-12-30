using System.Collections.Concurrent;
using CodeJam.Threading;

namespace StrategyTester;

public class MonkeyTester
{
	public MonkeyTestResult Run(IList<StockPrice> dataPoints, StrategyBase strategy, decimal initialInvestment = 1000, int startIndex = 0, decimal annualInterestRate = 0)
	{
		ConcurrentBag<RunReport> randomEntryReports        = new();
		ConcurrentBag<RunReport> randomExitReports         = new();
		ConcurrentBag<RunReport> randomEntryAndExitReports = new();

		const int numberOfRuns = 8000;
		const int buyOrSellEveryXDays = 10;
				
		ParallelExtensions.RunInParallel(Enumerable.Range(0, numberOfRuns), i =>
		{
			var strat = FastCloner.FastCloner.ShallowClone(strategy);
				
			int x = Random.Shared.Next();
			strat.OverrideEntryLogic(() => Random.Shared.Next() % buyOrSellEveryXDays == 0);

			randomEntryReports.Add(strat.Run(dataPoints, true, initialInvestment, initialInvestment, startIndex: startIndex, annualInterestRate: annualInterestRate));
		});
		
		strategy.OverrideEntryLogic(null);

		ParallelExtensions.RunInParallel(Enumerable.Range(0, numberOfRuns), i =>
		{
			var strat = FastCloner.FastCloner.ShallowClone(strategy);
			
			int x = Random.Shared.Next();
			strat.OverrideExitLogic(() => Random.Shared.Next() % buyOrSellEveryXDays == 0);

			randomExitReports.Add(strat.Run(dataPoints, true, initialInvestment, initialInvestment, startIndex: startIndex, annualInterestRate: annualInterestRate));
		});
		
		ParallelExtensions.RunInParallel(Enumerable.Range(0, numberOfRuns), i =>
		{
			var strat = FastCloner.FastCloner.ShallowClone(strategy);
			
			int x = Random.Shared.Next();
			strat.OverrideEntryLogic(() => Random.Shared.Next() % buyOrSellEveryXDays == 0);
			int y = Random.Shared.Next();
			strat.OverrideExitLogic(() => Random.Shared.Next() % buyOrSellEveryXDays == 0);

			randomEntryAndExitReports.Add(strat.Run(dataPoints, true, initialInvestment, initialInvestment, startIndex: startIndex, annualInterestRate: annualInterestRate));
		});
		
		const int ninetyPercentRuns = (int)(numberOfRuns * 0.9m);

		return new MonkeyTestResult(
			randomEntryReports       .OrderBy(x => x.FinalInvestment).Skip(ninetyPercentRuns).First().FinalInvestment,
			randomExitReports        .OrderBy(x => x.FinalInvestment).Skip(ninetyPercentRuns).First().FinalInvestment,
			randomEntryAndExitReports.OrderBy(x => x.FinalInvestment).Skip(ninetyPercentRuns).First().FinalInvestment);
	}
}