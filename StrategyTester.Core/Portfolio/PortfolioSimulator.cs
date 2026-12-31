namespace StrategyTester;

public class PortfolioAccount
{
	public decimal   Cash;
	public decimal[] Shares;
	public decimal[] CostBasis; // what the shares held now have cost
	public DateTime?[] LastBuy;

	public PortfolioAccount(int assets, decimal cash)
	{
		Cash      = cash;
		Shares    = new decimal[assets];
		CostBasis = new decimal[assets];
		LastBuy   = new DateTime?[assets];
	}

	public PortfolioAccount Clone() => new(Shares.Length, Cash)
	{
		Shares    = (decimal[])Shares.Clone(),
		CostBasis = (decimal[])CostBasis.Clone(),
		LastBuy   = (DateTime?[])LastBuy.Clone()
	};
}

public record PortfolioRun(
	PortfolioAccount                               Account,
	IReadOnlyList<(DateTime Date, decimal Value)>  DailyValues,
	IReadOnlyList<(DateTime Date, decimal Amount)> Deposits,
	int                                            Trades)
{
	public decimal FinalValue => DailyValues[^1].Value;
}

/// <summary>
/// Holds several securities and looks at the prices every day, trading at the close when a weight is too far from its target.
/// Contributions arrive on the first trading day of every month and wait in cash until then.
/// Base weights are equal. Taxes and trading costs are ignored.
/// </summary>
public static class PortfolioSimulator
{
	// Limits of the tilt, so that a large k can't make a weight negative or let one security take over
	private const decimal MinMultiplier = 0.5m;
	private const decimal MaxMultiplier = 1.5m;

	/// <param name="account">The account to continue (not modified), or null for a new one with initialInvestment in cash.</param>
	public static PortfolioRun Run(
		PortfolioData       data,
		RebalanceParameters parameters,
		int                 startDay,
		int                 endDay, // exclusive
		decimal             initialInvestment,
		decimal             amountEachMonth,
		PortfolioAccount?   account = null)
	{
		bool isNew = account == null;
		account    = account?.Clone() ?? new PortfolioAccount(data.Count, initialInvestment);

		var sma = parameters.Tilt == 0
			? null
			: data.Series.Select(x => IndicatorFunctions.MovingAverageSeries(x, parameters.SmaDays)).ToArray();

		var dailyValues = new List<(DateTime, decimal)>(endDay - startDay);
		var deposits    = new List<(DateTime, decimal)>();
		var prices      = new decimal[data.Count];
		int trades      = 0;

		for (int day = startDay; day < endDay; day++)
		{
			for (int i = 0; i < data.Count; i++)
				prices[i] = data.Series[i][day].ClosingPrice;

			bool isFirstDay   = day == startDay;
			bool isMonthStart = isFirstDay
				? !isNew
				: data.Date(day).Month != data.Date(day - 1).Month;

			if (isMonthStart && amountEachMonth > 0)
			{
				account.Cash += amountEachMonth;
				deposits.Add((data.Date(day), amountEachMonth));
			}

			// The initial investment is made right away, after that the prices decide
			if ((isFirstDay && isNew) || IsTimeToAct(data, parameters, sma, day, prices, account))
				trades += Invest(data, parameters, sma, day, prices, account);

			dailyValues.Add((data.Date(day), Value(account, prices)));
		}

		return new PortfolioRun(account, dailyValues, deposits, trades);
	}

	/// <summary>The weights to aim for on a day, using only prices up to that day.</summary>
	public static decimal[] TargetWeights(PortfolioData data, RebalanceParameters parameters, int day)
	{
		var sma = parameters.Tilt == 0
			? null
			: data.Series.Select(x => IndicatorFunctions.MovingAverageSeries(x, parameters.SmaDays)).ToArray();

		return TargetWeights(data, parameters, sma, day);
	}

	private static decimal[] TargetWeights(PortfolioData data, RebalanceParameters parameters, decimal[][]? sma, int day)
	{
		var weights = Enumerable.Repeat(1m / data.Count, data.Count).ToArray();

		if (sma == null || day < parameters.SmaDays - 1 || day < PortfolioData.VolatilityDays)
			return weights;

		// How expensive: the distance from the average in units of the security's own volatility
		var expensiveness = new decimal[data.Count];

		for (int i = 0; i < data.Count; i++)
		{
			decimal volatility = data.Volatility(i)[day];

			expensiveness[i] = volatility == 0
				? 0
				: (data.Series[i][day].ClosingPrice / sma[i][day] - 1) / volatility;
		}

		decimal average = expensiveness.Average();

		for (int i = 0; i < data.Count; i++)
		{
			decimal score = expensiveness[i] - average;

			weights[i] *= Math.Clamp(1 - parameters.Tilt * score, MinMultiplier, MaxMultiplier);
		}

		decimal total = weights.Sum();

		return weights.Select(x => x / total).ToArray();
	}

	private static decimal Value(PortfolioAccount account, decimal[] prices)
	{
		decimal value = account.Cash;

		for (int i = 0; i < prices.Length; i++)
			value += account.Shares[i] * prices[i];

		return value;
	}

	// Returns the number of trades made
	private static int Invest(PortfolioData data, RebalanceParameters parameters, decimal[][]? sma, int day, decimal[] prices, PortfolioAccount account)
	{
		var     targets = TargetWeights(data, parameters, sma, day);
		decimal total   = Value(account, prices);
		int     trades  = 0;

		if (parameters.Mode is RebalanceMode.SellOverweight or RebalanceMode.SellExpensiveBuyCheap)
		{
			for (int i = 0; i < data.Count; i++)
			{
				decimal held   = account.Shares[i] * prices[i];
				decimal excess = held - targets[i] * total;

				if (excess < 0.01m || !CanSell(data, parameters, day, i, held, account))
					continue;

				decimal shares = excess / prices[i];

				account.CostBasis[i] -= account.CostBasis[i] * shares / account.Shares[i];
				account.Shares[i]    -= shares;
				account.Cash         += excess;
				trades++;
			}
		}

		if (account.Cash < 0.01m)
			return trades;

		var wanted = new decimal[data.Count];

		for (int i = 0; i < data.Count; i++)
		{
			wanted[i] = parameters.Mode == RebalanceMode.NoRebalancing
				? targets[i]
				: Math.Max(0, targets[i] * total - account.Shares[i] * prices[i]);
		}

		decimal sum  = wanted.Sum();
		decimal cash = account.Cash;

		if (sum == 0)
			return trades;

		for (int i = 0; i < data.Count; i++)
		{
			decimal amount = Math.Min(cash * wanted[i] / sum, account.Cash);

			if (amount < 0.01m)
				continue;

			account.Shares[i]    += amount / prices[i];
			account.CostBasis[i] += amount;
			account.LastBuy[i]    = data.Date(day);
			account.Cash         -= amount;
			trades++;
		}

		return trades;
	}

	// Only in profit (above the average purchase price) and not soon after a purchase
	private static bool CanSell(PortfolioData data, RebalanceParameters parameters, int day, int asset, decimal held, PortfolioAccount account) =>
		held > account.CostBasis[asset]
		&& (account.LastBuy[asset] is not { } lastBuy || (data.Date(day) - lastBuy).TotalDays >= parameters.HoldingPeriodDays);

	private static bool IsTimeToAct(PortfolioData data, RebalanceParameters parameters, decimal[][]? sma, int day, decimal[] prices, PortfolioAccount account)
	{
		if (parameters.Mode == RebalanceMode.NoRebalancing)
			return account.Cash >= 0.01m;

		bool sells = parameters.Mode is RebalanceMode.SellOverweight or RebalanceMode.SellExpensiveBuyCheap;

		// Without selling there is nothing to do without cash
		if (!sells && account.Cash < 0.01m)
			return false;

		var     targets = TargetWeights(data, parameters, sma, day);
		decimal total   = Value(account, prices);

		if (total <= 0)
			return false;

		for (int i = 0; i < data.Count; i++)
		{
			decimal held      = account.Shares[i] * prices[i];
			decimal shortfall = targets[i] - held / total;

			if (shortfall > parameters.Threshold)
				return true;

			// Too much of something matters only if it can be sold
			if (sells && -shortfall > parameters.Threshold && CanSell(data, parameters, day, i, held, account))
				return true;
		}

		return false;
	}
}
