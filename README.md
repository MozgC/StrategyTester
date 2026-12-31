Application for trying, optimizing, testing and comparing investment strategies.

It uses Yahoo Finance or AlphaVantage.NET libraries to get historical stock data.
The rebalancing test downloads split and dividend adjusted prices from Yahoo Finance.

A developer implements strategies (deriving from the `StrategyBase` class) in order to optimize, test and compare them.

The application offers testing approaches which are used by professional traders: Walk-Forward optimization & testing,
Monte Carlo analysis, Monkey trading (random trades), comparison with a benchmark (Buy & Hold or DCA), etc.

## Comparing strategies

Any number of strategies can be walk-forward tested under the same conditions: same money, same in-sample and out-of-sample windows,
and the same criterion for picking the best parameters. Each strategy keeps its own parameter grid and filters.
The graph shows the account value of every strategy on each out-of-sample day, the total money invested, and a summary table.

![Strategy comparison](Images/StrategyComparison.png)

*QQQ, $1,000 initial investment plus $1,000 each month.*

```csharp
var comparison = StrategyComparer.Compare(
	new ComparisonSettings(ticker, dataPoints, initialInvestment, amountEachMonth, annualInterestRate),
	DcaStrategy.WalkForwardSetup,
	BuyWhenDownStrategy.WalkForwardSetup,
	MACrossOverStrategy.WalkForwardSetup);

Console.WriteLine(comparison.ToTable());
ScottPlotHelper.DrawComparison(comparison);
```

The best parameters are those with the highest final account value in-sample. Another criterion can be given:

```csharp
new ComparisonSettings(ticker, dataPoints) { OptimizeBy = r => r.ReturnToDrawdownRatio }
```

The window sizes come from `ComparisonSettings` (48 months in-sample and 12 months out-of-sample by default), not from the strategies' setups.

Columns of the table:

| Column | Meaning |
|---|---|
| Final value | Account value (cash + shares) on the last day |
| XIRR % | Money-weighted annual return: takes into account when each deposit was made |
| Yearly % | Time-weighted annual return: deposits don't count as gains |
| Max DD % | Largest time-weighted fall from a peak over the whole out-of-sample period |
| Trades | Number of trades |

## Getting started

Requirements: .NET 10 SDK. The console application uses Windows Forms for the graphs, so it needs Windows.

Run the `StrategyTester` project. Out of the box it compares the strategies listed at the top of Program.cs.
Everything to choose is there.
`TestRebalancing = true` runs the [rebalancing test](#rebalancing-several-securities) instead of everything else:

```csharp
private const  string           Security = "QQQ";
private static WalkForwardSetup Setup    => MACrossOverStrategy.WalkForwardSetup;  // used when not comparing

// true = test rebalancing a portfolio of several securities instead of everything below
private static readonly bool TestRebalancing = false;

// true = compare the strategies below instead of testing the single Setup above
private static readonly bool CompareStrategies = true;
private static WalkForwardSetup[] SetupsToCompare => [
	DcaStrategy.WalkForwardSetup,
	BuyWhenDownStrategy.WalkForwardSetup,
	MACrossOverStrategy.WalkForwardSetup
];

private const decimal InitialInvestment  = 1000;
private const decimal AmountEachMonth    = 1000;
private const decimal AnnualInterestRate = 0; // percent a year earned on cash, 5 = 5%
```

With `CompareStrategies = false` the application tests the single `Setup`: walk-forward, a benchmark, monkey tests,
Monte Carlo simulations, the equity curve and a heatmap of the strategy parameters' performance.

## Money

* `initialInvestment` is the cash on the first day.
* `amountEachMonth` is added on the first business day of every month after the starting one. Buy & Hold takes no deposits.
* `annualInterestRate` is earned on idle cash, compounded daily. The default is 0.

## Strategies

| Strategy | What it does | Walk-forward setup |
|---|---|---|
| `BuyAndHoldStrategy` | Invests everything on the first day | no |
| `DcaStrategy` | Invests the initial amount on the first day, then every deposit as it arrives | yes (nothing to optimize) |
| `PriceAwareDcaStrategy` | DCA that invests less when the price is high and more when it's low, never sells | yes |
| `BuyWhenDownStrategy` | Buys in parts as the price falls from its peak, never sells | yes |
| `MACrossOverStrategy` | Buys and sells when the EMA crosses the moving average | yes |
| `BuyLowSellHighStrategy` | Sells when up a given percent, buys again near the low of the period | no |
| `SaveCashInvestWhenDropStrategy` | Saves cash and invests it when the price has dropped from its recent maximum | no |
| `RsiDipStrategy` | Invests all cash on a short dip in an uptrend (price above its moving average, low RSI), never sells | yes |
| `HulbertNasdaqSentimentStrategy` | Buys when the Hulbert Nasdaq sentiment index is low (by level, or for the past year), optionally sells when it's high | yes |

Only strategies with a walk-forward setup can be used in the walk-forward and comparison runs.

### Buy When Down

* Every `PctDownFromPeakToBuy` percent below the peak allows that share of `PctDownToInvestAllCash` (35%) of the money to be invested.
  For example, with a 10% step: 10/35 of it at 10% down, 20/35 at 20% down, everything at 35% down.
* "The money" is the cash at the peak plus the deposits and interest received since.
* It never invests more than the current level allows, and catches up on levels and deposits it missed.
* It buys only after the price hasn't gone down for `DaysOfNonGoingDownToBuy` days in a row.
* A run that doesn't continue an earlier one takes its first peak from the previous 48 months of history, when there is some.
* The optimizer tries steps of 3..17% and 0..10 non-down days.

### Price-aware DCA

* The price is high (low) when it's more than `Band` above (below) its `SmaDays`-day average.
* Each month may invest `HighShare` of the monthly amount while high, the monthly amount while normal, and `LowMultiple` amounts while low.
  Prices are checked every day, and only the difference to what was already invested that month is bought.
* The optimizer tries averages of 50..200 days, bands of 0..15%, high shares of 0..75% and low multiples of 1.5, 2, 3, 5 or all the cash.

### RSI dip

* Buys with all cash when the close is above its `SmaDays`-day average and the `RsiDays`-day RSI is below `BuyBelow`.
* It doesn't buy on the first day: cash waits for a signal.
* The optimizer tries averages of 50..250 days (step 10), RSI of 2..14 days and levels of 5..50 (step 5).

### Hulbert Nasdaq sentiment

The [HNNSI](https://hulbertratings.com/nasdaq-sentiment/) is the average Nasdaq exposure recommended by short-term market timers,
read as a contrarian signal. The strategy invests all cash while the index is below the buy level, and optionally sells
everything while it's above the sell level. It acts on the previous day's value, because the index is published after the close.
The optimizer tries two kinds of buy level: a fixed value of the index (-70..-16%), or "in the lowest X% of the past year"
(X = 1..30), which follows calm and volatile periods. Sell levels are 65..94% or never selling. All in steps of 1.
It only picks a buy level that came up at least 3 separate times in the in-sample window (signals less than a month apart
count as one), so that a single lucky dip can't decide the parameters.

The data needs a paid subscription and is not in the repository. Save the CSV as `StrategyTester/Data/NasdaqSentiment.csv`;
without it the strategy is skipped.

## Walk-forward

The parameters are optimized on the in-sample window and then applied to the following out-of-sample window, and so on.
The account (cash, shares and the strategy's state) carries over from one out-of-sample window to the next.
Earlier prices are used to warm up the indicators, so a long moving average works from the first day of a window.

## Rebalancing several securities

A separate test for a portfolio of ETFs, individual stocks, or both. Set `TestRebalancing = true` in Program.cs; the tickers are listed
in `PortfolioTickers` in Program.Rebalancing.cs (SMH, XBI, XLF, XLP by default).

| Mode | Target weights | Sells? |
|---|---|---|
| No rebalancing (the baseline) | equal | no |
| Buy underweight | equal | no |
| Sell overweight | equal | yes |
| Buy cheap | tilted to cheap | no |
| Sell expensive, buy cheap | tilted to cheap | yes |

* Prices are checked every day. The strategy trades at the close when a security is further than `Threshold` from its target weight.
* Deposits arrive on the first trading day of each month and wait in cash until then. Without rebalancing they are invested at once.
* Nothing is sold below its average purchase price, or within `HoldingPeriodDays` (30) of its last purchase.
* "Cheap" is `(price / SMA - 1) / volatility` compared with the average of all the securities; volatility is measured over 60 days.
  `k` sets how far the weights lean that way, within 0.5..1.5 times the equal weight.
* Every 12 months the parameters with the highest final value over the previous 48 months are picked.
* Taxes and trading costs are ignored.

| Parameter | Values tried |
|---|---|
| Threshold, modes that don't sell | 0, 0.5, 1, 2, 5, 10% |
| Threshold, modes that sell | 2, 5, 10, 15% |
| `k` (tilted modes) | 0.25, 0.5, 1, 2 |
| SMA days (tilted modes) | 50, 100, 200 |

The result is a table (final value, XIRR, max drawdown, trades), the parameters picked for each year, and a graph.

![Rebalancing comparison](Images/RebalancingComparison.png)

*SMH, XBI, XLF, XLP, $1,000 initial investment plus $1,000 each month.*

## Adding your own strategy

1. Create a class in StrategyTester.Core derived from `StrategyBase` and implement the required methods.
2. Add a static `WalkForwardSetup` property to it: the parameter grid to optimize over, the in-sample and out-of-sample filters,
   and the optimization criterion (see `MACrossOverStrategy`).
3. Point `Setup` in Program.cs at it, or add it to `SetupsToCompare`.

## Tests

```
dotnet test StrategyTester.Tests
```

## Sample output of a single-strategy run

*From an earlier version of the application, so current numbers will differ.*

Security: **SOXL**  
Initial investment: $1,000.00  
Starting from: 5/22/2014 12:00:00 AM

**Beginning Walk-Forward...**

Optimization from 2016-01 till 2019-12...  
Best strategy: EMA Days = 12, MA Days = 24  
OOS run: $1,000.00 -> $2,790.91, Passed OOS Filter = False

Optimization from 2017-01 till 2020-12...  
Best strategy: EMA Days = 10, MA Days = 21  
OOS run: $2,790.91 -> $4,087.57, Passed OOS Filter = True

Optimization from 2018-01 till 2021-12...  
Best strategy: EMA Days = 9, MA Days = 23  
OOS run: $4,087.57 -> $1,606.36, Passed OOS Filter = False

Optimization from 2019-01 till 2022-12...  
Best strategy: EMA Days = 7, MA Days = 22  
OOS run: $1,606.36 -> $2,906.98, Passed OOS Filter = False

Optimization from 2020-01 till 2023-12...  
Best strategy: EMA Days = 7, MA Days = 22  
OOS run: $2,906.98 -> $4,024.93, Passed OOS Filter = True

Optimization from 2021-01 till 2024-12...  
Best strategy: EMA Days = 9, MA Days = 22  
OOS run: $4,024.93 -> **$10,219.55**, Passed OOS Filter = True

**Buy & Hold:  
$2,930.05**

**Starting monkey tests...**

Monkey test results:

90% of monkey tests with random entry returned below $10,464.43  
90% of monkey tests with random exit returned below $3,861.40  
90% of monkey tests with random entry and exit returned below $8,635.68

Is our strategy better than 90% of monkey test runs with random entry? - False  
Is our strategy better than 90% of monkey test runs with random exit? - True  
Is our strategy better than 90% of monkey test runs with random entry and exit? - True

**Starting Monte Carlo Simulations (2500 permutations)...**

Results:  
OOS Period: January 2020 - December 2020  
Median Drawdown: 68.42%  
Median Profit Ratio: 1.65  
Median Return to Drawdown ratio: 1.09  
Probability of making money: 75.60%

OOS Period: January 2021 - December 2021  
Median Drawdown: 49.87%  
Median Profit Ratio: 2.09  
Median Return to Drawdown ratio: 2.42  
Probability of making money: 99.08%

OOS Period: January 2022 - December 2022  
Median Drawdown: 81.32%  
Median Profit Ratio: 0.36  
Median Return to Drawdown ratio: -0.77  
Probability of making money: 2.72%

OOS Period: January 2023 - December 2023  
Median Drawdown: 38.97%  
Median Profit Ratio: 2.51  
Median Return to Drawdown ratio: 4.46  
Probability of making money: 98.60%

OOS Period: January 2024 - December 2024  
Median Drawdown: 58.09%  
Median Profit Ratio: 0.99  
Median Return to Drawdown ratio: 0.12  
Probability of making money: 38.48%

OOS Period: January 2025 - January 2026  
Median Drawdown: 58.93%  
Median Profit Ratio: 1.93  
Median Return to Drawdown ratio: 1.75  
Probability of making money: 85.00%  

![Equity curve](Images/EquityGraphExample.png)
![Heat map example](Images/HeatMapExample.png)
