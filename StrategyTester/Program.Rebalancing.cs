namespace StrategyTester
{
	partial class Program
	{
		private static readonly string[] PortfolioTickers = ["SMH", "XBI", "XLF", "XLP"];

		private static void RunRebalancing()
		{
			var provider = new YahooAdjustedPriceProvider();

			var data = PortfolioData.Align(PortfolioTickers.Select(x => (x, provider.GetAllPrices(x))).ToList());

			var results = new[]
				{
					PortfolioStrategy.NoRebalancing,
					PortfolioStrategy.BuyUnderweight,
					PortfolioStrategy.SellOverweight,
					PortfolioStrategy.BuyCheap,
					PortfolioStrategy.SellExpensiveBuyCheap
				}
				.Select(x => PortfolioWalkForward.Run(data, x, InitialInvestment, AmountEachMonth))
				.ToList();

			var title = $"{string.Join(", ", PortfolioTickers)}, out-of-sample {results[0].DailyValues[0].Date:yyyy-MM-dd} - {results[0].DailyValues[^1].Date:yyyy-MM-dd}";

			Console.WriteLine(title + $", total invested {results[0].TotalInvested:C}" + Environment.NewLine);
			Console.WriteLine(PortfolioResult.ToTable(results));

			foreach (var result in results.Where(x => x.Parameters[0].Used.Mode != RebalanceMode.NoRebalancing))
			{
				Console.WriteLine(Environment.NewLine + result.Name);

				foreach (var (start, used) in result.Parameters)
					Console.WriteLine($"  {start:yyyy-MM}  {used}");
			}

			ScottPlotHelper.DrawPortfolios(title, results);
		}
	}
}
