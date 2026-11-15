using System.Globalization;
using System.Text;
using AgenticLab.Web.Pvt;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace AgenticLab.Web.Components.Pages;

/// <summary>Interactive CCE illustration with an optional locally served 3D view.</summary>
public partial class CceDemo : IAsyncDisposable
{
    // Lab CCE steps are pressure-specified; equal 10 psi steps keep the stiff single-phase region
    // usable on the slider while the reported volume changes non-uniformly, as in a real test.
    private const double PsiPerStep = 10;
    private static readonly int StepCount =
        (int)((CceExperimentModel.MaximumPressurePsi - CceExperimentModel.MinimumPressurePsi) / PsiPerStep);
    // SVG px per unit V/Vb; the bore is constant, so fluid column height is proportional to volume.
    private const double PxPerRelativeVolume = 110;
    private const double CellBottomY = 304;
    private const double PistonThickness = 16;
    private static readonly (double X, double Depth, double R)[] EvolvingBubbles =
        [(176, 9, 3), (232, 16, 4), (205, 26, 2.5)];

    private int _expansionStep;
    private ElementReference _threeHost;
    private IJSObjectReference? _threeModule;
    private bool _threeReady;
    private string? _threeError;
    private int? _lastThreeStep;
    [Inject] private IJSRuntime JS { get; set; } = default!;
    [Inject] private ILogger<CceDemo> Logger { get; set; } = default!;

    /// <inheritdoc />
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            try
            {
                _threeModule = await JS.InvokeAsync<IJSObjectReference>("import", "./js/cce-cell.js");
                var step = _expansionStep;
                await _threeModule.InvokeVoidAsync("createCell", _threeHost, RelativeVolume, LiquidVolume);
                _lastThreeStep = step;
                _threeReady = true;
            }
            catch (JSException exception)
            {
                Logger.LogWarning(exception, "Could not initialize the CCE 3D view");
                _threeError = "3D view unavailable. Showing the 2D illustration instead. Check that the Three.js assets are installed and WebGL is enabled.";
            }
            StateHasChanged();
        }
        else if (_threeReady && _lastThreeStep != _expansionStep)
        {
            try
            {
                var step = _expansionStep;
                await _threeModule!.InvokeVoidAsync("setVolume", _threeHost, RelativeVolume, LiquidVolume);
                _lastThreeStep = step;
            }
            catch (JSException exception)
            {
                Logger.LogWarning(exception, "Could not update the CCE 3D view");
                _threeReady = false;
                _threeError = "The 3D view could not be updated. Showing the 2D illustration instead; reload to retry.";
                StateHasChanged();
            }
        }
    }

    private Task RotateAsync(int direction) => UpdateViewAsync("rotateCell", direction);
    private Task ResetViewAsync() => UpdateViewAsync("resetView");

    private async Task UpdateViewAsync(string method, params object?[] arguments)
    {
        if (!_threeReady || _threeModule is null)
            return;

        try
        {
            await _threeModule.InvokeVoidAsync(method, [_threeHost, .. arguments]);
        }
        catch (JSException exception)
        {
            Logger.LogWarning(exception, "Could not update the CCE camera");
            _threeReady = false;
            _threeError = "The 3D view could not be updated. Showing the 2D illustration instead; reload to retry.";
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_threeModule is null)
            return;

        try
        {
            await _threeModule.InvokeVoidAsync("disposeCell", _threeHost);
            await _threeModule.DisposeAsync();
        }
        catch (JSDisconnectedException)
        {
            // The browser has already disconnected.
        }
        catch (JSException exception)
        {
            Logger.LogWarning(exception, "Could not dispose the CCE 3D view");
        }
    }

    private double PressurePsi => CceExperimentModel.MaximumPressurePsi - _expansionStep * PsiPerStep;
    private double RelativeVolume => CceExperimentModel.RelativeVolumeAtPressure(PressurePsi);
    private double LiquidVolume => CceExperimentModel.LiquidRelativeVolumeAtPressure(PressurePsi);
    private bool IsTwoPhase => PressurePsi < CceExperimentModel.BubblePointPsi;
    private bool IsAtBubblePoint => PressurePsi == CceExperimentModel.BubblePointPsi;
    private double FluidTopY => CellBottomY - RelativeVolume * PxPerRelativeVolume;
    private double PistonY => FluidTopY - PistonThickness;
    private double LiquidTopY => CellBottomY - LiquidVolume * PxPerRelativeVolume;
    private static double BubblePointVolumeY => CellBottomY - PxPerRelativeVolume;
    private double CurrentChartX => ChartX(RelativeVolume);
    private string RelativeVolumeText => RelativeVolume.ToString("0.000", CultureInfo.InvariantCulture);
    private string LiquidVolumeText => LiquidVolume.ToString("0.000", CultureInfo.InvariantCulture);
    private string GasVolumeText => (RelativeVolume - LiquidVolume).ToString("0.000", CultureInfo.InvariantCulture);
    private string SliderValueText =>
        $"{PressurePsi.ToString("N0", CultureInfo.InvariantCulture)} psi, relative volume {RelativeVolumeText}";
    private string PhaseLabel => IsTwoPhase ? "Two phase" : IsAtBubblePoint ? "Bubble point" : "Single phase";
    private string PhaseDescription => IsTwoPhase
        ? $"oil with a free-gas cap occupying {GasVolumeText} Vb"
        : IsAtBubblePoint
            ? "saturated liquid at the onset of gas"
        : "a single liquid phase";
    private string PhaseExplanation => IsTwoPhase
        ? "Below saturation pressure, gas leaves solution and collects above the shrinking oil. Free gas is far more compressible, so each pressure step now moves the piston much further."
        : IsAtBubblePoint
            ? "At saturation pressure, the liquid is saturated and the first free gas is incipient."
        : "Above saturation pressure, the liquid is only slightly compressible: a 2,000 psi drop expands it by only about 2.5%.";

    private string CurvePath
    {
        get
        {
            var path = new StringBuilder();
            const int pointCount = 80;
            for (var index = 0; index <= pointCount; index++)
            {
                var pressure = CceExperimentModel.MaximumPressurePsi -
                    (CceExperimentModel.MaximumPressurePsi - CceExperimentModel.MinimumPressurePsi) *
                    index / pointCount;
                path.Append(index == 0 ? 'M' : 'L')
                    .Append(' ')
                    .Append(Svg(ChartX(CceExperimentModel.RelativeVolumeAtPressure(pressure))))
                    .Append(' ')
                    .Append(Svg(ChartY(pressure)))
                    .Append(' ');
            }

            return path.ToString();
        }
    }

    private static readonly double[] VolumeTicks = [1.0, 1.25, 1.5, 1.75, 2.0];

    private static double ChartX(double relativeVolume) =>
        62 + (relativeVolume - 0.95) / (2.05 - 0.95) * (414 - 62);

    private static double ChartY(double pressurePsi) =>
        28 + (CceExperimentModel.MaximumPressurePsi - pressurePsi) /
        (CceExperimentModel.MaximumPressurePsi - CceExperimentModel.MinimumPressurePsi) * (292 - 28);

    private static string Svg(double value) => value.ToString("0.0", CultureInfo.InvariantCulture);

    private void Reset() => _expansionStep = 0;
}
