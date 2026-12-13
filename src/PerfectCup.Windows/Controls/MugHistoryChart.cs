/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;


namespace PerfectCup.Windows.Controls;

/// <summary>
/// Lightweight WinUI 3 session history chart plotting solid drink temperature, dashed target
/// temperature, and a separate right-hand battery percentage scale with an accessible text summary.
/// </summary>
public sealed class MugHistoryChart : UserControl
{
   private const double PlotHeight = 144.0;
   private const double MinTempCelsius = 20.0;
   private const double MaxTempCelsius = 70.0;

   private static readonly SolidColorBrush s_currentBrush = new(Color.FromArgb(255, 234, 88, 12));
   private static readonly SolidColorBrush s_targetBrush = new(Color.FromArgb(255, 217, 119, 6));
   private static readonly SolidColorBrush s_batteryBrush = new(Color.FromArgb(255, 22, 163, 74));
   private static readonly SolidColorBrush s_gridBrush = new(Color.FromArgb(60, 128, 128, 128));
   private static readonly SolidColorBrush s_labelBrush = new(Color.FromArgb(190, 128, 128, 128));

   private readonly Canvas _plotCanvas = new() { Height = PlotHeight };
   private readonly TextBlock _summaryText = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Opacity = 0.85 };
   private readonly TextBlock _footerText = new() { FontSize = 11, Opacity = 0.72, Margin = new Thickness(0, 2, 0, 0) };
   private IReadOnlyList<MugTelemetrySample> _samples = [];
   private EmberTemperatureUnit _unit = EmberTemperatureUnit.Fahrenheit;



   /// <summary>Builds the chart legend, plot canvas, accessible text summary, and time-range footer.</summary>
   public MugHistoryChart()
   {
      AutomationProperties.SetAutomationId(this, "MugHistoryChart");
      AutomationProperties.SetAutomationId(_summaryText, "MugHistoryChartSummary");

      var root = new Grid { RowSpacing = 6 };
      root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
      root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(PlotHeight) });
      root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
      root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

      Grid header = BuildHeader();
      Grid.SetRow(header, 0);
      Grid.SetRow(_plotCanvas, 1);
      Grid.SetRow(_summaryText, 2);
      Grid.SetRow(_footerText, 3);

      root.Children.Add(header);
      root.Children.Add(_plotCanvas);
      root.Children.Add(_summaryText);
      root.Children.Add(_footerText);

      Content = root;
      SizeChanged += (_, _) => Redraw();
      Redraw();
   }



   /// <summary>Updates the plotted telemetry samples and display temperature unit.</summary>
   public void UpdateSamples(IReadOnlyList<MugTelemetrySample> samples, EmberTemperatureUnit unit)
   {
      ArgumentNullException.ThrowIfNull(samples);
      _samples = samples;
      _unit = unit;
      Redraw();
   }



   /// <summary>Builds the legend row distinguishing solid drink temp, dashed target temp, and right-axis battery %.</summary>
   private static Grid BuildHeader()
   {
      var header = new Grid { ColumnSpacing = 12 };
      header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

      var title = new TextBlock { Text = "Temperature (left) · Battery % (right)", FontSize = 12, Opacity = 0.8, VerticalAlignment = VerticalAlignment.Center };
      var legend = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, HorizontalAlignment = HorizontalAlignment.Right };
      legend.Children.Add(CreateLegendItem("Drink Temp (solid)", s_currentBrush, dashed: false));
      legend.Children.Add(CreateLegendItem("Target Temp (dashed)", s_targetBrush, dashed: true));
      legend.Children.Add(CreateLegendItem("Battery %", s_batteryBrush, dashed: false));

      Grid.SetColumn(title, 0);
      Grid.SetColumn(legend, 1);
      header.Children.Add(title);
      header.Children.Add(legend);
      return header;
   }



   /// <summary>Creates one line-style swatch + label legend entry.</summary>
   private static StackPanel CreateLegendItem(string label, Brush brush, bool dashed)
   {
      var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
      var line = new Line { X1 = 0, Y1 = 5, X2 = 16, Y2 = 5, Stroke = brush, StrokeThickness = dashed ? 1.8 : 2.4 };
      if(dashed)
      {
         line.StrokeDashArray = [3, 2];
      }

      panel.Children.Add(line);
      panel.Children.Add(new TextBlock { Text = label, FontSize = 11, Opacity = 0.85 });
      return panel;
   }



   /// <summary>Redraws horizontal reference lines, dual axis labels, all three series, and accessible text summary.</summary>
   private void Redraw()
   {
      _plotCanvas.Children.Clear();
      string accessibleSummary = MugDashboardState.FormatChartAccessibleSummary(_samples, _unit);
      _summaryText.Text = accessibleSummary;
      AutomationProperties.SetName(this, $"Session telemetry history chart. {accessibleSummary}");

      double width = _plotCanvas.ActualWidth;
      if(width <= 0)
      {
         return;
      }

      if(_samples.Count == 0)
      {
         _footerText.Text = "Connect a mug to collect live temperature and battery samples.";
         return;
      }

      DrawGridLines(width);
      DrawSeries(width, sample => NormalizeTemp(sample.CurrentTempCelsius), s_currentBrush, thickness: 2.4, dashed: false);
      DrawSeries(width, sample => sample.TargetTempCelsius is > 0 ? NormalizeTemp(sample.TargetTempCelsius) : null, s_targetBrush, thickness: 1.6, dashed: true);
      DrawSeries(width, sample => sample.BatteryPercent is { } pct ? Math.Clamp(pct / 100.0, 0.0, 1.0) : null, s_batteryBrush, thickness: 1.6, dashed: false);

      DateTimeOffset first = _samples[0].TimestampUtc.ToLocalTime();
      DateTimeOffset last = _samples[^1].TimestampUtc.ToLocalTime();
      _footerText.Text = string.Create(CultureInfo.InvariantCulture, $"Window: {first:HH:mm:ss} – {last:HH:mm:ss}");
   }



   /// <summary>Draws horizontal guide lines with left temperature labels and right battery % labels.</summary>
   private void DrawGridLines(double width)
   {
      foreach(double fraction in new[] { 0.0, 0.5, 1.0 })
      {
         double y = PlotHeight - (fraction * PlotHeight);
         _plotCanvas.Children.Add(new Line { X1 = 0, Y1 = y, X2 = width, Y2 = y, Stroke = s_gridBrush, StrokeThickness = 1 });

         double celsius = MinTempCelsius + (fraction * (MaxTempCelsius - MinTempCelsius));
         string tempLabelText = EmberProtocolCodec.FormatTemperature(celsius, _unit, includeDecimal: false);
         var leftLabel = new TextBlock { Text = tempLabelText, FontSize = 10, Foreground = s_labelBrush };
         Canvas.SetLeft(leftLabel, 2);
         Canvas.SetTop(leftLabel, Math.Clamp(y - 12, 0, PlotHeight - 14));
         _plotCanvas.Children.Add(leftLabel);

         string batteryLabelText = string.Create(CultureInfo.InvariantCulture, $"{(int)Math.Round(fraction * 100)}%");
         var rightLabel = new TextBlock { Text = batteryLabelText, FontSize = 10, Foreground = s_batteryBrush, Opacity = 0.8 };
         Canvas.SetLeft(rightLabel, Math.Max(40, width - 30));
         Canvas.SetTop(rightLabel, Math.Clamp(y - 12, 0, PlotHeight - 14));
         _plotCanvas.Children.Add(rightLabel);
      }
   }



   /// <summary>Plots one normalized [0..1] series across the canvas width.</summary>
   private void DrawSeries(double width, Func<MugTelemetrySample, double?> selector, Brush brush, double thickness, bool dashed)
   {
      var points = new PointCollection();
      int count = _samples.Count;

      for(int index = 0; index < count; index++)
      {
         double? normalized = selector(_samples[index]);
         if(normalized is null)
         {
            FlushSegment(points, brush, thickness, dashed);
            points = new PointCollection();
            continue;
         }

         double x = count == 1 ? width / 2.0 : (index / (double)(count - 1)) * width;
         double y = PlotHeight - (Math.Clamp(normalized.Value, 0.0, 1.0) * PlotHeight);
         points.Add(new Point(x, y));
      }

      FlushSegment(points, brush, thickness, dashed);
   }



   /// <summary>Adds a dot or polyline segment to the plot canvas.</summary>
   private void FlushSegment(PointCollection points, Brush brush, double thickness, bool dashed)
   {
      if(points.Count == 1)
      {
         Point point = points[0];
         var dot = new Ellipse { Width = 5, Height = 5, Fill = brush };
         Canvas.SetLeft(dot, point.X - 2.5);
         Canvas.SetTop(dot, point.Y - 2.5);
         _plotCanvas.Children.Add(dot);
      }
      else if(points.Count > 1)
      {
         var polyline = new Polyline { Points = points, Stroke = brush, StrokeThickness = thickness };
         if(dashed)
         {
            polyline.StrokeDashArray = [4, 3];
         }

         _plotCanvas.Children.Add(polyline);
      }
   }



   /// <summary>Maps a Celsius temperature into [0..1] across the chart vertical range.</summary>
   private static double? NormalizeTemp(double? celsius)
      => celsius is { } value
         ? Math.Clamp((value - MinTempCelsius) / (MaxTempCelsius - MinTempCelsius), 0.0, 1.0)
         : null;
}
