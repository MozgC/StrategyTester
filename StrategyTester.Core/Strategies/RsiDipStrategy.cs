namespace StrategyTester;

/// <summary>
/// Buys the dips in an uptrend and never sells: invests all cash when the close is above its SmaDays moving average
/// and RSI(RsiDays) is below BuyBelow. Until then the money (monthly deposits included) waits in cash.
/// </summary>
public class RsiDipStrategy : StrategyBase
{
	public readonly int     SmaDays;
	public readonly int     RsiDays;
	public readonly decimal BuyBelow;

	private decimal[] _sma = [];
	private decimal[] _rsi = [];
	private bool      _isSignal;

	public RsiDipStrategy(string ticker, int smaDays, int rsiDays, decimal buyBelow, decimal amountEachMonth = 0)
		: base(
			ticker,
			"RSI dip in an uptrend",
			$"Buy when the price is above its {smaDays} day SMA and RSI({rsiDays}) is below {buyBelow}. Never sells.",
			$"SMA days = {smaDays}, RSI days = {rsiDays}, Buy below = {buyBelow}",
			amountEachMonth)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(smaDays);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rsiDays);

		SmaDays  = smaDays;
		RsiDays  = rsiDays;
		BuyBelow = buyBelow;
	}

	public override bool BuysOnFirstDay => false;

	public override IReadOnlyList<(string Name, string Value)> Parameters =>
		[("SMA days", $"{SmaDays}"), ("RSI days", $"{RsiDays}"), ("Buy below", $"{BuyBelow}")];

	// The SMA length is the third parameter: each cell collects the results of all the lengths
	public override (decimal x, decimal y) GetHeatmapKey() => (RsiDays, BuyBelow);

	public override (string x, string y) HeatmapAxisLabels => ("RSI days", "Buy when RSI is below");

	protected override void OnRunStarting()
	{
		_sma      = IndicatorFunctions.MovingAverageSeries(DataPoints, SmaDays);
		_rsi      = IndicatorFunctions.RelativeStrengthIndexSeries(DataPoints, RsiDays);
		_isSignal = false;
	}

	protected override bool CalcDailyParametersAndDecideIfCanBuyOrSell(int currentIndex)
	{
		if (currentIndex < SmaDays - 1 || currentIndex < RsiDays)
			return false;

		_isSignal = DataPoints[currentIndex].ClosingPrice > _sma[currentIndex] && _rsi[currentIndex] < BuyBelow;

		return true;
	}

	protected override bool ShouldEnter() => _isSignal;

	protected override bool ShouldExit() => false;

	public override IEnumerable<StrategyBase> GenerateStrategies(string ticker) => ParameterGrid(ticker, AmountEachMonth);

	// SMA 50..250 step 10, RSI 2..14 days, buy below 5..50 step 5
	public static IEnumerable<StrategyBase> ParameterGrid(string ticker, decimal amountEachMonth = 0)
	{
		for (int smaDays = 50; smaDays <= 250; smaDays += 10)
		{
			for (int rsiDays = 2; rsiDays <= 14; rsiDays++)
			{
				for (int buyBelow = 5; buyBelow <= 50; buyBelow += 5)
				{
					yield return new RsiDipStrategy(ticker, smaDays, rsiDays, buyBelow, amountEachMonth);
				}
			}
		}
	}

	// At least one buy, so that "stay in cash" can't win a falling in-sample period
	public static WalkForwardSetup WalkForwardSetup => new(
		StrategyName:       "RSI dip",
		GenerateStrategies: ParameterGrid,
		InSampleFilter:     r => r.TotalTradeCount >= 1,
		OutOfSampleFilter:  r => r.FinalProfitRatio > 1,
		IsLastBetter:       x => x.last.FinalInvestment > x.best.FinalInvestment);
}
