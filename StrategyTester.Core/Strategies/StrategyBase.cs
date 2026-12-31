namespace StrategyTester
{
	public abstract class StrategyBase
	{
		public    string      Name;
		public    string      Description;
		public    string      ParametersDescription;

		public    string      Ticker;
		public    decimal     InitialCash       = 1000;
		public    decimal     InitialInvestment = 1000;

		public    decimal     FinalInvestment;

		/// <summary>Cash added on the first business day (first data point) of every month. The starting month gets none.</summary>
		public    decimal     AmountEachMonth { get; }

		// Minimum number of days between the last buy and a sell (a sell is never on the day of a buy, even with 0). Does not restrict buying.
		public    int         HoldingPeriodDays = 30;

		public    int         TotalTradeCount;
		public    decimal     MaxDrawdownPercent;

		public    string      Debug = "";

		// A strategy may hold cash and shares at the same time; the investment value is Cash + Shares * price.
		protected decimal     Cash;
		protected decimal     Shares;
		protected StockPrice? LastBuy;

		// Purchase cost of the shares currently held (sum of shares bought * buy price). Used for per-trade P&L.
		protected decimal     CostBasis;

		/// <summary>True on the first data point of a month (for a new account: never in the starting month).</summary>
		protected bool        IsMonthStart;

		/// <summary>Cash deposited today; it's already included in Cash.</summary>
		protected decimal     DepositedToday;

		/// <summary>Interest earned on the cash since the previous day; it's already included in Cash.</summary>
		protected decimal     InterestToday;

		/// <summary>Index of the first day of the run in DataPoints. Earlier points are history, for indicator warm-up only.</summary>
		protected int         StartIndex;

		private List<(DateTime Date, decimal Amount)> _deposits = new();

		// Time-weighted return: growth of the segments closed by earlier deposits, and the value the current segment started with
		private decimal _growth;
		private decimal _segmentStartValue;

		// Peak investment value (Cash + Shares * price), used for drawdown. Scaled up on deposits, so they don't count as gains.
		public    decimal     Peak;
		public    decimal     GrossProfit;
		public    decimal     GrossLoss;

		public IList<StockPrice> DataPoints;

		private Func<bool>? _overrideEntryLogic;
		private Func<bool>? _overrideExitLogic;

		public void OverrideEntryLogic(Func<bool>? logic)
		{
			_overrideEntryLogic = logic;
		}

		public void OverrideExitLogic(Func<bool>? logic)
		{
			_overrideExitLogic = logic;
		}

		/// <summary>The parameters that tell this instance apart from the others in its grid, for showing in tables.</summary>
		public virtual IReadOnlyList<(string Name, string Value)> Parameters =>
			string.IsNullOrEmpty(ParametersDescription) ? [] : [("Parameters", ParametersDescription)];

		public virtual (decimal x, decimal y) GetHeatmapKey()
		{
			return (0, 0);
		}

		public virtual Func<RunReport, decimal> GetHeatmapValue()
		{
			return r => r.FinalProfitRatio;
		}

		// Heatmap labels: what the two GetHeatmapKey() parameters are, and what GetHeatmapValue() measures
		public virtual (string x, string y) HeatmapAxisLabels => ("X", "Y");
		public virtual string               HeatmapValueLabel => "Profit ratio";

		/// <summary>
		/// Whether Run(buyOnFirstDay: true) invests all cash on the first day.
		/// Strategies that decide all entries themselves override this with false, and callers like WalkForwardTester then
		/// leave the money in cash until the strategy says to buy.
		/// </summary>
		public virtual bool BuysOnFirstDay => true;

		protected StrategyBase(string ticker, string name, string description, string parametersDescription, decimal amountEachMonth = 0)
		{
			ArgumentOutOfRangeException.ThrowIfNegative(amountEachMonth);

			AmountEachMonth          = amountEachMonth;
			Ticker                   = ticker;
			Name                     = name;
			Description              = description;
			ParametersDescription    = parametersDescription;
		}

		// Optionally in the derived class, propose how to generate multiple strategies with different parameters
		public virtual IEnumerable<StrategyBase> GenerateStrategies(string ticker)
		{
			return [];
		}

		private void Initialize(IList<StockPrice> dataPoints, bool buyOnFirstDay, decimal initialInvestment, decimal initialCash, decimal initialShares, StockPrice? lastBuy, decimal? initialCostBasis)
		{
			DataPoints        = dataPoints;
			InitialCash       = initialCash;
			InitialInvestment = initialInvestment;
			Shares            = initialShares;
			LastBuy           = lastBuy;
			CostBasis         = initialCostBasis ?? initialShares * (lastBuy ?? dataPoints[StartIndex]).ClosingPrice;

			Cash               = InitialCash;
			Peak               = InitialInvestment;
			Debug              = "";
			TotalTradeCount    = 0;
			MaxDrawdownPercent = 0;
			GrossProfit        = 0;
			GrossLoss          = 0;
			IsMonthStart       = false;
			DepositedToday     = 0;
			InterestToday      = 0;
			_deposits          = new();
			_growth            = 1;
			_segmentStartValue = InitialInvestment;

			OnRunStarting();

			if (Cash > 0 && buyOnFirstDay && BuysOnFirstDay)
			{
				Debug = StrategyHelpers.GetBuyingSharesAtForString(DataPoints[StartIndex], Cash);
				AddShares(DataPoints[StartIndex], Cash); // not counted as a trade
			}
		}

		/// <summary>Called at the start of every Run, before the first day. Reset per-run state here.</summary>
		protected virtual void OnRunStarting() { }

		/// <summary>State that must survive into the run that continues this one (walk-forward); null if there is none.</summary>
		public virtual object? CaptureState() => null;

		/// <summary>Restores what CaptureState() returned. Called after OnRunStarting().</summary>
		protected virtual void RestoreState(object state) { }

		/// <summary>Called after every buy (including the first-day buy).</summary>
		protected virtual void OnBought(StockPrice dp, decimal amount) { }

		/// <summary>How much cash to invest when ShouldEnter (or the entry override) says to buy. Capped at Cash; 0 means don't buy.</summary>
		protected virtual decimal GetAmountToBuy() => Cash;

		protected abstract bool CalcDailyParametersAndDecideIfCanBuyOrSell(int currentIndex);

		public RunReport Run(
			IList<StockPrice> dataPoints,
			bool              buyOnFirstDay,
			decimal           initialInvestment = 1000, // cash + shares value at start
			decimal           initialCash       = 1000,
			decimal           initialShares     = 0,
			StockPrice?       lastBuy           = null,
			decimal?          initialCostBasis  = null, // default: initialShares bought at lastBuy's price (or the first price)
			bool              isContinuation    = false, // the same account as a previous run, so the first data point gets the monthly deposit
			object?           initialState      = null,
			int               startIndex        = 0, // days before it are only history for indicators; the run starts here
			decimal           annualInterestRate = 0) // percent a year earned on cash, 5 = 5%
		{
			ArgumentOutOfRangeException.ThrowIfNegative(initialInvestment);
			ArgumentOutOfRangeException.ThrowIfNegative(initialCash);

			ArgumentOutOfRangeException.ThrowIfNegative(annualInterestRate);
			ArgumentOutOfRangeException.ThrowIfNegative(startIndex);
			ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(startIndex, dataPoints.Count);

			StartIndex = startIndex;

			Initialize(dataPoints, buyOnFirstDay, initialInvestment, initialCash, initialShares, lastBuy, initialCostBasis);

			if (initialState != null)
				RestoreState(initialState);

			decimal initialCostBasisUsed = CostBasis;

			var dailyValues = new List<(DateTime Date, decimal Value)>(DataPoints.Count - StartIndex);

			for (int i = StartIndex; i < DataPoints.Count; i++)
			{
				var dp = DataPoints[i];

				// A continued account also earns interest for the days since the previous run's last day
				InterestToday = i > StartIndex || (isContinuation && i > 0)
					? CalcInterest(Cash, annualInterestRate, DataPoints[i - 1].Date, dp.Date)
					: 0;
				Cash += InterestToday;

				decimal currentInvestment = Cash + Shares * dp.ClosingPrice;

				if (currentInvestment > Peak)
					Peak = currentInvestment;

				// Decimal division is slow, so first rule out (by multiplying) the days that can't be a new maximum.
				// The small margin makes sure that rounding never rules out a day the division would count.
				if (Peak > 0 && (Peak - currentInvestment) * 100 > (MaxDrawdownPercent - 0.000000001m) * Peak)
				{
					decimal currentDrawdownFromPeak = (Peak - currentInvestment) / Peak * 100;

					if (currentDrawdownFromPeak > MaxDrawdownPercent)
						MaxDrawdownPercent = currentDrawdownFromPeak;
				}

				// Deposits arrive before the strategy makes today's decision
				IsMonthStart   = i == StartIndex ? isContinuation : !IsSameMonth(DataPoints[i - 1].Date, dp.Date);
				DepositedToday = IsMonthStart ? AmountEachMonth : 0;

				if (DepositedToday > 0)
					Deposit(dp.Date, currentInvestment);

				Trade(i, dp);

				dailyValues.Add((dp.Date, Cash + Shares * dp.ClosingPrice));
			}

			var lastPrice = DataPoints.Last().ClosingPrice;

			FinalInvestment = Cash + Shares * lastPrice;

			// Time-weighted: what 1 unit of money became, regardless of how much was deposited and when
			decimal profitRatio = _segmentStartValue > 0 ? _growth * FinalInvestment / _segmentStartValue : 1;

			DateTime startDate = DataPoints[StartIndex].Date;
			DateTime endDate   = DataPoints.Last().Date;

			var avgPercent = Helpers.GetAvgPercentPerYear(1, profitRatio, (endDate - startDate).TotalDays / 365);
			Debug += $"Avg year %: {avgPercent:N}";

			decimal profitFactor = GrossLoss == 0 ? 9999m : GrossProfit / GrossLoss;

			// Only the return above the interest rate counts, so just sitting in cash scores 0
			double excessPercent = avgPercent - (double)annualInterestRate;
			double noExcess      = annualInterestRate > 0 ? 0.0001 : 0; // rounding noise of compounding day by day

			var returnToDrawdownRatio = MaxDrawdownPercent <= 0.0001m  // treat near-zero as zero
				? excessPercent > noExcess
					? 9999m
					: 0m
				: (decimal) Math.Min(excessPercent, 1e20) / MaxDrawdownPercent; // very short runs annualize to huge numbers

			decimal years = (decimal) (endDate - startDate).TotalDays / 365;

			var runReport = new RunReport(
				this,
				Name,
				Description,
				startDate,
				endDate,
				initialInvestment,
				initialCash,
				initialShares,
				FinalInvestment,
				Cash,
				Shares,
				profitRatio,
				LastBuy,
				TotalTradeCount,
				years > 0 ? TotalTradeCount / years : 0,
				MaxDrawdownPercent,
				returnToDrawdownRatio,
				profitFactor,
				Debug);

			runReport.InitialCostBasis = initialCostBasisUsed;
			runReport.FinalCostBasis   = CostBasis;
			runReport.Deposits         = _deposits;
			runReport.IsContinuation   = isContinuation;
			runReport.InitialState     = initialState;
			runReport.FinalState       = CaptureState();
			runReport.DailyValues      = dailyValues;
			runReport.DataPoints       = DataPoints;
			runReport.StartIndex       = StartIndex;
			runReport.AnnualInterestRate = annualInterestRate;

			runReport.SetHeatmapKeyAndValue(GetHeatmapKey(), GetHeatmapValue()(runReport));

			return runReport;
		}

		private void Trade(int currentIndex, StockPrice dp)
		{
			if (!CalcDailyParametersAndDecideIfCanBuyOrSell(currentIndex))
				return;

			if (Cash > 0 && EffectiveShouldEnter())
			{
				decimal amount = Math.Min(GetAmountToBuy(), Cash);

				if (amount > 0)
				{
					Buy(dp, amount);
					return;
				}
			}

			if (Shares > 0 && !BoughtToday(dp) && !IsInHoldingPeriod(dp) && EffectiveShouldExit())
				Sell(dp);
		}

		// Effective annual rate, compounded over calendar days
		private static decimal CalcInterest(decimal cash, decimal annualInterestRate, DateTime from, DateTime to) =>
			annualInterestRate == 0 || cash == 0
				? 0
				: cash * ((decimal)Math.Pow(1 + (double)annualInterestRate / 100, (to - from).TotalDays / 365) - 1);

		private static bool IsSameMonth(DateTime a, DateTime b) => a.Year == b.Year && a.Month == b.Month;

		private void Deposit(DateTime date, decimal valueBefore)
		{
			decimal valueAfter = valueBefore + DepositedToday;

			if (_segmentStartValue > 0)
				_growth *= valueBefore / _segmentStartValue;

			_segmentStartValue = valueAfter;
			Peak               = valueBefore > 0 ? Peak * valueAfter / valueBefore : valueAfter;
			Cash              += DepositedToday;

			_deposits.Add((date, DepositedToday));
		}

		// Never buy and sell on the same day (e.g. the first-day buy followed by an exit signal on day 0)
		private bool BoughtToday(StockPrice dp) => LastBuy != null && LastBuy.Date.Date == dp.Date.Date;

		private bool IsInHoldingPeriod(StockPrice dp) =>
			HoldingPeriodDays > 0 && LastBuy != null && dp.Date.Date - LastBuy.Date.Date < TimeSpan.FromDays(HoldingPeriodDays);

		protected void Buy(StockPrice dp, decimal amount)
		{
			Debug += $"{dp.Date:d} Buying {amount / dp.ClosingPrice:N} shares at {dp.ClosingPrice:C} for  {amount:C}\n";

			AddShares(dp, amount);

			TotalTradeCount++;
		}

		private void AddShares(StockPrice dp, decimal amount)
		{
			decimal shares = amount / dp.ClosingPrice;

			Shares    += shares;
			CostBasis += shares * dp.ClosingPrice;
			Cash      -= amount;
			LastBuy    = dp;

			OnBought(dp, amount);
		}

		// Sells all shares
		protected void Sell(StockPrice dp)
		{
			decimal proceeds = Shares * dp.ClosingPrice;

			Debug += $"{dp.Date:d} Selling {Shares:N} shares at {dp.ClosingPrice:C} for  {proceeds:C}\n";

			decimal tradeProfitAndLoss = proceeds - CostBasis;

			if (tradeProfitAndLoss > 0)
				GrossProfit += tradeProfitAndLoss;
			else if (tradeProfitAndLoss < 0)
				GrossLoss -= tradeProfitAndLoss; // grossLoss increases by absolute loss

			Cash     += proceeds;
			Shares    = 0;
			CostBasis = 0;

			TotalTradeCount++;
		}

		// Small helper to centralize “effective” logic
		private bool EffectiveShouldEnter() => _overrideEntryLogic?.Invoke() ?? ShouldEnter();

		private bool EffectiveShouldExit() => _overrideExitLogic?.Invoke() ?? ShouldExit();

		protected abstract bool ShouldEnter();
		protected abstract bool ShouldExit();

		public StrategyBase ShallowClone()
		{
			return FastCloner.FastCloner.ShallowClone(this);
		}
	}
}
