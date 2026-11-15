namespace AgenticLab.Web.Pvt;

/// <summary>
/// Illustrative black-oil CCE: constant isothermal compressibility above the bubble point and a
/// linear Standing Y-function below it. Parameters are plausible, not fitted to a fluid.
/// </summary>
internal static class CceExperimentModel
{
    internal const double BubblePointPsi = 3000;
    internal const double MinimumPressurePsi = 1000;
    internal const double MaximumPressurePsi = 5000;
    internal const double MinimumRelativeVolume = 0.976;
    internal const double MaximumRelativeVolume = 2.0;

    // Chosen so V(5000 psi) = 0.976 exactly: co ≈ 1.21e-5 1/psi, typical for undersaturated oil.
    private static readonly double UndersaturatedCompressibilityPerPsi =
        -Math.Log(MinimumRelativeVolume) / (MaximumPressurePsi - BubblePointPsi);

    // Y = (Pb - P) / (P (V/Vb - 1)) = A + B·P; Y(1000 psi) = 2 gives V/Vb = 2 at the lowest pressure.
    private const double YFunctionIntercept = 1.6;
    private const double YFunctionSlopePerPsi = 0.0004;

    // Illustrative liquid shrinkage below Pb as dissolved gas leaves the oil.
    private const double LiquidShrinkagePerPsi = 0.00007;

    /// <summary>Returns the cell pressure for a total relative volume V/Vb.</summary>
    internal static double PressureAtRelativeVolume(double relativeVolume)
    {
        if (!double.IsFinite(relativeVolume) ||
            relativeVolume < MinimumRelativeVolume ||
            relativeVolume > MaximumRelativeVolume)
        {
            throw new ArgumentOutOfRangeException(nameof(relativeVolume));
        }

        if (relativeVolume <= 1)
            return BubblePointPsi - Math.Log(relativeVolume) / UndersaturatedCompressibilityPerPsi;

        // Pb - P = (V - 1)(A·P + B·P²); positive root written in its cancellation-free form.
        var expansion = relativeVolume - 1;
        var quadratic = YFunctionSlopePerPsi * expansion;
        var linear = YFunctionIntercept * expansion + 1;
        return 2 * BubblePointPsi /
            (linear + Math.Sqrt(linear * linear + 4 * quadratic * BubblePointPsi));
    }

    /// <summary>Returns the total relative volume V/Vb at a pressure inside the illustrated range.</summary>
    internal static double RelativeVolumeAtPressure(double pressurePsi)
    {
        if (!double.IsFinite(pressurePsi) ||
            pressurePsi < MinimumPressurePsi ||
            pressurePsi > MaximumPressurePsi)
        {
            throw new ArgumentOutOfRangeException(nameof(pressurePsi));
        }

        if (pressurePsi >= BubblePointPsi)
            return Math.Exp(-UndersaturatedCompressibilityPerPsi * (pressurePsi - BubblePointPsi));

        var y = YFunctionIntercept + YFunctionSlopePerPsi * pressurePsi;
        return 1 + (BubblePointPsi - pressurePsi) / (pressurePsi * y);
    }

    /// <summary>
    /// Returns the liquid volume as a fraction of the bubble-point volume. Equals the total volume in
    /// single phase; below Pb the remaining space is free gas.
    /// </summary>
    internal static double LiquidRelativeVolume(double relativeVolume) =>
        LiquidRelativeVolumeAtPressure(PressureAtRelativeVolume(relativeVolume), relativeVolume);

    /// <summary>Returns the liquid fraction of Vb at a pressure inside the illustrated range.</summary>
    internal static double LiquidRelativeVolumeAtPressure(double pressurePsi) =>
        LiquidRelativeVolumeAtPressure(pressurePsi, RelativeVolumeAtPressure(pressurePsi));

    private static double LiquidRelativeVolumeAtPressure(double pressurePsi, double relativeVolume) =>
        pressurePsi >= BubblePointPsi
            ? relativeVolume
            : 1 - LiquidShrinkagePerPsi * (BubblePointPsi - pressurePsi);
}
