using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

namespace StrategyTester
{
	public static class IndicatorFunctions
	{
		// Caches are scoped to the data series instance (by reference), not to ticker/date: Monte Carlo shuffles keep the
		// ticker and dates but change prices, and walk-forward windows change where the EMA seed starts.
		// ConditionalWeakTable lets a series' cache be collected together with the series.
		// NOTE: a series must not be mutated after indicators have been calculated on it.
		private static readonly ConditionalWeakTable<IList<StockPrice>, ConcurrentDictionary<int, decimal[]>> _maCache  = new();
		private static readonly ConditionalWeakTable<IList<StockPrice>, ConcurrentDictionary<int, decimal[]>> _emaCache = new();
		private static readonly ConditionalWeakTable<IList<StockPrice>, ConcurrentDictionary<int, decimal[]>> _rsiCache = new();

		/// <param name="ticker">Not used; kept for call-site compatibility.</param>
		public static decimal? MovingAverage(string ticker, IList<StockPrice> dataPoints, int periods, int currentDayIndex)
		{
			if (currentDayIndex < periods - 1) return null;  // Need 'periods' points: indexes currentDayIndex-periods+1 .. currentDayIndex

			return MovingAverageSeries(dataPoints, periods)[currentDayIndex];
		}

		/// <param name="ticker">Not used; kept for call-site compatibility.</param>
		public static decimal? ExponentialMovingAverage(string ticker, IList<StockPrice> dataPoints, int periods, int currentDayIndex)
		{
			if (currentDayIndex < periods - 1) return null;  // Need at least 'periods' points for SMA seed

			return ExponentialMovingAverageSeries(dataPoints, periods)[currentDayIndex];
		}

		/// <summary>
		/// The moving average for every day of the series (cached). Entries before index periods-1 are unused.
		/// Fetch it once and index into it in hot loops.
		/// </summary>
		public static decimal[] MovingAverageSeries(IList<StockPrice> dataPoints, int periods) =>
			_maCache
				.GetValue(dataPoints, _ => new ConcurrentDictionary<int, decimal[]>())
				.GetOrAdd(periods, static (p, data) => CalculateMaSeries(data, p), dataPoints);

		/// <summary>
		/// The exponential moving average for every day of the series (cached). Entries before index periods-1 are unused.
		/// </summary>
		public static decimal[] ExponentialMovingAverageSeries(IList<StockPrice> dataPoints, int periods) =>
			_emaCache
				.GetValue(dataPoints, _ => new ConcurrentDictionary<int, decimal[]>())
				.GetOrAdd(periods, static (p, data) => CalculateEmaSeries(data, p), dataPoints);

		/// <summary>
		/// Wilder's RSI (0..100) for every day of the series (cached). It needs 'periods' price changes,
		/// so entries before index periods are unused.
		/// </summary>
		public static decimal[] RelativeStrengthIndexSeries(IList<StockPrice> dataPoints, int periods) =>
			_rsiCache
				.GetValue(dataPoints, _ => new ConcurrentDictionary<int, decimal[]>())
				.GetOrAdd(periods, static (p, data) => CalculateRsiSeries(data, p), dataPoints);

		// Averages of the gains and losses: a simple average of the first 'periods' changes, then Wilder's smoothing
		private static decimal[] CalculateRsiSeries(IList<StockPrice> dataPoints, int periods)
		{
			var     rsi         = new decimal[dataPoints.Count];
			decimal averageGain = 0m;
			decimal averageLoss = 0m;

			for (int i = 1; i < dataPoints.Count; i++)
			{
				decimal change = dataPoints[i].ClosingPrice - dataPoints[i - 1].ClosingPrice;
				decimal gain   = Math.Max(change, 0);
				decimal loss   = Math.Max(-change, 0);

				if (i <= periods)
				{
					averageGain += gain / periods;
					averageLoss += loss / periods;
				}
				else
				{
					averageGain = (averageGain * (periods - 1) + gain) / periods;
					averageLoss = (averageLoss * (periods - 1) + loss) / periods;
				}

				if (i >= periods)
				{
					decimal total = averageGain + averageLoss;

					rsi[i] = total == 0 ? 50 : 100 * averageGain / total; // no price changes at all: neutral
				}
			}

			return rsi;
		}

		// Rolling sum: one pass whatever the period is
		private static decimal[] CalculateMaSeries(IList<StockPrice> dataPoints, int periods)
		{
			var averages = new decimal[dataPoints.Count];
			decimal sum  = 0m;

			for (int i = 0; i < dataPoints.Count; i++)
			{
				sum += dataPoints[i].ClosingPrice;

				if (i >= periods)
					sum -= dataPoints[i - periods].ClosingPrice;

				if (i >= periods - 1)
					averages[i] = sum / periods;
			}

			return averages;
		}

		// EMA for the whole series in one pass, seeded with the SMA of the first 'periods' prices.
		// Entries before index periods-1 are unused (callers get null for them).
		private static decimal[] CalculateEmaSeries(IList<StockPrice> dataPoints, int periods)
		{
			var emas = new decimal[dataPoints.Count];

			if (dataPoints.Count < periods)
				return emas;

			var alpha = 2m / (periods + 1m);

			decimal sma = 0m;
			for (int i = 0; i < periods; i++)
			{
				sma += dataPoints[i].ClosingPrice;
			}
			emas[periods - 1] = sma / periods;

			for (int i = periods; i < dataPoints.Count; i++)
			{
				emas[i] = alpha * dataPoints[i].ClosingPrice + (1 - alpha) * emas[i - 1];
			}

			return emas;
		}
	}
}
