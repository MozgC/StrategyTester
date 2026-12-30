using ScottPlot;
using ScottPlot.Plottables;

namespace StrategyTester;

/// <summary>Finds which strategy's legend entry or table row is at a point of the comparison graph.</summary>
static class ComparisonHitTest
{
	/// <param name="plot">Already rendered. Its first legend items are the strategies.</param>
	/// <param name="table">The box of the table: a header line and one line per strategy.</param>
	/// <param name="tableRows">Strategy index of every table row. There are as many strategies as rows; later legend items are not strategies.</param>
	/// <param name="mouse">Position in pixels of the control showing the plot.</param>
	/// <returns>Index of the strategy, or null if there's none at this point.</returns>
	public static int? StrategyAt(Plot plot, Annotation table, IReadOnlyList<int> tableRows, Pixel mouse)
	{
		var point    = new Pixel(mouse.X / (float)plot.ScaleFactor, mouse.Y / (float)plot.ScaleFactor);
		var dataRect = plot.RenderManager.LastRender.DataRect;

		using var paint = Paint.NewDisposablePaint();

		// Legend
		var area   = dataRect.Contract(plot.Legend.Margin);
		var layout = plot.Legend.GetLayout(area.Size, paint);
		var legend = layout.LegendRect.AlignedInside(area, plot.Legend.Alignment);

		if (point.X >= legend.Left && point.X <= legend.Right)
		{
			for (int i = 0; i < Math.Min(tableRows.Count, layout.LabelRects.Length); i++)
			{
				if (point.Y >= legend.Top + layout.LabelRects[i].Top && point.Y <= legend.Top + layout.LabelRects[i].Bottom)
					return i;
			}
		}

		// Table
		var text     = table.LabelStyle.Measure(paint);
		var location = table.LabelStyle.GetRenderLocation(dataRect, table.Alignment, table.OffsetX, table.OffsetY, paint);

		if (point.X >= location.X && point.X <= location.X + text.Size.Width && point.Y >= location.Y)
		{
			int row = (int)((point.Y - location.Y) / text.LineHeight) - 1; // the first line is the header

			if (row >= 0 && row < tableRows.Count)
				return tableRows[row];
		}

		return null;
	}
}
