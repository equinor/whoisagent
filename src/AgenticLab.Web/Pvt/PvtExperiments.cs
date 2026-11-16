namespace AgenticLab.Web.Pvt;

internal enum PvtOperation { Initial, Expand, Withdraw, Inject, Compress, Measure }

// Volumes use the initial cell volume; mole amounts use an initial charge of 100.
// These authored teaching states are not flash calculations or an equation of state.
internal sealed record PvtSnapshot(
    string Action, string Explanation, PvtOperation Operation,
    double PressurePsia, double TemperatureC, double CellVolume, double LiquidVolume,
    double MolesRemoved, double MolesAdded, string Phase, bool IsMeasurement,
    double PlotX, double PlotY)
{
    internal double MolesRemaining => 100 + MolesAdded - MolesRemoved;
    internal double GasVolume => CellVolume - LiquidVolume;
}

internal sealed record PvtExperiment(
    string Id, string ShortName, string Name, string Thesis, string Summary,
    string Boundary, string PlotTitle, string XLabel, string YLabel,
    double XMaximum, double YMaximum, string ResultFormat, string ResultUnit,
    string CellCaption, string ResultCaption,
    string Fixed, string Changed, string Measured, string SourceUrl,
    IReadOnlyList<PvtSnapshot> Steps)
{
    internal IReadOnlyList<PvtSnapshot> Measurements => Steps.Where(s => s.IsMeasurement).ToArray();
}

internal static class PvtExperiments
{
    private const string Wiki = "https://wiki.whitson.com/phase_behavior/pvt_exp/";

    /// <summary>
    /// Injection-gas moles (per 100 initial oil moles) per psia per Vref at 90 °C, i.e. Vref/(Z·R·T)
    /// for Z ≈ 0.9 and an oil molar density near 8,500 mol/m³. Makes injected volume ∝ Δn / P.
    /// </summary>
    internal const double InjectionGasMolesPerPsiVref = 0.03;

    /// <summary>Illustrative isothermal compressibility of the swollen, gas-rich oil above saturation.</summary>
    internal const double SwollenOilCompressibilityPerPsi = 0.000025;

    internal static IReadOnlyList<PvtExperiment> All { get; } =
    [
        CreateCvd(), CreateDle(), CreateSeparator(), CreateSwelling(),
    ];

    internal static PvtExperiment? Find(string id) =>
        All.FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.Ordinal));

    private static PvtExperiment CreateCvd()
    {
        List<PvtSnapshot> steps =
        [
            new("Start at the dew point",
                "The gas-condensate sample occupies the reference volume at its illustrative dew point. No finite liquid volume has formed yet.",
                PvtOperation.Initial, 4000, 90, 1, 0, 0, 0, "Dew point", true, 4000, 0),
        ];
        double removed = 0;
        // Removed moles follow Δn ∝ P·ΔVgas/Z with the dew-point charge (100 mol in Vref at 4,000 psia)
        // as calibration. Implied Zd/Z ≈ 1.11, 1.11, 1.05, 1.00: gas Z dips at mid pressure, then rises.
        (double Pressure, double ExpandedVolume, double Liquid, double Removed)[] stages =
        [
            (3200, 1.18, .08, 16), (2400, 1.30, .15, 36),
            (1600, 1.50, .12, 57), (800, 1.90, .06, 75),
        ];
        foreach (var stage in stages)
        {
            steps.Add(new($"Expand to {stage.Pressure:N0} psia",
                "Expand the closed cell at constant temperature. Condensate forms below the dew point; nothing has left during this expansion.",
                PvtOperation.Expand, stage.Pressure, 90, stage.ExpandedVolume, stage.Liquid,
                removed, 0, "Gas + condensate", false, stage.Pressure, stage.Liquid * 100));
            removed = stage.Removed;
            steps.Add(new("Withdraw gas to the reference volume",
                "Remove only enough equilibrium gas to return to Vref, holding pressure constant. Record liquid dropout as a percentage of Vref. Gas remains in the cell.",
                PvtOperation.Withdraw, stage.Pressure, 90, 1, stage.Liquid,
                removed, 0, "Gas + condensate", true, stage.Pressure, stage.Liquid * 100));
        }

        return new("cvd", "CVD", "Constant volume depletion",
            "Let the gas go.\nKeep the reference volume.",
            "A gas-condensate sample expands, then gives up just enough gas to return to its starting volume. Follow the condensate left behind at each pressure.",
            "Gas leaves / temperature fixed",
            "Liquid dropout", "Pressure (psia)", "Liquid / Vref (%)",
            4000, 20, "0.0", "% of Vref",
            "The dashed line marks Vref. Expansion raises the piston; gas withdrawal returns it to that same line.",
            "Record dropout after restoring Vref. This synthetic curve rises, peaks, then falls as liquid re-vaporizes; the shape is fluid-dependent.",
            "Temperature and the volume at the end of each withdrawal.",
            "Pressure, remaining amount and overall composition as gas is removed.",
            "Liquid dropout; laboratories also analyse the produced gas.",
            Wiki + "CVD/", steps.AsReadOnly());
    }

    private static PvtExperiment CreateDle()
    {
        List<PvtSnapshot> steps =
        [
            new("Start at the bubble point",
                "Begin with saturated oil at the test temperature. All of the original sample is still in the cell.",
                PvtOperation.Initial, 3000, 90, 1, 1, 0, 0, "Bubble point", true, 3000, 1),
        ];
        double removed = 0;
        (double Pressure, double ExpandedVolume, double Liquid, double Removed)[] stages =
        [
            (2400, 1.12, .94, 8), (1800, 1.20, .86, 18),
            (1200, 1.35, .77, 30), (600, 1.55, .69, 40),
        ];
        foreach (var stage in stages)
        {
            steps.Add(new($"Expand to {stage.Pressure:N0} psia",
                "Lower pressure at the same temperature. Free gas appears above the remaining oil; the cell is closed during this step.",
                PvtOperation.Expand, stage.Pressure, 90, stage.ExpandedVolume, stage.Liquid,
                removed, 0, "Oil + free gas", false, stage.Pressure, stage.Liquid));
            removed = stage.Removed;
            steps.Add(new("Remove all free gas",
                "Withdraw the whole free-gas phase while holding pressure constant. The piston follows the liquid surface; there is no fixed final cell volume.",
                PvtOperation.Withdraw, stage.Pressure, 90, stage.Liquid, stage.Liquid,
                removed, 0, "Saturated oil", true, stage.Pressure, stage.Liquid));
        }

        return new("dle", "DLE", "Differential liberation",
            "Remove every gas phase.\nFollow the oil that remains.",
            "Pressure falls in steps at one temperature. At each step all free gas is removed, changing the sample carried into the next stage.",
            "All free gas leaves / temperature fixed",
            "Residual liquid volume", "Pressure (psia)", "Liquid / initial oil volume",
            3000, 1.1, "0.000", "V / Vinitial",
            "Unlike CVD, the piston follows the residual oil. All free gas leaves at each withdrawal.",
            "This is liquid volume relative to the starting oil, not oil formation volume factor. FVF needs a specified reference-oil volume.",
            "The reservoir test temperature throughout these depletion stages.",
            "Pressure, cell volume, remaining amount and overall composition.",
            "Residual liquid volume; real tests also report gas properties, GOR and oil viscosity.",
            Wiki + "DLE/", steps.AsReadOnly());
    }

    private static PvtExperiment CreateSeparator()
    {
        List<PvtSnapshot> steps =
        [
            new("Load reservoir fluid",
                "Start with a single-phase oil sample at reservoir pressure and temperature.",
                PvtOperation.Initial, 5000, 110, 1, 1, 0, 0, "Single-phase oil", true, 0, 1),
        ];
        double removed = 0;
        // Most solution gas leaves at the first (highest-pressure) stage; the stock tank vents only a
        // little. Δn / (P·ΔVgas / T) stays within ~7% across stages (Z ≈ 0.93 at 700 psia).
        (string Name, double Pressure, double Temperature, double Expanded, double Liquid, double Removed)[] stages =
        [
            ("First separator", 700, 60, 1.90, .86, 38),
            ("Second separator", 150, 35, 1.80, .81, 46),
            ("Stock tank", 14.7, 15.6, 2.00, .79, 47),
        ];
        for (var index = 0; index < stages.Length; index++)
        {
            var stage = stages[index];
            steps.Add(new($"Flash at the {stage.Name.ToLowerInvariant()} conditions",
                "Set both pressure and temperature, then allow liquid and gas to equilibrate. The remaining liquid is what proceeds to the next separator stage.",
                PvtOperation.Expand, stage.Pressure, stage.Temperature, stage.Expanded, stage.Liquid,
                removed, 0, "Oil + free gas", false, index + 1, stage.Liquid));
            removed = stage.Removed;
            steps.Add(new($"Separate gas / {stage.Name.ToLowerInvariant()}",
                "Remove all free gas at the stage pressure and temperature. Record the liquid yield before continuing with that liquid alone.",
                PvtOperation.Withdraw, stage.Pressure, stage.Temperature, stage.Liquid, stage.Liquid,
                removed, 0, index == stages.Length - 1 ? "Stock-tank oil" : "Separated oil",
                true, index + 1, stage.Liquid));
        }

        return new("separator", "MSST", "Multi-stage separator test",
            "From reservoir conditions\nto the stock tank.",
            "Trace the same oil through a separator train. Pressure and temperature change together, and each stage removes its own gas.",
            "Gas leaves / temperature changes",
            "Liquid carried forward", "Stage (0 = feed, 3 = stock tank)", "Liquid / initial oil volume",
            3, 1.1, "0.000", "V / Vinitial",
            "One laboratory cell represents successive separator conditions. This is not a continuous-flow process simulator.",
            "Liquid volumes are at each stage's own conditions. They are not standard-condition yields or a separator optimization.",
            "The chosen pressure/temperature schedule and the liquid passed between stages.",
            "Both pressure and temperature; remaining composition after each gas separation.",
            "Stage liquid volumes; real tests also give separator GOR, FVF and densities.",
            Wiki + "lab_MSS/", steps.AsReadOnly());
    }

    private static PvtExperiment CreateSwelling()
    {
        List<PvtSnapshot> steps =
        [
            new("Measure the original oil",
                "The original oil has an illustrative bubble point of 3,000 psia. Added gas is measured relative to the initial oil moles, not as a fraction of total mixture moles.",
                PvtOperation.Initial, 3000, 90, 1, 1, 0, 0, "Bubble point", true, 0, 3000),
        ];
        double previousPressure = 3000, previousLiquid = 1, previousAdded = 0;
        (double Added, double Saturation, double SwollenVolume)[] stages =
        [
            (10, 3400, 1.08), (25, 3900, 1.19), (50, 4400, 1.31),
        ];
        foreach (var stage in stages)
        {
            var injectedGasVolume = (stage.Added - previousAdded) / (InjectionGasMolesPerPsiVref * previousPressure);
            var compressedVolume = stage.SwollenVolume * Math.Exp(-SwollenOilCompressibilityPerPsi * (6000 - stage.Saturation));
            steps.Add(new("Add an increment of injection gas",
                "Add gas to the retained sample. No material is withdrawn. The gas charge changes the overall composition before the next saturation measurement.",
                PvtOperation.Inject, previousPressure, 90, previousLiquid + injectedGasVolume, previousLiquid,
                0, stage.Added, "Oil + injected gas", false, stage.Added, stage.Saturation));
            steps.Add(new("Pressurize and mix",
                "Raise pressure above the new saturation pressure and mix until the illustrative sample is single phase. Added gas is now part of the retained mixture.",
                PvtOperation.Compress, 6000, 90, compressedVolume, compressedVolume,
                0, stage.Added, "Single-phase mixture", false, stage.Added, stage.Saturation));
            steps.Add(new("Run a CCE to find saturation",
                "Expand the closed mixture at constant temperature until an incipient gas phase is detected. Record this mixture's saturation pressure, then repeat with another gas increment.",
                PvtOperation.Measure, stage.Saturation, 90, stage.SwollenVolume, stage.SwollenVolume,
                0, stage.Added, "Bubble point", true, stage.Added, stage.Saturation));
            previousPressure = stage.Saturation;
            previousLiquid = stage.SwollenVolume;
            previousAdded = stage.Added;
        }

        return new("swelling", "Swell", "Swelling test",
            "Add gas. Change the mixture.\nFind saturation again.",
            "Each gas increment creates a new mixture. Pressurize and mix it, then use a CCE to locate its saturation pressure before adding more gas.",
            "Gas enters / nothing leaves",
            "Saturation versus gas added", "Added gas / initial oil moles (%)", "Saturation pressure (psia)",
            50, 5000, "0", "psia",
            "The inlet marks gas addition. The piston then compresses the mixture before a closed-cell CCE locates saturation.",
            "Only completed CCE measurements enter this plot. This example stays on a bubble-point branch; it does not establish miscibility or MMP.",
            "Test temperature and the original oil charge.",
            "Added gas amount, overall composition, saturation pressure and swollen volume.",
            "Saturation pressure and type for each mixture; a real series can also cross to a dew-point branch.",
            Wiki + "swell_test/", steps.AsReadOnly());
    }
}
