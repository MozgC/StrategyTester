using System.Globalization;

namespace StrategyTester;

/// <summary>Daily values of a sentiment index, in percent.</summary>
public class SentimentSeries
{
	// A longer gap than a long weekend means the data is missing, so there is no signal rather than a stale one
	private const int MaxAgeDays = 7;

	private readonly DateTime[] _dates;
	private readonly decimal[]  _values;

	public DateTime FirstDate => _dates[0];
	public DateTime LastDate  => _dates[^1];
	public int      Count     => _dates.Length;

	public SentimentSeries(IEnumerable<(DateTime Date, decimal Value)> values)
	{
		var sorted = values.OrderBy(x => x.Date).ToList();

		if (sorted.Count == 0)
			throw new ArgumentException("No sentiment values.", nameof(values));

		_dates  = sorted.Select(x => x.Date.Date).ToArray();
		_values = sorted.Select(x => x.Value).ToArray();
	}

	/// <summary>Loads the CSV sent by Hulbert Ratings: date (MM/dd/yyyy), index value ("-62.50 %"), other columns are ignored.</summary>
	public static SentimentSeries Load(string path) => Parse(File.ReadLines(path));

	public static SentimentSeries Parse(IEnumerable<string> csvLines) => new(csvLines
		.Skip(1) // header
		.Where(line => !string.IsNullOrWhiteSpace(line))
		.Select(line =>
		{
			var columns = line.Split(',');

			return (DateTime.ParseExact(columns[0].Trim(), "MM/dd/yyyy", CultureInfo.InvariantCulture),
			        decimal.Parse(columns[1].Replace("%", ""), NumberStyles.Number, CultureInfo.InvariantCulture));
		}));

	/// <summary>
	/// The latest value from a day before the given one, or null if there is none or it's too old.
	/// The same day's value isn't used: it's published after the close.
	/// </summary>
	public decimal? ValueBefore(DateTime date)
	{
		int index = Array.BinarySearch(_dates, date.Date);
		index = (index >= 0 ? index : ~index) - 1;

		return index >= 0 && (date.Date - _dates[index]).TotalDays <= MaxAgeDays ? _values[index] : null;
	}
}
