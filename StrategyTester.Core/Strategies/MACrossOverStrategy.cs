namespace StrategyTester
{
	public class MACrossOverStrategy : StrategyBase
	{
		public  readonly int EmaDays;
		public  readonly int MaDays;
		
		private readonly bool     _allowSellingAtLoss;
		private          decimal[] _ma  = [];
		private          decimal[] _ema = [];
		private          int       _index;
		private          decimal   _price;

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

		protected override void OnRunStarting()
		{
			// Looked up once per run: a cache lookup on every day is too slow for a grid of thousands of strategies
			_ma  = IndicatorFunctions.MovingAverageSeries(DataPoints, MaDays);
			_ema = IndicatorFunctions.ExponentialMovingAverageSeries(DataPoints, EmaDays);
		}

		protected override bool CalcDailyParametersAndDecideIfCanBuyOrSell(int currentIndex)
		{
			_index = currentIndex;
			_price = DataPoints[currentIndex].ClosingPrice;

			return currentIndex >= Math.Max(MaDays, EmaDays) - 1;
		}

		// Yesterday's averages exist only from the second day that today's ones do
		private bool HasPreviousDay => _index >= Math.Max(MaDays, EmaDays);

		protected override bool ShouldEnter()
		{
			return HasPreviousDay && _ema[_index - 1] < _ma[_index - 1] && _ema[_index] > _ma[_index];
		}
		
		protected override bool ShouldExit()
		{
			if (!_allowSellingAtLoss && LastBuy != null && _price < LastBuy.ClosingPrice)
				return false;
				
			return HasPreviousDay && _ema[_index - 1] > _ma[_index - 1] && _ema[_index] < _ma[_index];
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
