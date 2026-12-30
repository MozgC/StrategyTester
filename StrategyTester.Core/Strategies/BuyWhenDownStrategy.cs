namespace StrategyTester
{
	/// <summary>
	/// Starts in cash and never sells. Buys in parts as the price falls from its peak (highest close).
	/// The current level is how many whole PctDownFromPeakToBuy steps the price is below the peak *now*, and it allows us to have
	/// that many times PctDownFromPeakToBuy / PctDownToInvestAllCash of the money invested (everything at PctDownToInvestAllCash down).
	/// "The money" is the cash we had at the peak plus the deposits and interest received since. We buy the gap between what's allowed and what
	/// we already invested since the peak, so levels and deposits we missed are caught up, and we never go above the current level.
	/// A buy also requires the price to have stabilized: no lower close than the previous day for DaysOfNonGoingDownToBuy days in a row.
	/// A new peak starts over. Walk-forward carries the peak and the amounts over to the next window.
	/// A run that doesn't continue an earlier one takes its first peak from the PeakLookbackMonths of history before it,
	/// if there is any, so it can buy right away when the price is already down.
	/// </summary>
	public class BuyWhenDownStrategy : StrategyBase
	{
		public readonly int PctDownFromPeakToBuy;
		public readonly int DaysOfNonGoingDownToBuy;
		public readonly int PctDownToInvestAllCash;

		/// <summary>Same length as the default in-sample period.</summary>
		public const int PeakLookbackMonths = 48;

		private sealed record State(decimal PricePeak, decimal CashAtPeak, decimal DepositsSincePeak, decimal InvestedSincePeak);

		private decimal _pricePeak;
		private decimal _cashAtPeak;
		private decimal _depositsSincePeak;
		private decimal _investedSincePeak;
		private int     _nonDownDays;
		private decimal _amountToBuy;

		public BuyWhenDownStrategy(string ticker, int pctDownFromPeakToBuy, int daysOfNonGoingDownToBuy, int pctDownToInvestAllCash = 35, decimal amountEachMonth = 0)
			: base(
				ticker,
				"Buy in parts when the price is down from its peak and has stabilized",
				ValidateAndDescribe(pctDownFromPeakToBuy, daysOfNonGoingDownToBuy, pctDownToInvestAllCash),
				$"Down % to buy = {pctDownFromPeakToBuy}, Non-down days = {daysOfNonGoingDownToBuy}, Down % to invest all = {pctDownToInvestAllCash}",
				amountEachMonth)
		{
			PctDownFromPeakToBuy    = pctDownFromPeakToBuy;
			DaysOfNonGoingDownToBuy = daysOfNonGoingDownToBuy;
			PctDownToInvestAllCash  = pctDownToInvestAllCash;
		}

		// Runs inside the base constructor call, i.e. before the constructor body, so arguments are validated before they're used
		private static string ValidateAndDescribe(int pctDownFromPeakToBuy, int daysOfNonGoingDownToBuy, int pctDownToInvestAllCash)
		{
			if (pctDownFromPeakToBuy    <= 0) throw new ArgumentOutOfRangeException(nameof(pctDownFromPeakToBuy));
			if (daysOfNonGoingDownToBuy <  0) throw new ArgumentOutOfRangeException(nameof(daysOfNonGoingDownToBuy));
			if (pctDownToInvestAllCash  <= 0) throw new ArgumentOutOfRangeException(nameof(pctDownToInvestAllCash));

			return $"For every {pctDownFromPeakToBuy}% down from the peak, after the price hasn't gone down for {daysOfNonGoingDownToBuy} days in a row, " +
			       $"have at most {(decimal)pctDownFromPeakToBuy / pctDownToInvestAllCash:P} of the money (cash at the peak plus later deposits) invested per level; " +
			       $"all of it at {pctDownToInvestAllCash}% down. Never sells.";
		}

		public override bool BuysOnFirstDay => false;

		public override IReadOnlyList<(string Name, string Value)> Parameters =>
		[
			("Down to buy",   $"{PctDownFromPeakToBuy}%"),
			("Non-down days", $"{DaysOfNonGoingDownToBuy}"),
			("All in at",     $"{PctDownToInvestAllCash}% down"),
		];

		public override (decimal x, decimal y) GetHeatmapKey()
		{
			return (PctDownFromPeakToBuy, DaysOfNonGoingDownToBuy);
		}

		public override (string x, string y) HeatmapAxisLabels => ("Down % from peak to buy", "Non-down days before buying");

		protected override void OnRunStarting()
		{
			_pricePeak         = 0;
			_cashAtPeak        = 0;
			_depositsSincePeak = 0;
			_investedSincePeak = 0;
			_nonDownDays       = 0;
			_amountToBuy       = 0;

			ReadHistory();
		}

		// What we'd know on the first day from the earlier prices: the peak so far and for how long the price hasn't gone down.
		// If the run continues an earlier one, RestoreState replaces the peak with that run's.
		private void ReadHistory()
		{
			if (StartIndex == 0)
				return;

			DateTime from = DataPoints[StartIndex].Date.AddMonths(-PeakLookbackMonths);

			for (int i = StartIndex - 1; i >= 0 && DataPoints[i].Date >= from; i--)
				_pricePeak = Math.Max(_pricePeak, DataPoints[i].ClosingPrice);

			for (int i = StartIndex - 1; i > 0 && DataPoints[i].ClosingPrice >= DataPoints[i - 1].ClosingPrice; i--)
				_nonDownDays++;

			// Nothing has been invested since that peak, and we have the starting cash
			_cashAtPeak = Cash;
		}

		public override object CaptureState() => new State(_pricePeak, _cashAtPeak, _depositsSincePeak, _investedSincePeak);

		protected override void RestoreState(object state) =>
			(_pricePeak, _cashAtPeak, _depositsSincePeak, _investedSincePeak) = (State)state;

		protected override bool CalcDailyParametersAndDecideIfCanBuyOrSell(int currentIndex)
		{
			decimal price = DataPoints[currentIndex].ClosingPrice;

			_nonDownDays = currentIndex > 0 && price >= DataPoints[currentIndex - 1].ClosingPrice
				? _nonDownDays + 1
				: 0;

			_amountToBuy = 0;

			if (price > _pricePeak)
			{
				// New peak: start over with the cash we have now (today's deposit included)
				_pricePeak         = price;
				_cashAtPeak        = Cash;
				_depositsSincePeak = 0;
				_investedSincePeak = 0;
				return true;
			}

			_depositsSincePeak += DepositedToday + InterestToday; // interest is money to invest, like a deposit

			if (_nonDownDays < DaysOfNonGoingDownToBuy)
				return true;

			decimal downPercent = (_pricePeak - price) / _pricePeak * 100;
			decimal money       = _cashAtPeak + _depositsSincePeak;

			decimal allowed = downPercent >= PctDownToInvestAllCash
				? money
				: (int)(downPercent / PctDownFromPeakToBuy) * PctDownFromPeakToBuy * money / PctDownToInvestAllCash;

			// Ignore rounding leftovers smaller than a cent
			if (allowed - _investedSincePeak >= 0.01m)
				_amountToBuy = allowed - _investedSincePeak;

			return true;
		}

		protected override bool ShouldEnter() => _amountToBuy > 0;

		protected override bool ShouldExit() => false;

		protected override decimal GetAmountToBuy() => _amountToBuy;

		protected override void OnBought(StockPrice dp, decimal amount)
		{
			_investedSincePeak += amount;
			_amountToBuy        = 0;
		}

		public override IEnumerable<StrategyBase> GenerateStrategies(string ticker) => ParameterGrid(ticker, AmountEachMonth);

		// Down % to buy 3..17, non-down days 0..10, invest all cash at 35% down
		public static IEnumerable<StrategyBase> ParameterGrid(string ticker, decimal amountEachMonth = 0)
		{
			const int pctDownToInvestAllCash = 35;

			for (int pctDown = 3; pctDown <= 17; pctDown++)
			{
				for (int days = 0; days <= 10; days++)
				{
					yield return new BuyWhenDownStrategy(ticker, pctDown, days, pctDownToInvestAllCash, amountEachMonth);
				}
			}
		}

		// Few trades per window and never sells, so no trade-count filters; optimize for return relative to drawdown,
		// since FinalProfitRatio would favour parameters that rarely buy in a rising market.
		// Equal return/drawdown (e.g. several runs with no drawdown, which all get the 9999 sentinel) -> higher profit wins.
		public static WalkForwardSetup WalkForwardSetup => new(
			StrategyName:       "Buy when down",
			GenerateStrategies: ParameterGrid,
			InSampleFilter:     _ => true,
			OutOfSampleFilter:  r => r.FinalProfitRatio > 1,
			IsLastBetter:       x => x.last.ReturnToDrawdownRatio != x.best.ReturnToDrawdownRatio
				? x.last.ReturnToDrawdownRatio > x.best.ReturnToDrawdownRatio
				: x.last.FinalProfitRatio      > x.best.FinalProfitRatio);
	}
}
