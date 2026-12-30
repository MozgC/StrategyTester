using System.Collections.Concurrent;

namespace StrategyTester;

public class WalkForwardResult
{
	public IList<RunReport>                                            OOSRunReports;
	public List<(DateTime, decimal)>                                   OOSEquityCurve;
	public ConcurrentDictionary<(decimal x, decimal y), List<decimal>> InSampleHeatMap;
	public int                                                         OOSRunsPassedOOSFilterCount;
	
	public decimal FinalInvestment => OOSRunReports.Last().FinalInvestment;

		/// <summary>Starting value plus all deposits.</summary>
	public decimal TotalInvested => OOSRunReports[0].InitialInvestment + OOSRunReports.Sum(x => x.TotalDeposited);

	/// <summary>Time-weighted growth of $1 over all out-of-sample windows.</summary>
	public decimal FinalProfitRatio => OOSRunReports.Aggregate(1m, (ratio, x) => ratio * x.FinalProfitRatio);

	/// <summary>Money-weighted annual return in percent over all out-of-sample windows.</summary>
	public decimal? Xirr => Helpers.GetXirrPercent(
		OOSRunReports[0].StartDate,
		OOSRunReports[0].InitialInvestment,
		OOSRunReports.SelectMany(x => x.Deposits).ToList(),
		OOSRunReports.Last().EndDate,
		FinalInvestment);

	/// <summary>Account value at the end of every out-of-sample day.</summary>
	public IReadOnlyList<(DateTime Date, decimal Value)> DailyValues => OOSRunReports.SelectMany(x => x.DailyValues).ToList();

	public int TotalTradeCount => OOSRunReports.Sum(x => x.TotalTradeCount);

	/// <summary>Time-weighted average growth per year, in percent.</summary>
	public decimal YearlyReturnPercent
	{
		get
		{
			double years = (OOSRunReports.Last().EndDate - OOSRunReports[0].StartDate).TotalDays / 365;

			return years > 0 ? (decimal)Math.Min(Helpers.GetAvgPercentPerYear(1, FinalProfitRatio, years), 1e20) : 0;
		}
	}

	/// <summary>Largest time-weighted fall from a peak over all out-of-sample days, in percent. Also counts falls spanning several windows.</summary>
	public decimal MaxDrawdownPercent
	{
		get
		{
			var     deposits = OOSRunReports.SelectMany(x => x.Deposits).ToDictionary(x => x.Date, x => x.Amount);
			decimal previous = OOSRunReports[0].InitialInvestment;
			decimal index = 1, peak = 1, maxDrawdown = 0;

			foreach (var (date, value) in DailyValues)
			{
				decimal deposit = deposits.GetValueOrDefault(date);

				if (previous > 0)
					index *= (value - deposit) / previous;

				previous    = value;
				peak        = Math.Max(peak, index);
				maxDrawdown = Math.Max(maxDrawdown, (peak - index) / peak * 100);
			}

			return maxDrawdown;
		}
	}

	public decimal PercentOfOOSRunsPassedFilter => (decimal)OOSRunsPassedOOSFilterCount / OOSRunReports.Count;

	public WalkForwardResult(
		IList<RunReport>                                            ooSRunReports, 
		List<(DateTime, decimal)>                                   ooSEquityCurve, 
		ConcurrentDictionary<(decimal x, decimal y), List<decimal>> iSHeatMap, 
		int                                                         ooSRunsPassedOOSFilterCount)
	{
		OOSRunReports               = ooSRunReports;
		OOSEquityCurve              = ooSEquityCurve;
		InSampleHeatMap             = iSHeatMap;
		OOSRunsPassedOOSFilterCount = ooSRunsPassedOOSFilterCount;
	}
}