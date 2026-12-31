using System;
using OoplesFinance.YahooFinanceAPI.Enums;
using OoplesFinance.YahooFinanceAPI;
using System.Collections.Generic;
using System.Linq;

namespace StrategyTester
{
	public class YahooFinanceProvider : IStockPriceProvider
	{
		private YahooClient _yahooClient = new YahooClient();

		public IList<StockPrice> GetLast10YearsOfPrices(string ticker)
		{
			var data = _yahooClient.GetChartInfoAsync(ticker, TimeRange._10Years, TimeInterval._1Day).Result;
			//data = _yahooClient.GetChartInfoAsync(ticker, TimeRange.Max, TimeInterval._1Day).Result;

			/*
			var data2 = _yahooClient.GetHistoricalDataAsync(ticker, DataFrequency.Daily, DateTime.Today.AddYears(-10),
				DateTime.Today.AddDays(1), true).Result;

			var data3 = _yahooClient.GetStockSplitDataAsync(ticker, DataFrequency.Daily, DateTime.Today.AddYears(-10),
				DateTime.Today.AddDays(1), true).Result;
			*/
			// Yahoo can return days without a close price (e.g. today), which arrive here as 0
			return data.DateList
				.Select((t, i) => new StockPrice(t, (decimal) data.CloseList[i]))
				.Where(x => x.ClosingPrice > 0)
				.ToList();
		}
	}
}
