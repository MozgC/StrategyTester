namespace StrategyTester.Tests;

internal static class TestUtil
{
	public static readonly DateTime Start = new(2020, 1, 1);

	/// <summary>One price per calendar day starting at <see cref="Start"/>.</summary>
	public static List<StockPrice> Daily(params decimal[] prices) => Daily(Start, prices);

	public static List<StockPrice> Daily(DateTime start, params decimal[] prices) =>
		prices.Select((p, i) => new StockPrice(start.AddDays(i), p)).ToList();

	public static string UniqueTicker() => "T_" + Guid.NewGuid().ToString("N");

	/// <summary>One point per month, so every point after the first is a deposit day.</summary>
	public static List<StockPrice> Monthly(params decimal[] prices) =>
		prices.Select((p, i) => new StockPrice(Start.AddMonths(i), p)).ToList();

	/// <summary>A new account that starts with initialInvestment in cash. The log is the buys and sells only.</summary>
	public static (decimal result, string log) Execute(this StrategyBase strategy, IList<StockPrice> data, decimal initialInvestment)
	{
		var report = strategy.Run(data, true, initialInvestment, initialInvestment);

		return (report.FinalInvestment, report.Debug[..report.Debug.IndexOf("Avg year", StringComparison.Ordinal)]);
	}
}

/// <summary>
/// Strategy whose entry/exit signals are scripted by day index, so Strategy.Run bookkeeping can be tested in isolation.
/// </summary>
internal sealed class ScriptedStrategy : StrategyBase
{
	private readonly HashSet<int> _enterDays;
	private readonly HashSet<int> _exitDays;
	private          int          _currentIndex;

	public bool EnterAlways { get; init; }
	public bool ExitAlways  { get; init; }
	public int  HeatmapX    { get; init; }

	/// <summary>Amount to invest on an entry signal; null = all cash (the base default).</summary>
	public decimal? BuyAmount { get; init; }

	/// <summary>False = ignore Run(buyOnFirstDay: true), like strategies that decide all entries themselves.</summary>
	public bool AllowBuyOnFirstDay { get; init; } = true;

	public override bool BuysOnFirstDay => AllowBuyOnFirstDay;

	public ScriptedStrategy(IEnumerable<int>? enterDays = null, IEnumerable<int>? exitDays = null, decimal amountEachMonth = 0)
		: base("TEST", "Scripted", "Scripted", "Scripted", amountEachMonth)
	{
		_enterDays        = new HashSet<int>(enterDays ?? Enumerable.Empty<int>());
		_exitDays         = new HashSet<int>(exitDays  ?? Enumerable.Empty<int>());
		HoldingPeriodDays = 0;
	}

	public override (decimal x, decimal y) GetHeatmapKey() => (HeatmapX, 0);

	protected override decimal GetAmountToBuy() => BuyAmount ?? base.GetAmountToBuy();

	protected override bool CalcDailyParametersAndDecideIfCanBuyOrSell(int currentIndex)
	{
		_currentIndex = currentIndex;
		return true;
	}

	protected override bool ShouldEnter() => EnterAlways || _enterDays.Contains(_currentIndex);
	protected override bool ShouldExit()  => ExitAlways  || _exitDays .Contains(_currentIndex);
}
