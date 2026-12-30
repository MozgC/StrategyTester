namespace StrategyTester
{
	public static class Helpers
	{
		public static double GetYears(IList<StockPrice> dataPoints)
		{
			return (dataPoints.Last().Date - dataPoints[0].Date).TotalDays / 365;
		}

		public static double GetAvgPercentPerYear(decimal initialInvestment, decimal finalAmount, double years)
		{
			return Math.Pow((double)(finalAmount / initialInvestment), 1 / years) * 100 - 100;
		}

		/// <summary>
		/// The annual rate at which the starting value and the deposits grow to exactly the final value, in percent.
		/// Null if nothing was invested, no time passed or the rate is out of range.
		/// </summary>
		public static decimal? GetXirrPercent(
			DateTime                                       startDate,
			decimal                                        initialInvestment,
			IReadOnlyList<(DateTime Date, decimal Amount)> deposits,
			DateTime                                       endDate,
			decimal                                        finalAmount)
		{
			if (endDate <= startDate || initialInvestment + deposits.Sum(x => x.Amount) <= 0)
				return null;

			// Value of all money put in, compounded to the end date, minus what we actually have. Increases with the rate.
			double Difference(double rate)
			{
				double Grown(DateTime date, decimal amount) => (double)amount * Math.Pow(1 + rate, (endDate - date).TotalDays / 365);

				return Grown(startDate, initialInvestment) + deposits.Sum(x => Grown(x.Date, x.Amount)) - (double)finalAmount;
			}

			double low  = -0.999999;
			double high = 1;

			while (Difference(high) < 0 && high < 1e9)
				high *= 10;

			if (Difference(low) > 0 || Difference(high) < 0)
				return null;

			for (int i = 0; i < 100; i++)
			{
				double middle = (low + high) / 2;

				if (Difference(middle) > 0)
					high = middle;
				else
					low = middle;
			}

			return (decimal)(low * 100);
		}
	}
}
