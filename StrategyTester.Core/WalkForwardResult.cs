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