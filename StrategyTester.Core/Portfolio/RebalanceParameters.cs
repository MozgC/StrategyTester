namespace StrategyTester;

public enum RebalanceMode
{
	/// <summary>Each contribution is split by equal weights as it arrives. Nothing is ever sold.</summary>
	NoRebalancing,

	/// <summary>Cash buys what has fallen behind its equal weight. Nothing is ever sold.</summary>
	BuyUnderweight,

	/// <summary>Like BuyUnderweight, plus: what has grown above its equal weight is sold if it is in profit.</summary>
	SellOverweight,

	/// <summary>Like BuyUnderweight, but the target weights lean towards what looks cheap.</summary>
	BuyCheap,

	/// <summary>Like SellOverweight, but the target weights lean towards what looks cheap.</summary>
	SellExpensiveBuyCheap
}

/// <param name="Threshold">Act when a weight is further than this from its target, 0.05 = 5 percentage points.</param>
/// <param name="Tilt">How strongly the targets lean towards what looks cheap (k). Used by the two "cheap" modes.</param>
/// <param name="SmaDays">"Cheap" is measured against the moving average of this many days.</param>
/// <param name="HoldingPeriodDays">A security is not sold within this many calendar days of its last purchase.</param>
public record RebalanceParameters(RebalanceMode Mode, decimal Threshold = 0, decimal Tilt = 0, int SmaDays = 200, int HoldingPeriodDays = 30)
{
	public override string ToString()
	{
		var parts = new List<string>();

		if (Mode != RebalanceMode.NoRebalancing)
			parts.Add($"threshold = {Threshold * 100:0.#}%");

		if (Tilt != 0)
			parts.Add($"k = {Tilt}, SMA = {SmaDays}");

		return parts.Count == 0 ? "-" : string.Join(", ", parts);
	}
}
