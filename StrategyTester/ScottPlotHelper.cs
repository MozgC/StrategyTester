using ScottPlot;
using ScottPlot.WinForms;

namespace StrategyTester
{
	class ScottPlotHelper
	{
		public static void ShowHeatMap(
			string                                             security,
			IDictionary<(decimal x, decimal y), List<decimal>> heatMap, 
			(string x, string y)                               axisLabels, 
			string                                             valueLabel, 
			bool                                               labelValues)
		{
			/*
			heatMap = new Dictionary<(int x, int y), List<decimal>>();
			heatMap[(0, 4)] = new List<decimal>() { 1 };
			heatMap[(0, 5)] = new List<decimal>() { 2 };
			heatMap[(0, 6)] = new List<decimal>() { 3 };
			heatMap[(1, 4)] = new List<decimal>() { 4 };
			heatMap[(1, 5)] = new List<decimal>() { 5 };
			heatMap[(1, 6)] = new List<decimal>() { 6 };
			heatMap[(2, 4)] = new List<decimal>() { 7 };
			heatMap[(2, 5)] = new List<decimal>() { 8 };
			heatMap[(2, 6)] = new List<decimal>() { 9 };
			*/

			decimal[] xValues = heatMap.Keys.Select(k => k.x).Distinct().OrderBy(x => x).ToArray();
			decimal[] yValues = heatMap.Keys.Select(k => k.y).Distinct().OrderBy(y => y).ToArray();

			int cols = xValues.Length;
			int rows = yValues.Length;

			double[,] data = new double[rows, cols];

			for (int row = 0; row < rows; row++)
			{
				decimal y = yValues[row];

				for (int col = 0; col < cols; col++)
				{
					decimal x = xValues[col];

					if (heatMap.TryGetValue((x, y), out var list) && list.Count > 0)
					{
						data[yValues.Length - 1 - row, col] = (double) list.Average();
					}
					else
					{
						data[yValues.Length - 1 - row, col] = double.NaN; // пустые ячейки
					}
				}
			}

			var plot = new ScottPlot.Plot();

			var hm = plot.Add.Heatmap(data);
			hm.Colormap = new ScottPlot.Colormaps.Turbo();
			hm.Smooth = true;

			if (labelValues)
			{
				for (int y = 0; y < data.GetLength(0); y++)
				for (int x = 0; x < data.GetLength(1); x++)
				{
					Coordinates coordinates = new(x, y);
					string cellLabel = data[yValues.Length - 1 - y, x].ToString("0.0");
					var text = plot.Add.Text(cellLabel, coordinates);
					text.Alignment = Alignment.MiddleCenter;
					text.LabelFontSize = 30;
					text.LabelFontColor = Colors.White;
				}
			}

			// axis titles
			plot.Title($"{security} HeatMap");
			plot.XLabel(axisLabels.x);
			plot.YLabel(axisLabels.y);

			// map indices -> your X/Y values using manual ticks
			double[] xPositions = Enumerable.Range(0, xValues.Length)
				.Select(i => (double) i)
				.ToArray();

			double[] yPositions = Enumerable.Range(0, yValues.Length)
				.Select(i => (double) i)
				.ToArray();

			plot.Axes.Bottom.SetTicks(
				xPositions,
				xValues.Select(v => v.ToString()).ToArray()
			);

			plot.Axes.Left.SetTicks(
				yPositions,
				yValues.Select(v => v.ToString()).ToArray()
			);

			// optional but keeps the heatmap tightly framed with half-cell padding
			plot.Axes.SetLimits(left: -0.5, right: cols - 0.5, bottom: -0.5, top: rows - 0.5);

			var cb = plot.Add.ColorBar(hm);
			cb.Label = valueLabel;
			///cb.LabelStyle.FontSize = 24;

			FormsPlotViewer.Launch(plot, $"{security} HeatMap");
		}

		private const int ComparisonFontSize = 20; // legend and table

		public static void DrawComparison(ComparisonResult comparison)
		{
			var plot = new ScottPlot.Plot();

			var curves = comparison.Strategies.Select(x => AddCurve(plot, x.Name, x.Result.DailyValues)).ToList();

			var invested = AddCurve(plot, "Total invested", comparison.TotalInvested);
			invested.Color       = ScottPlot.Colors.Gray;
			invested.LinePattern = ScottPlot.LinePattern.Dashed;

			plot.Axes.DateTimeTicksBottom();
			plot.Title($"{comparison.Settings.Ticker}, out-of-sample");
			plot.YLabel("Account value, $");
			plot.ShowLegend(ScottPlot.Alignment.UpperLeft);
			plot.Legend.FontSize = ComparisonFontSize;
			plot.Axes.AutoScale();

			// Extra room above the curves, so that the table and the legend don't cover them
			var limits   = plot.Axes.GetLimits();
			var headroom = 0.1 + 0.05 * (comparison.Strategies.Count + 1);
			plot.Axes.SetLimitsY(limits.Bottom, limits.Top + (limits.Top - limits.Bottom) * headroom);

			var colors = curves.Select(x => x.Color).ToList();
			var ranked = comparison.Ranked.Select(x => comparison.Strategies.ToList().IndexOf(x)).ToList(); // strategy index of every table row
			var table  = AddTable(plot, comparison.ToTable().Split(Environment.NewLine), ranked.Select(i => colors[i]).ToList());

			using var form = FormsPlotViewer.CreateForm(plot, $"{comparison.Settings.Ticker} strategy comparison", 1400, 800); // wide enough for the legend and the table side by side

			AddParameterTooltips(form, table, ranked, comparison, colors);
			form.ShowDialog();
		}

		public static void DrawPortfolios(string title, IReadOnlyList<PortfolioResult> results)
		{
			var plot   = new ScottPlot.Plot();
			var ranked = results.OrderByDescending(x => x.FinalValue).ToList(); // the order of the table rows
			var colors = ranked.Select(x => AddCurve(plot, x.Name, x.DailyValues).Color).ToList();

			decimal total    = results[0].InitialInvestment;
			var     deposits = results[0].Deposits.ToDictionary(x => x.Date, x => x.Amount);
			var     invested = AddCurve(plot, "Total invested", results[0].DailyValues.Select(x => (x.Date, total += deposits.GetValueOrDefault(x.Date))).ToList());

			invested.Color       = ScottPlot.Colors.Gray;
			invested.LinePattern = ScottPlot.LinePattern.Dashed;

			plot.Axes.DateTimeTicksBottom();
			plot.Title(title);
			plot.YLabel("Account value, $");
			plot.ShowLegend(ScottPlot.Alignment.UpperLeft);
			plot.Legend.FontSize = ComparisonFontSize;
			plot.Axes.AutoScale();

			// Extra room above the curves for the table and the legend
			var limits = plot.Axes.GetLimits();
			plot.Axes.SetLimitsY(limits.Bottom, limits.Top + (limits.Top - limits.Bottom) * (0.1 + 0.05 * (results.Count + 1)));

			AddTable(plot, PortfolioResult.ToTable(results).Split(Environment.NewLine), colors);

			using var form = FormsPlotViewer.CreateForm(plot, "Rebalancing comparison", 1400, 800);
			form.ShowDialog();
		}

		// An annotation has one text color, so the box with the header is drawn first and then every row on top of it.
		// All of them have the same lines, blank except for their own, which makes them the same size and keeps the rows in place.
		private static ScottPlot.Plottables.Annotation AddTable(ScottPlot.Plot plot, string[] lines, IReadOnlyList<ScottPlot.Color> rowColors)
		{
			var blank = new string(' ', lines[0].Length);

			ScottPlot.Plottables.Annotation? box = null;

			for (int i = 0; i < lines.Length; i++)
			{
				var text  = string.Join("\n", lines.Select((line, j) => i == j ? line : blank));
				var label = plot.Add.Annotation(text, ScottPlot.Alignment.UpperRight);

				label.LabelFontName = ScottPlot.Fonts.Monospace; // keeps the columns aligned
				label.LabelFontSize = ComparisonFontSize;

				if (i == 0)
				{
					box                        = label;
					label.LabelBackgroundColor = ScottPlot.Colors.White;
				}
				else
				{
					label.LabelFontColor       = rowColors[i - 1];
					label.LabelBackgroundColor = ScottPlot.Colors.Transparent;
					label.LabelBorderColor     = ScottPlot.Colors.Transparent;
					label.LabelShadowColor     = ScottPlot.Colors.Transparent;
				}
			}

			return box!;
		}

		/// <summary>Hovering over a strategy in the legend or in the table shows the parameters it used in every period.</summary>
		private static void AddParameterTooltips(Form form, ScottPlot.Plottables.Annotation table, IReadOnlyList<int> tableRows, ComparisonResult comparison, IReadOnlyList<ScottPlot.Color> colors)
		{
			var formsPlot = form.Controls.OfType<FormsPlot>().Single();
			var texts     = comparison.Strategies.Select(x => x.Name + Environment.NewLine + Environment.NewLine + x.Result.ParametersTable()).ToList();

			// A label instead of a ToolTip: it appears at once, stays while the mouse is there, and can use a monospace font
			var tooltip = new System.Windows.Forms.Label
			{
				AutoSize    = true,
				Visible     = false,
				BackColor   = System.Drawing.Color.White,
				BorderStyle = BorderStyle.FixedSingle,
				Font        = new System.Drawing.Font("Consolas", 11),
				Padding     = new Padding(8),
				UseMnemonic = false,
			};

			form.Controls.Add(tooltip);
			tooltip.BringToFront();

			formsPlot.MouseMove += (_, e) =>
			{
				var mouse = new ScottPlot.Pixel(e.X, e.Y);

				if (ComparisonHitTest.StrategyAt(formsPlot.Plot, table, tableRows, mouse) is not { } i)
				{
					tooltip.Visible = false;
					return;
				}

				var color = colors[i];

				tooltip.Text      = texts[i];
				tooltip.ForeColor = System.Drawing.Color.FromArgb(color.R, color.G, color.B);

				// Below and to the right of the mouse, or on the other side if it doesn't fit there
				var size = tooltip.PreferredSize;
				int x    = e.X + 16 + size.Width  <= form.ClientSize.Width  ? e.X + 16 : Math.Max(0, e.X - 16 - size.Width);
				int y    = e.Y + 16 + size.Height <= form.ClientSize.Height ? e.Y + 16 : Math.Max(0, e.Y - 16 - size.Height);

				tooltip.Location = new System.Drawing.Point(x, y);
				tooltip.Visible  = true;
			};

			formsPlot.SKControl!.MouseLeave += (_, _) => tooltip.Visible = false;
		}

		private static ScottPlot.Plottables.Scatter AddCurve(ScottPlot.Plot plot, string name, IReadOnlyList<(DateTime date, decimal value)> values)
		{
			var curve = plot.Add.ScatterLine(values.Select(x => x.date).ToArray(), values.Select(x => (double)x.value).ToArray());
			curve.LegendText = name;
			curve.LineWidth  = 2;

			return curve;
		}

		public static void DrawEquityCurve(string ticker, decimal percentOfPassedOosRuns, IList<(DateTime date, decimal equity)> equityCurve)
		{
			// Extract DateTime[] and double[] (ScottPlot works best with arrays for performance)
			DateTime[] xs = equityCurve.Select(item => item.date).ToArray();
			double[] ys   = equityCurve.Select(item => (double) item.equity).ToArray();  // decimal → double

			var plot = new ScottPlot.Plot();
			
			// Add a scatter plot (points connected by lines - ideal for time series)
			var scatter = plot.Add.Scatter(xs, ys);
			scatter.MarkerSize = 6;          // Optional: make points visible
			scatter.LineWidth = 2;           // Optional: thicker line

			// If you want only points (no connecting line), use:
			// var scatter = formsPlot1.Plot.Add.ScatterPoints(xs, ys);

			// Enable DateTime formatting on the bottom X-axis
			plot.Axes.DateTimeTicksBottom();

			// Optional: style the default grid (it's already visible)
			plot.Grid.MajorLineColor = ScottPlot.Colors.Gray.WithOpacity(0.4);
			plot.Grid.MajorLineWidth = 1;

			// Enable DateTime formatting on the bottom X-axis
			plot.Axes.DateTimeTicksBottom();

			plot.Title(ticker + $", {percentOfPassedOosRuns:P} runs passed OOS filter");
			plot.Axes.AutoScale();

			FormsPlotViewer.Launch(plot);
		}
	}
}