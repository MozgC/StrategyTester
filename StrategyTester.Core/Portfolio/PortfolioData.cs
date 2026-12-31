using System.Collections.Concurrent;

namespace StrategyTester;

/// <summary>Price series of several securities on the same days.</summary>
public class PortfolioData
{
	/// <summary>Days of daily returns the volatility is measured on.</summary>
	public const int VolatilityDays = 60;

	public IReadOnlyList<string>            Tickers { get; }
	public IReadOnlyList<IList<StockPrice>> Series  { get; }

	private readonly ConcurrentDictionary<int, decimal[]> _volatility = new();

	private PortfolioData(IReadOnlyList<string> tickers, IReadOnlyList<IList<StockPrice>> series)
	{
		Tickers = tickers;
		Series  = series;
	}

	public int      Count             => Tickers.Count;
	public int      Days              => Series[0].Count;
	public DateTime Date(int day)     => Series[0][day].Date;

	/// <summary>Keeps only the days that every security has a price for.</summary>
	public static PortfolioData Align(IReadOnlyList<(string Ticker, IList<StockPrice> Prices)> securities)
	{
		ArgumentOutOfRangeException.ThrowIfZero(securities.Count, nameof(securities));

		var common = securities[0].Prices.Select(x => x.Date.Date).ToHashSet();

		foreach (var (_, prices) in securities.Skip(1))
			common.IntersectWith(prices.Select(x => x.Date.Date));

		var series = securities
			.Select(x => (IList<StockPrice>)x.Prices.Where(p => common.Contains(p.Date.Date)).OrderBy(p => p.Date).ToList())
			.ToList();

		return new PortfolioData(securities.Select(x => x.Ticker).ToList(), series);
	}

	/// <summary>Annualized standard deviation of the last VolatilityDays daily returns; 0 until there are that many.</summary>
	public decimal[] Volatility(int asset) => _volatility.GetOrAdd(asset, a =>
	{
		var prices = Series[a];
		var result = new decimal[prices.Count];

		for (int day = VolatilityDays; day < prices.Count; day++)
		{
			double sum = 0, sumOfSquares = 0;

			for (int i = day - VolatilityDays + 1; i <= day; i++)
			{
				double change = (double)(prices[i].ClosingPrice / prices[i - 1].ClosingPrice - 1);

				sum          += change;
				sumOfSquares += change * change;
			}

			double variance = (sumOfSquares - sum * sum / VolatilityDays) / (VolatilityDays - 1);

			result[day] = (decimal)Math.Sqrt(Math.Max(variance, 0) * 252);
		}

		return result;
	});
}
