namespace StrategyTester;

/// <summary>
/// DCA that invests less when the price is high and more when it's low, and never sells.
/// The price is high (low) when it's more than Band above (below) its SmaDays moving average. Each calendar month has an
/// allowance: HighShare of the monthly amount while the price is high, the monthly amount while it's normal, LowMultiple
/// monthly amounts while it's low. Whenever the allowance is more than what was already invested this month, the
/// difference is bought. What isn't invested waits in cash for a low price.
/// </summary>
public class PriceAwareDcaStrategy : StrategyBase
{
	public readonly int     SmaDays;
	public readonly decimal Band;        // 0.05 = 5% from the average
	public readonly decimal HighShare;   // 0 = buy nothing while the price is high
	public readonly decimal LowMultiple;

	private decimal[] _sma = [];
	private int       _month;
	private decimal   _investedThisMonth;
	private decimal   _toInvest;

	public PriceAwareDcaStrategy(string ticker, int smaDays, decimal band, decimal highShare, decimal lowMultiple, decimal amountEachMonth = 0)
		: base(
			ticker,
			"Price-aware DCA",
			$"DCA that invests {highShare:P0} of the monthly amount when the price is {band:P0} above its {smaDays} day SMA, and {lowMultiple} times the amount when it's {band:P0} below.",
			$"SMA days = {smaDays}, Band = {band:P0}, High share = {highShare:P0}, Low multiple = {lowMultiple}",
			amountEachMonth)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(smaDays);
		ArgumentOutOfRangeException.ThrowIfNegative(band);
		ArgumentOutOfRangeException.ThrowIfNegative(highShare);
		ArgumentOutOfRangeException.ThrowIfLessThan(lowMultiple, 1);

		SmaDays     = smaDays;
		Band        = band;
		HighShare   = highShare;
		LowMultiple = lowMultiple;
	}

	public override bool BuysOnFirstDay => false;

	public override IReadOnlyList<(string Name, string Value)> Parameters =>
		[("SMA days", $"{SmaDays}"), ("Band", $"{Band:P0}"), ("High share", $"{HighShare:P0}"), ("Low multiple", $"{LowMultiple}")];

	public override (decimal x, decimal y) GetHeatmapKey() => (Band * 100, HighShare * 100);

	public override (string x, string y) HeatmapAxisLabels => ("Band, %", "Share invested when high, %");

	protected override void OnRunStarting()
	{
		_sma               = IndicatorFunctions.MovingAverageSeries(DataPoints, SmaDays);
		_month             = 0;
		_investedThisMonth = 0;
		_toInvest          = 0;
	}

	protected override bool CalcDailyParametersAndDecideIfCanBuyOrSell(int currentIndex)
	{
		var dp    = DataPoints[currentIndex];
		int month = dp.Date.Year * 12 + dp.Date.Month;

		if (month != _month)
		{
			_month             = month;
			_investedThisMonth = 0;
		}

		// Without monthly deposits the initial investment is the installment
		decimal installment = AmountEachMonth > 0 ? AmountEachMonth : InitialInvestment;
		decimal share       = 1;

		// Until there is enough history the price counts as normal
		if (currentIndex >= SmaDays - 1)
		{
			if (dp.ClosingPrice > _sma[currentIndex] * (1 + Band))
				share = HighShare;
			else if (dp.ClosingPrice < _sma[currentIndex] * (1 - Band))
				share = LowMultiple;
		}

		_toInvest = installment * share - _investedThisMonth;

		return true;
	}

	protected override bool ShouldEnter() => _toInvest > 0;

	protected override decimal GetAmountToBuy() => _toInvest;

	protected override void OnBought(StockPrice dp, decimal amount) => _investedThisMonth += amount;

	protected override bool ShouldExit() => false;

	public override IEnumerable<StrategyBase> GenerateStrategies(string ticker) => ParameterGrid(ticker, AmountEachMonth);

	public static IEnumerable<StrategyBase> ParameterGrid(string ticker, decimal amountEachMonth = 0) =>
		from smaDays in new[] { 50, 100, 150, 200 }
		from band in new[] { 0m, 0.05m, 0.10m, 0.15m, 0.2m, 0.25m, 0.3m, 0.35m, 0.4m, 0.45m, 0.5m }
		from highShare in new[] { 0m, 0.25m, 0.5m, 0.75m }
		from lowMultiple in new[] { 1.5m, 2m, 3m, 5m, 100m } // 100 = all the saved cash
		select new PriceAwareDcaStrategy(ticker, smaDays, band, highShare, lowMultiple, amountEachMonth);

	public static WalkForwardSetup WalkForwardSetup => new(
		StrategyName:       "Price-aware DCA",
		GenerateStrategies: ParameterGrid,
		InSampleFilter:     r => r.TotalTradeCount >= 1,
		OutOfSampleFilter:  r => r.FinalProfitRatio > 1,
		IsLastBetter:       x => x.last.FinalInvestment > x.best.FinalInvestment);
}
