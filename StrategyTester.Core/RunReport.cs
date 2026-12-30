namespace StrategyTester
{
	public class RunReport
	{
		public RunReport() { }

		public RunReport(
			StrategyBase           strategy,
			string                 strategyName,
			string                 strategyDescriptionAndParameters,
			DateTime               startDate,
			DateTime               endDate,
			decimal                initialInvestment,
			decimal                initialCash,
			decimal                initialShares,
			decimal                finalInvestment,
			decimal                finalCash,
			decimal                finalShares,
			decimal                finalProfitRatio,
			StockPrice             lastBuy,
			int                    totalTradeCount,
			decimal                avgTradeCountPerYear,
			decimal                maxDrawdownPercent,
			decimal                returnToDrawdownRatio,
			decimal                profitFactor,
			string                 debug)
		{
			Strategy                         = strategy;
			StrategyName                     = strategyName;
			StrategyDescriptionAndParameters = strategyDescriptionAndParameters;
			StartDate                        = startDate;
			EndDate                          = endDate;
			InitialInvestment                = initialInvestment;
			InitialCash                      = initialCash;
			InitialShares                    = initialShares;
			FinalInvestment                  = finalInvestment;
			FinalCash                        = finalCash;
			FinalShares                      = finalShares;
			FinalProfitRatio                 = finalProfitRatio;
			LastBuy                          = lastBuy;
			TotalTradeCount                  = totalTradeCount;
			AvgTradeCountPerYear             = avgTradeCountPerYear;
			MaxDrawdownPercent               = maxDrawdownPercent;
			ReturnToDrawdownRatio            = returnToDrawdownRatio;
			ProfitFactor                     = profitFactor;
			Debug                            = debug;
		}

		public StrategyBase Strategy;
		public string     StrategyName;
		public string     StrategyDescriptionAndParameters;
		public DateTime   StartDate;
		public DateTime   EndDate;

		// Time-weighted: if $1 grew to $1.1, it will be 1.1. Deposits don't count as gains.
		public decimal    FinalProfitRatio;
						  
		public decimal    InitialInvestment;
		public decimal    InitialCash;
		public decimal    InitialShares;
		
		public decimal    FinalInvestment; // Either cash or shares value at end
		public decimal    FinalCash;
		public decimal    FinalShares;

		// Purchase cost of the shares held at start/end (sum of shares bought * buy price), carried between walk-forward runs for P&L
		public decimal    InitialCostBasis;
		public decimal    FinalCostBasis;
		public StockPrice LastBuy;

		/// <summary>Monthly deposits received during this run.</summary>
		public IReadOnlyList<(DateTime Date, decimal Amount)> Deposits = [];

		public bool    IsContinuation;
		public object? InitialState;
		public object? FinalState;

		/// <summary>Account value (cash + shares) at the end of every day of the run.</summary>
		public IReadOnlyList<(DateTime Date, decimal Value)> DailyValues = [];

		// What the run was given: the prices (the run starts at StartIndex, earlier ones are warm-up history) and the interest rate
		public IList<StockPrice> DataPoints = [];
		public int               StartIndex;
		public decimal           AnnualInterestRate;

		public decimal TotalDeposited => Deposits.Sum(x => x.Amount);

		/// <summary>Starting value plus deposits: what was put into the account.</summary>
		public decimal TotalInvested => InitialInvestment + TotalDeposited;

		/// <summary>Money-weighted annual return in percent (XIRR); null if it can't be calculated.</summary>
		public decimal? Xirr => Helpers.GetXirrPercent(StartDate, InitialInvestment, Deposits, EndDate, FinalInvestment);

		public int        TotalTradeCount;
		public decimal    AvgTradeCountPerYear;
		public decimal    MaxDrawdownPercent;

		/*
		One of the most important indicators. Calculated as average annualized return divided by max drawdown.
		One way to think about this ratio is "it takes Y risk to make X". In this case, Y is the drawdown, and X is the profit return.
		Obviously, high values of this ratio are better. I generally look for return/drawdown ratios above 2.0, although I will	accept lower values in special circumstances.
		In my experience, I find that ratios above 2.0 will usually produce acceptable results in the real world of trading live.
		*/
		public decimal    ReturnToDrawdownRatio;

		// Gross profits divided by gross losses
		public decimal    ProfitFactor;
		public string     Debug;

		public (decimal x, decimal y) HeatmapKey;
		public decimal                HeatmapValue;

		public void SetHeatmapKeyAndValue((decimal x, decimal y) heatmapKey, decimal heatmapValue)
		{
			HeatmapKey   = heatmapKey;
			HeatmapValue = heatmapValue;
		}
	}
}
