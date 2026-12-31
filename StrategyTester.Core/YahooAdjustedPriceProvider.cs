using System.Text.Json;

namespace StrategyTester;

/// <summary>The whole daily history with prices adjusted for splits and dividends.</summary>
public class YahooAdjustedPriceProvider
{
	private static readonly HttpClient _http = CreateClient();

	private static HttpClient CreateClient()
	{
		var client = new HttpClient();
		client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0");
		return client;
	}

	public IList<StockPrice> GetAllPrices(string ticker)
	{
		long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		var  url = $"https://query1.finance.yahoo.com/v8/finance/chart/{Uri.EscapeDataString(ticker)}?period1=0&period2={now}&interval=1d";

		return Parse(_http.GetStringAsync(url).GetAwaiter().GetResult());
	}

	public static IList<StockPrice> Parse(string json)
	{
		using var document = JsonDocument.Parse(json);

		var result = document.RootElement.GetProperty("chart").GetProperty("result")[0];
		var times  = result.GetProperty("timestamp");
		var closes = result.GetProperty("indicators").GetProperty("adjclose")[0].GetProperty("adjclose");
		var prices = new List<StockPrice>(times.GetArrayLength());

		foreach (var (time, close) in times.EnumerateArray().Zip(closes.EnumerateArray()))
		{
			// Some days (e.g. today) can come without a price
			if (close.ValueKind != JsonValueKind.Number || close.GetDecimal() <= 0)
				continue;

			prices.Add(new StockPrice(DateTimeOffset.FromUnixTimeSeconds(time.GetInt64()).UtcDateTime.Date, close.GetDecimal()));
		}

		return prices;
	}
}
