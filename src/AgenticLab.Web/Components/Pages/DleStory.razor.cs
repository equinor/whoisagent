using System.Globalization;
using AgenticLab.Web.Pvt;

namespace AgenticLab.Web.Components.Pages;

/// <summary>
/// Guided DLE tour for newcomers: one short line per step, a highlight on the part of the drawing it talks about,
/// and Next/Back controlled by the reader. Rendering reads only <see cref="DleStoryModel.StateAt"/>; the shared
/// <see cref="Shared.StoryTourPage"/> clock runs only on a moving step.
/// </summary>
public partial class DleStory
{
    // The bore is constant, so fluid heights are proportional to volume relative to the bubble-point oil.
    private const double CellBottomY = 384;
    private const double PxPerVob = 180;
    private const double PistonThickness = 14;
    private const double CellCenterX = 320;
    private const double GaugeX = 112, GaugeY = 112, GaugeMaxPsia = 4000;
    private const double FlaskNeckX = 530, FlaskNeckTopY = 168, FlaskDotSpacing = 6.2;
    private const int GridColumns = 10, GridRows = 10;
    private const double GridSpacingX = 12.4;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly IReadOnlyList<(string Group, IReadOnlyList<DleStoryScene> Scenes)> Chapters =
        DleStoryModel.Scenes.GroupBy(scene => scene.Group)
            .Select(group => (group.Key, (IReadOnlyList<DleStoryScene>)group.ToArray())).ToArray();
    private static readonly IReadOnlyList<string> ChapterNames = Chapters.Select(chapter => chapter.Group).ToArray();
    private static readonly (double X, double Y)[] RockGrains = BuildGrains();
    private static readonly (double X, double Y)[] RockPores = BuildPores();
    private static readonly int[] DotSlots = BuildDotSlots();

    protected override int StepCount => DleStoryModel.Steps.Count;
    protected override double MotionSeconds => DleStoryModel.MotionSeconds;
    protected override bool StepMoves(int stepIndex) => DleStoryModel.Steps[stepIndex].Moves;

    private DleTourStep Step => DleStoryModel.Steps[StepIndex];
    private DleStoryScene Scene => Step.Scene;
    private double Progress => DleStoryModel.ProgressAt(StepIndex, EffectiveMotionFraction);
    private DleStoryState State => DleStoryModel.StateAt(Scene.Index, Progress);
    private DleFocus Focus => Step.Cue.Focus;
    private int ChapterIndex => ChapterOf(Scene);
    private IReadOnlyList<string>? SubSteps => Chapters[ChapterIndex].Scenes.Count > 1
        ? Chapters[ChapterIndex].Scenes.Select((part, index) => $"{index + 1}. {SubStepLabel(part)}").ToArray()
        : null;
    private int CurrentSubStep => Scene.Index - Chapters[ChapterIndex].Scenes[0].Index;
    private string SubStepsLabel => Scene.Stage > 0 ? $"Parts of step {Scene.Stage}" : $"Parts of: {Scene.Group.ToLowerInvariant()}";
    private bool BodVisible => DleStoryModel.BodVisibleAt(StepIndex);
    private bool ShowReservoir => Scene.Phase is DleStoryPhase.Intro or DleStoryPhase.Summary;
    private bool CanReplayMotion => Scene.MotionCue is { } motion && Step.CueIndex >= motion && !ReducedMotion;
    private string ChapterLabel => Scene.Stage > 0 ? $"Step {Scene.Stage} of {DleStoryModel.StageCount}" : Scene.Group;
    private string FocusLabel => Focus switch
    {
        DleFocus.Rock => "the rock",
        DleFocus.Soda => "the soda bottle",
        DleFocus.Sample => "the sample on its way to the lab",
        DleFocus.Cell => "the lab cell",
        DleFocus.Gauge => "the pressure gauge",
        DleFocus.Thermometer => "the thermometer",
        DleFocus.Valve => "the valve on the piston",
        DleFocus.Piston => "the piston",
        DleFocus.Bubble => State.FreeDots == 0 ? "the oil" : "the bubbles in the oil",
        DleFocus.Liquid => "the oil",
        DleFocus.GasCap => "the gas on top",
        DleFocus.Flask => "the flask",
        DleFocus.Material => "the material bar",
        DleFocus.Ruler => "the ruler beside the oil",
        DleFocus.Graph => "the graph",
        _ => "",
    };

    // Cell geometry derived from the state. Free gas splits into a cap on top and bubbles still inside the oil.
    private double FluidTopY => CellBottomY - State.CellVolume * PxPerVob;
    private double CapBottomY => FluidTopY + State.GasCapVolume * PxPerVob;
    private double CapHeight => CapBottomY - FluidTopY;
    private double OilTopY => CellBottomY - State.LiquidVolume * PxPerVob;
    private double PistonTopY => FluidTopY - PistonThickness;
    private static double StartY => CellBottomY - PxPerVob;
    private static double ResidualY => CellBottomY - DleStoryModel.ResidualOilVolume * PxPerVob;
    private double NeedleAngle => -135 + Math.Clamp(State.PressurePsia / GaugeMaxPsia, 0, 1) * 270;
    private double ThermoFillHeight => 10 + Math.Clamp(State.TemperatureC / DleStoryModel.TemperatureC, 0, 1) * 48;
    private string HosePath
    {
        get
        {
            var start = PistonTopY - 23;
            return $"M372 {F(start)} C372 {F(start - 46)} {F(FlaskNeckX)} {F(Math.Min(start - 46, 110))} {F(FlaskNeckX)} {F(FlaskNeckTopY)}";
        }
    }

    // Motion cues (arrows, fizz, flowing hose) appear only while a moving step is actually playing.
    private bool IsExpanding => Scene.Phase == DleStoryPhase.Expand && Moving;
    private bool IsSettling => Scene.Phase == DleStoryPhase.Settle && Moving;
    private bool IsWithdrawing => Scene.Phase == DleStoryPhase.Withdraw && Moving;
    private bool IsVenting => Scene.Phase == DleStoryPhase.LastStep && Moving;
    private bool IsCooling => Scene.Phase == DleStoryPhase.Cool && Moving;
    private bool ThermometerLocked => Scene.Phase is not (DleStoryPhase.Cool or DleStoryPhase.Summary);
    private bool ShowRuler => Scene.Phase is DleStoryPhase.Record or DleStoryPhase.Cool or DleStoryPhase.Summary ||
        (Scene.Phase == DleStoryPhase.LastStep && Progress >= 1);
    private bool ShowLabCheck => Focus == DleFocus.Flask && Scene.Phase is DleStoryPhase.Record or DleStoryPhase.Summary;
    private string ValveText => State.ValveOpen ? "valve open" : "valve closed";
    private string TemperatureText => F(State.TemperatureC, State.TemperatureC > DleStoryModel.TemperatureC - .05 ? "0" : "0.0");
    private string PressureText => State.PressurePsia < 100 ? F(State.PressurePsia, "0.0") : State.PressurePsia.ToString("N0", Inv);
    private string PressureNote => Scene.Phase switch
    {
        DleStoryPhase.Expand when Moving => "falling",
        DleStoryPhase.LastStep when Moving => "falling slowly",
        DleStoryPhase.Withdraw => "holding steady",
        _ => "steady",
    };

    // Highlight boxes in the cell drawing's 640 × 430 coordinates; rock, sample and soda live in the reservoir strip.
    private (double X, double Y, double Width, double Height)? CellSpotlight => Focus switch
    {
        DleFocus.Gauge => (38, 18, 148, 206),
        DleFocus.Thermometer => (62, 232, 136, 120),
        DleFocus.Material => (30, 358, 172, 62),
        DleFocus.Cell => (234, 30, 172, 372),
        DleFocus.Valve => (354, PistonTopY - 34, 36, 36),
        DleFocus.Piston => (240, PistonTopY - 8, 160, 30),
        DleFocus.Flask => (466, 158, 134, 182),
        DleFocus.Bubble or DleFocus.Liquid => (240, CapBottomY - 6, 160, CellBottomY - CapBottomY + 12),
        DleFocus.GasCap => (240, FluidTopY - 4, 160, Math.Max(20, CapHeight + 8)),
        DleFocus.Ruler => (390, OilTopY - 24, 76, CellBottomY - OilTopY + 30),
        _ => null,
    };

    private (double X, double Y, double Width, double Height)? ReservoirSpotlight => Focus switch
    {
        DleFocus.Rock => (8, 4, 250, 114),
        DleFocus.Sample => (250, 12, 194, 94),
        DleFocus.Soda => (452, 8, 184, 100),
        _ => null,
    };

    private string CellDescription =>
        $"{Scene.Title}. Pressure {PressureText} psia, temperature {TemperatureText} °C. " +
        $"Cell size {F(State.CellVolume, "0.00")} times the starting oil. Oil {F(State.LiquidVolume, "0.00")}, free gas {F(State.GasVolume, "0.00")}. " +
        $"The {ValveText}. Of 100 units, {State.UnitsInCell:0} are in the cell ({State.FreeDots} as free gas, {State.DissolvedDots} as gas dissolved in the oil) " +
        $"and {State.RemovedDots} are in the flask.";
    private string GraphDescription =>
        $"Oil size against pressure with {State.RecordedPoints.Count} recorded points: " +
        string.Join("; ", State.RecordedPoints.Select(p => $"{PsiaText(p.PressurePsia)} psia, {F(p.OilVolume, "0.00")}" +
            (BodVisible ? $" (Bod {F(p.Bod, "0.00")})" : ""))) +
        (State.ResidualMeasured ? $". Residual oil at 60 °F: {F(DleStoryModel.ResidualOilVolume, "0.00")}." : ".");

    private void GoToScene(int sceneIndex) => GoToStep(DleStoryModel.FirstStepOf(sceneIndex));
    private void GoToChapter(int chapter) => GoToScene(Chapters[chapter].Scenes[0].Index);
    private void GoToSubStep(int part) => GoToScene(Chapters[ChapterIndex].Scenes[part].Index);

    private void ReplayMotion()
    {
        if (Scene.MotionCue is { } motion)
            GoToStep(DleStoryModel.FirstStepOf(Scene.Index) + motion);
    }

    private static int ChapterOf(DleStoryScene scene)
    {
        for (var index = 0; index < Chapters.Count; index++)
        {
            if (Chapters[index].Group == scene.Group)
                return index;
        }

        return 0;
    }

    private static string SubStepLabel(DleStoryScene scene) => scene.Phase switch
    {
        DleStoryPhase.Expand => "More room",
        DleStoryPhase.Settle => "Rest",
        DleStoryPhase.Withdraw => "All gas out",
        DleStoryPhase.Record => "Write it down",
        DleStoryPhase.LastStep => "Down to air pressure",
        DleStoryPhase.Cool => "Cool down",
        _ => scene.Title,
    };

    // Molecule layer: one dot per unit. Every dot keeps a stable key, so it glides instead of jumping. Oil and
    // dissolved gas share a 10 × 10 grid in the oil. Gas dots leave in key order: a freed dot gets a bubble ring
    // where it was dissolved, rises to the gas cap as the cell settles, then moves to the flask through the valve.
    private IEnumerable<(int Key, double X, double Y, bool Gas)> CellDots()
    {
        var removed = State.RemovedDots;
        var outOfOil = removed + State.FreeDots;
        for (var key = 0; key < DleStoryModel.OilDots + DleStoryModel.GasDots; key++)
        {
            var gasIndex = key - DleStoryModel.OilDots;
            if (gasIndex >= 0 && gasIndex < removed)
                continue;
            var slot = SlotPosition(DotSlots[key]);
            if (gasIndex < 0 || gasIndex >= outOfOil)
            {
                yield return (key, slot.X, slot.Y, gasIndex >= 0);
                continue;
            }

            var cap = CapPosition(key);
            yield return (key, slot.X + (cap.X - slot.X) * State.Settle, slot.Y + (cap.Y - slot.Y) * State.Settle, true);
        }
    }

    // Bubbles: free gas that has not yet reached the cap. They fade as they arrive.
    private IEnumerable<(int Key, double X, double Y, double Opacity)> Bubbles()
    {
        if (State.Settle >= 1)
            yield break;
        var removed = State.RemovedDots;
        for (var gasIndex = removed; gasIndex < removed + State.FreeDots; gasIndex++)
        {
            var key = DleStoryModel.OilDots + gasIndex;
            var slot = SlotPosition(DotSlots[key]);
            var cap = CapPosition(key);
            yield return (key, slot.X + (cap.X - slot.X) * State.Settle, slot.Y + (cap.Y - slot.Y) * State.Settle, 1 - State.Settle);
        }
    }

    // Collected gas packs from the flask's bottom up, in centred rows that follow its sloping sides.
    private IEnumerable<(double X, double Y)> FlaskDots()
    {
        var total = State.RemovedDots;
        var placed = 0;
        for (var row = 0; placed < total && row < 20; row++)
        {
            var y = 285 - row * FlaskDotSpacing;
            var width = y < 205 ? 24 : 24 + 80 * (y - 205) / 85;
            var count = Math.Min((int)Math.Floor((width - 12) / FlaskDotSpacing) + 1, total - placed);
            for (var column = 0; column < count; column++, placed++)
                yield return (FlaskNeckX + (column - (count - 1) / 2.0) * FlaskDotSpacing, y);
        }
    }

    private double FlaskFillHeight => State.RemovedUnits / DleStoryModel.InitialGasUnits * 92;

    private (double X, double Y) SlotPosition(int slot)
    {
        var row = slot / GridColumns;
        var column = slot % GridColumns;
        var height = Math.Max(20, CellBottomY - CapBottomY);
        return (CellCenterX + (column - (GridColumns - 1) / 2.0) * GridSpacingX,
            CellBottomY - (row + .5) * height / GridRows);
    }

    private (double X, double Y) CapPosition(int key)
    {
        var height = Math.Max(12, CapHeight);
        return (259 + Fraction(.5 + key * .6180339887) * 122, FluidTopY + 6 + Fraction(.5 + key * .4142135624) * (height - 12));
    }

    private static double Fraction(double value) => value - Math.Floor(value);

    // Slot per dot key: gas takes 47 cells of a checkerboard, visited in a stride-17 order so the gas that leaves
    // first comes from all over the oil; oil keys take the other cells, including the last three checkerboard cells.
    private static int[] BuildDotSlots()
    {
        var oilSlots = new List<int>();
        var gasSlots = new List<int>();
        for (var slot = 0; slot < GridColumns * GridRows; slot++)
        {
            var isGasCell = (slot % GridColumns + slot / GridColumns) % 2 == 1 && gasSlots.Count < DleStoryModel.GasDots;
            (isGasCell ? gasSlots : oilSlots).Add(slot);
        }

        var slots = new int[DleStoryModel.OilDots + DleStoryModel.GasDots];
        for (var key = 0; key < DleStoryModel.OilDots; key++)
            slots[key] = oilSlots[key];
        for (var gas = 0; gas < DleStoryModel.GasDots; gas++)
            slots[DleStoryModel.OilDots + gas] = gasSlots[gas * 17 % DleStoryModel.GasDots];
        return slots;
    }

    private static (double X, double Y) GaugePoint(double angleDegrees, double radius)
    {
        var radians = angleDegrees * Math.PI / 180;
        return (GaugeX + radius * Math.Sin(radians), GaugeY - radius * Math.Cos(radians));
    }

    // Graph: pressure on x (0–3,000 psia, the test moves right to left), oil size on y (0.5–1.1 × the starting oil).
    // The Bod scale on the right is the same axis divided by the residual oil volume.
    private static double GraphX(double psia) => 46 + psia / 3000 * 232;
    private static double GraphY(double oilVolume) => 176 - (oilVolume - .5) / .6 * 150;
    private static double BodY(double bod) => GraphY(bod * DleStoryModel.ResidualOilVolume);
    private string RecordedPolyline => string.Join(" ",
        State.RecordedPoints.Select(p => $"{F(GraphX(p.PressurePsia))},{F(GraphY(p.OilVolume))}"));
    private bool ShowLiveMarker =>
        Scene.Phase is DleStoryPhase.Expand or DleStoryPhase.Settle or DleStoryPhase.Withdraw ||
        (Scene.Phase == DleStoryPhase.LastStep && Progress < 1);
    private double LiveLabelX => GraphX(State.PressurePsia) > 170 ? GraphX(State.PressurePsia) - 9 : GraphX(State.PressurePsia) + 9;
    private string LiveLabelAnchor => GraphX(State.PressurePsia) > 170 ? "end" : "start";

    private static string PsiaText(double psia) => psia < 100 ? F(psia, "0.0") : psia.ToString("N0", Inv);

    private static (double X, double Y)[] BuildGrains()
    {
        var grains = new List<(double, double)>();
        for (var row = 0; row < 3; row++)
            for (var column = 0; column < 8; column++)
                grains.Add((32 + column * 28 + (row % 2 == 0 ? 0 : 3), 30 + row * 28));
        return [.. grains];
    }

    private static (double X, double Y)[] BuildPores()
    {
        var pores = new List<(double, double)>();
        for (var row = 0; row < 2; row++)
            for (var column = 0; column < 7; column++)
                pores.Add((47.5 + column * 28, 44 + row * 28));
        return [.. pores];
    }

    private static string F(double value, string format = "0.0") => value.ToString(format, Inv);
}
