namespace StrategyTester;

/// <summary>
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

	private readonly SentimentSeries _sentiment;
	private          decimal?        _value;

	public readonly decimal  BuyBelow;
	public readonly decimal? SellAbove;

	public HulbertNasdaqSentimentStrategy(string ticker, SentimentSeries sentiment, decimal buyBelow, decimal? sellAbove = null, decimal amountEachMonth = 0)
		: base(
			ticker,
			"Hulbert Nasdaq sentiment",
			sellAbove == null
				? $"Buy when the previous day's HNNSI is below {buyBelow}%, never sell."
				: $"Buy when the previous day's HNNSI is below {buyBelow}%, sell when it's above {sellAbove}%.",
			$"Buy below = {buyBelow}%, Sell above = {(sellAbove == null ? "never" : $"{sellAbove}%")}",
			amountEachMonth)
	{
		if (sellAbove <= buyBelow)
			throw new ArgumentException("The sell level must be above the buy level.", nameof(sellAbove));

		_sentiment        = sentiment;
		BuyBelow          = buyBelow;
		SellAbove         = sellAbove;
		HoldingPeriodDays = 0; // the signals alone decide when to sell
	}

	public override bool BuysOnFirstDay => false;

	public override (decimal x, decimal y) GetHeatmapKey() => (BuyBelow, SellAbove ?? NeverSellHeatmapKey);

	public override (string x, string y) HeatmapAxisLabels => ("Buy below, %", $"Sell above, % ({NeverSellHeatmapKey} = never)");

	protected override bool CalcDailyParametersAndDecideIfCanBuyOrSell(int currentIndex)
	{
		_value = _sentiment.ValueBefore(DataPoints[currentIndex].Date);

		return _value != null;
	}

	protected override bool ShouldEnter() => _value < BuyBelow;

	protected override bool ShouldExit() => _value > SellAbove;

	public override IEnumerable<StrategyBase> GenerateStrategies(string ticker) => ParameterGrid(ticker, _sentiment, AmountEachMonth);

	// Buy below -70..20 step 5, sell above 30..90 step 5 or never
	public static IEnumerable<StrategyBase> ParameterGrid(string ticker, SentimentSeries sentiment, decimal amountEachMonth = 0)
	{
		for (int buyBelow = -70; buyBelow <= 20; buyBelow += 5)
		{
			yield return new HulbertNasdaqSentimentStrategy(ticker, sentiment, buyBelow, null, amountEachMonth);

			for (int sellAbove = 30; sellAbove <= 90; sellAbove += 5)
			{
				yield return new HulbertNasdaqSentimentStrategy(ticker, sentiment, buyBelow, sellAbove, amountEachMonth);
			}
		}
	}

	public static WalkForwardSetup WalkForwardSetup(SentimentSeries sentiment) => new(
		StrategyName:       "Hulbert sentiment",
		GenerateStrategies: (ticker, amountEachMonth) => ParameterGrid(ticker, sentiment, amountEachMonth),
		InSampleFilter:     _ => true,
		OutOfSampleFilter:  r => r.FinalProfitRatio > 1,
		IsLastBetter:       x => x.last.FinalInvestment > x.best.FinalInvestment);
}
