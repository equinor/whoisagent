using System.Globalization;
using AgenticLab.Web.Pvt;
using Microsoft.AspNetCore.Components;

namespace AgenticLab.Web.Components.Pages;

/// <summary>Stepwise, synthetic PVT experiments with local-only presentation state.</summary>
public partial class PvtDemo
{
    /// <summary>The experiment identifier in a bookmarkable collection URL.</summary>
    [Parameter] public string? ExperimentId { get; set; }

    private PvtExperiment? _experiment;
    private string? _selectedId;
    private int _stepIndex;

    private PvtSnapshot Current => _experiment!.Steps[_stepIndex];
    private IReadOnlyList<PvtSnapshot> CompletedMeasurements =>
        _experiment!.Steps.Take(_stepIndex + 1).Where(s => s.IsMeasurement).ToArray();
    private PvtSnapshot LastMeasurement => CompletedMeasurements[^1];
    private string NextAction => _stepIndex == _experiment!.Steps.Count - 1
        ? "Experiment complete"
        : _experiment.Steps[_stepIndex + 1].Action;
    private double SampleHeight => Current.CellVolume * 110;
    private double SampleTop => 302 - SampleHeight;
    private double LiquidHeight => Current.LiquidVolume * 110;
    private double LiquidTop => 302 - LiquidHeight;
    private double TransferY => SampleTop + Math.Min(Current.GasVolume * 55, 28);
    private string TransferPath => $"M272 {F(TransferY)} H348";
    private string TransferArrow => Current.Operation == PvtOperation.Inject
        ? $"M300 {F(TransferY - 5)} L292 {F(TransferY)} L300 {F(TransferY + 5)}"
        : $"M335 {F(TransferY - 5)} L343 {F(TransferY)} L335 {F(TransferY + 5)}";
    private string TransferLabel => Current.Operation switch
    {
        PvtOperation.Inject => "GAS IN",
        PvtOperation.Withdraw => "GAS OUT",
        _ => "CLOSED",
    };
    private string TransferAmount
    {
        get
        {
            if (_stepIndex == 0)
                return "no transfer";
            var previous = _experiment!.Steps[_stepIndex - 1];
            var amount = Current.Operation == PvtOperation.Inject
                ? Current.MolesAdded - previous.MolesAdded
                : Current.MolesRemoved - previous.MolesRemoved;
            return amount > 0 ? $"{F(amount, "0")} mole units" : "no transfer";
        }
    }
    private string CellDescription =>
        $"{Current.Phase}. Pressure {F(Current.PressurePsia)} psia, temperature {F(Current.TemperatureC)} degrees Celsius. " +
        $"Cell volume {F(Current.CellVolume, "0.000")} times reference volume. {TransferLabel}: {TransferAmount}.";
    private string ChartDescription =>
        $"{_experiment!.PlotTitle}. {CompletedMeasurements.Count} recorded synthetic points. " +
        $"Last recorded: {F(LastMeasurement.PlotY, _experiment.ResultFormat)} {_experiment.ResultUnit}. " +
        "The dashed line previews the full illustrative series. The observations table contains the recorded values.";

    /// <inheritdoc />
    protected override void OnParametersSet()
    {
        var id = ExperimentId ?? "cvd";
        if (id != _selectedId)
        {
            _selectedId = id;
            _experiment = PvtExperiments.Find(id);
            _stepIndex = 0;
        }
    }

    private void Reset() => _stepIndex = 0;
    private void Previous() => _stepIndex = Math.Max(0, _stepIndex - 1);
    private void Next() => _stepIndex = Math.Min(_experiment!.Steps.Count - 1, _stepIndex + 1);
    private double ChartX(double value) => 68 + value / _experiment!.XMaximum * 362;
    private double ChartY(double value) => 286 - value / _experiment!.YMaximum * 260;
    private string PlotPoints(IReadOnlyList<PvtSnapshot> points) =>
        string.Join(" ", points.Select(p => $"{F(ChartX(p.PlotX))},{F(ChartY(p.PlotY))}"));
    private static string F(double value, string format = "0.0") => value.ToString(format, CultureInfo.InvariantCulture);
    private int XIntervals => _experiment!.Id == "separator" ? 3 : 4;
    private static string AxisNumber(double value) => F(value, "0.##");
}
