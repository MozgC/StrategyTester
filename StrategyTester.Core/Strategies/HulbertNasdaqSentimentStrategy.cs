namespace StrategyTester;

/// <summary>
/// https://hulbertratings.com/nasdaq-sentiment/
/// Contrarian strategy on the Hulbert Nasdaq Newsletter Sentiment Index (HNNSI): the average Nasdaq exposure
/// recommended by short-term market timers, from -200% to +200%.
/// Invests all cash while the index is below BuyBelow (deposits made meanwhile are invested as they arrive, later ones
/// wait for the next such signal). If SellAbove is given, sells everything while the index is above it, otherwise never sells.
/// Each day acts on the value of the previous day, because the index is published after the close.
/// </summary>
public class HulbertNasdaqSentimentStrategy : StrategyBase
{
	/// <summary>Stands for "never sells" on the heatmap.</summary>
	private const decimal NeverSellHeatmapKey = 100;

	/// <summary>Parameters are picked in-sample only if their buy signal came up in at least this many separate episodes.</summary>
	private const int MinBuyEpisodes = 3;

	/// <summary>A signal starts a new episode only after this many trading days (about a month) without one.</summary>
	private const int DaysBetweenEpisodes = 21;

	private readonly SentimentSeries _sentiment;
	private          decimal?        _value;
	private          int?            _lastSignalIndex;

	public readonly decimal  BuyBelow;
	public readonly decimal? SellAbove;

	/// <summary>
	/// Switches what BuyBelow means. False: a level of the index, in percent. True: buy while the index is in the lowest
	/// BuyBelow percent of its values of the past year.
	/// </summary>
	public readonly bool BuyBelowPastYear;

	private bool _isBuySignal;

	/// <summary>Separate spells of the index being below BuyBelow during the last run. Several days close together count once.</summary>
	public int BuyEpisodes { get; private set; }


	public HulbertNasdaqSentimentStrategy(string ticker, SentimentSeries sentiment, decimal buyBelow, decimal? sellAbove = null, decimal amountEachMonth = 0,
		bool buyBelowPastYear = false)
		: base(
			ticker,
			"Hulbert Nasdaq sentiment",
			$"Buy when the previous day's HNNSI is {(buyBelowPastYear ? $"in the lowest {buyBelow}% of the past year" : $"below {buyBelow}%")}, " +
			(sellAbove == null ? "never sell." : $"sell when it's above {sellAbove}%."),
			$"Buy below = {BuyLevelText(buyBelow, buyBelowPastYear)}, Sell above = {(sellAbove == null ? "never" : $"{sellAbove}%")}",
			amountEachMonth)
	{
		if (!buyBelowPastYear && sellAbove <= buyBelow)
			throw new ArgumentException("The sell level must be above the buy level.", nameof(sellAbove));

		_sentiment        = sentiment;
		BuyBelow          = buyBelow;
		SellAbove         = sellAbove;
		BuyBelowPastYear  = buyBelowPastYear;
		HoldingPeriodDays = 0; // the signals alone decide when to sell
	}

	public override bool BuysOnFirstDay => false;

	public override IReadOnlyList<(string Name, string Value)> Parameters =>
		[("Buy below", BuyLevelText(BuyBelow, BuyBelowPastYear)), ("Sell above", SellAbove == null ? "never" : $"{SellAbove}%")];

	private static string BuyLevelText(decimal buyBelow, bool pastYear) => pastYear ? $"lowest {buyBelow}% of year" : $"{buyBelow}%";

	// Levels of the index are negative and shares of the past year positive, so they don't collide on the heatmap
	public override (decimal x, decimal y) GetHeatmapKey() => (BuyBelow, SellAbove ?? NeverSellHeatmapKey);

	public override (string x, string y) HeatmapAxisLabels => ("Buy below, % (negative: index level, positive: lowest % of past year)", $"Sell above, % ({NeverSellHeatmapKey} = never)");

	protected override void OnRunStarting()
	{
		BuyEpisodes      = 0;
		_lastSignalIndex = null;
	}


	protected override bool CalcDailyParametersAndDecideIfCanBuyOrSell(int currentIndex)
	{
		_value = _sentiment.ValueBefore(DataPoints[currentIndex].Date);

		_isBuySignal = BuyBelowPastYear
			? _sentiment.PercentOfPastYearBelow(DataPoints[currentIndex].Date) < BuyBelow
			: _value < BuyBelow;

		if (_isBuySignal)
		{
			if (_lastSignalIndex == null || currentIndex - _lastSignalIndex > DaysBetweenEpisodes)
				BuyEpisodes++;

			_lastSignalIndex = currentIndex;
		}

		return _value != null;
	}

	protected override bool ShouldEnter() => _isBuySignal;

	protected override bool ShouldExit() => _value > SellAbove;

	public override IEnumerable<StrategyBase> GenerateStrategies(string ticker) => ParameterGrid(ticker, _sentiment, AmountEachMonth);

	// Buy below -70..-16 step 1 or in the lowest 1..30% of the past year, sell above 65..94 step 1 or never
	public static IEnumerable<StrategyBase> ParameterGrid(string ticker, SentimentSeries sentiment, decimal amountEachMonth = 0)
	{
		// HNNSI percentiles: 6,724 daily readings, 2000-04-10 - 2026-12-28
		//
		// Extreme | Top (at or above) | Bottom (at or below)
		// --------+-------------------+---------------------
		//   20%   |       65.7%       |       -16.7%
		//   10%   |       75.0%       |       -40.0%
		//    5%   |       81.3%       |       -53.9%
		//    1%   |       93.8%       |       -69.2%
		
		// First the levels of the index, then the alternative: the lowest X% of the past year
		var buyLevels = Enumerable.Range(-70, 55).Select(x => (buyBelow: x, pastYear: false))
			.Concat(Enumerable.Range(1, 30).Select(x => (buyBelow: x, pastYear: true)));

		foreach (var (buyBelow, pastYear) in buyLevels)
		{
			yield return new HulbertNasdaqSentimentStrategy(ticker, sentiment, buyBelow, null, amountEachMonth, pastYear);

			for (int sellAbove = 65; sellAbove <= 94; sellAbove += 1)
			{
				yield return new HulbertNasdaqSentimentStrategy(ticker, sentiment, buyBelow, sellAbove, amountEachMonth, pastYear);
			}
		}
	}

	public static WalkForwardSetup WalkForwardSetup(SentimentSeries sentiment) => new(
		StrategyName:       "Hulbert sentiment",
		GenerateStrategies: (ticker, amountEachMonth) => ParameterGrid(ticker, sentiment, amountEachMonth),
		InSampleFilter:     r => ((HulbertNasdaqSentimentStrategy)r.Strategy).BuyEpisodes >= MinBuyEpisodes,
		OutOfSampleFilter:  r => r.FinalProfitRatio > 1,
		IsLastBetter:       x => x.last.FinalInvestment > x.best.FinalInvestment);
}
