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

	/// <summary>The parameters used in each out-of-sample window, as fixed-width text: a header and one line per window.</summary>
	public string ParametersTable()
	{
		var names = OOSRunReports[0].Strategy.Parameters.Select(x => x.Name).ToList();

		if (names.Count == 0)
			return "No parameters: the same rule in every period.";

		var rows = OOSRunReports
			.Select(x => x.Strategy.Parameters.Select(p => p.Value).Prepend($"{x.StartDate:yyyy-MM}").ToList())
			.Prepend(names.Prepend("Out-of-sample year starting").ToList())
			.ToList();

		var widths = Enumerable.Range(0, names.Count + 1).Select(i => rows.Max(row => row[i].Length)).ToList();

		return string.Join(Environment.NewLine, rows.Select(row => string.Join("  ", row.Select((cell, i) => cell.PadRight(widths[i]))).TrimEnd()));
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