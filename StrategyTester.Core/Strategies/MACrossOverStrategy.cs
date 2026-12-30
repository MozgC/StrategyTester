namespace StrategyTester
{
	public class MACrossOverStrategy : StrategyBase
	{
		public  readonly int EmaDays;
		public  readonly int MaDays;
		
		private readonly bool     _allowSellingAtLoss;
		private          decimal? _currentMA;
		private          decimal? _maPrev;
		private          decimal? _currentEMA;
		private          decimal? _emaPrev;
		private          decimal  _price;

		public override IReadOnlyList<(string Name, string Value)> Parameters => [("EMA days", $"{EmaDays}"), ("MA days", $"{MaDays}")];

		public MACrossOverStrategy(string ticker, int emaDays, int maDays, bool allowSellingAtLoss = true, decimal amountEachMonth = 0) 
			: base(
				ticker, 
				"Simple MA & EMA crossover strategy", 
				$"If {emaDays} days EMA crosses over below {maDays} days MA - we sell. If {emaDays} days EMA crosses over above {maDays} days MA- we buy.",
				$"EMA Days = {emaDays}, MA Days = {maDays}",
				amountEachMonth)
		{
			EmaDays = emaDays;
			MaDays  = maDays;
			_allowSellingAtLoss = allowSellingAtLoss;
		}
		
		public override (decimal x, decimal y) GetHeatmapKey()
		{
			return (MaDays, EmaDays);
		}

		public override (string x, string y) HeatmapAxisLabels => ("MA Days", "EMA Days");

		protected override bool CalcDailyParametersAndDecideIfCanBuyOrSell(int currentIndex)
		{
			var dp = DataPoints[currentIndex];
			_price = dp.ClosingPrice;

			_currentMA  = IndicatorFunctions.MovingAverage(Ticker, DataPoints, MaDays, currentIndex);
			_maPrev     = IndicatorFunctions.MovingAverage(Ticker, DataPoints, MaDays, currentIndex - 1);
			_currentEMA = IndicatorFunctions.ExponentialMovingAverage(Ticker, DataPoints, EmaDays, currentIndex);
			_emaPrev    = IndicatorFunctions.ExponentialMovingAverage(Ticker, DataPoints, EmaDays, currentIndex - 1);

			if (_currentMA == null || _currentEMA == null)
				return false;

			return true;
		}

		protected override bool ShouldEnter()
		{
			return _emaPrev < _maPrev && _currentEMA > _currentMA;
		}
		
		protected override bool ShouldExit()
		{
			if (!_allowSellingAtLoss && LastBuy != null && _price < LastBuy.ClosingPrice)
				return false;
				
			return _emaPrev > _maPrev && _currentEMA < _currentMA;
		}

		public override IEnumerable<StrategyBase> GenerateStrategies(string ticker) => ParameterGrid(ticker, AmountEachMonth);

		// MA 20..199 days, EMA 7..(MA+1)/2 days, 30 days holding period
		public static IEnumerable<StrategyBase> ParameterGrid(string ticker, decimal amountEachMonth = 0)
		{
			int minMA   = 20;
			int maCount = 180;

			for (int maDays = minMA; maDays < minMA + maCount; maDays++)
			{
				for (int emaDays = 7; emaDays <= (maDays + 1) / 2; emaDays += 1)
				{
					yield return new MACrossOverStrategy(ticker, emaDays, maDays, allowSellingAtLoss: true, amountEachMonth) { HoldingPeriodDays = 30 };
				}
			}
		}

		public static WalkForwardSetup WalkForwardSetup => new(
			StrategyName:       "MA & EMA crossover",
			GenerateStrategies: ParameterGrid,
			InSampleFilter:     r => r.TotalTradeCount >= 20,
			OutOfSampleFilter:  r => r.TotalTradeCount >= 6,
			IsLastBetter:       x => x.last.FinalProfitRatio > x.best.FinalProfitRatio);
	}
}
