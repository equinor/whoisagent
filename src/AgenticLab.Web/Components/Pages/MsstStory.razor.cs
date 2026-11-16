using System.Globalization;
using AgenticLab.Web.Pvt;

namespace AgenticLab.Web.Components.Pages;

/// <summary>
/// Guided multi-stage separator test (MSST) tour for newcomers: one short line per step, a highlight on the part of the
/// drawing it talks about, and Next/Back controlled by the reader. Rendering reads only
/// <see cref="MsstStoryModel.StateAt"/>; the shared <see cref="Shared.StoryTourPage"/> clock runs only on a moving step.
/// </summary>
public partial class MsstStory
{
    // The bore is constant, so fluid heights are proportional to volume relative to the reservoir oil. The cell must
    // fit the largest expanded volume (2.0 at the stock tank) below the piston and valve.
    private const double CellBottomY = 384;
    private const double PxPerVo = 160;
    private const double PistonThickness = 14;
    private const double CellCenterX = 320;
    private const double GaugeX = 112, GaugeY = 112;
    private const double ThermoMaxC = 120;
    private const double BottleNeckTopY = 202, BottleBodyTopY = 214, BottleBottomY = 300, BottleHalfWidth = 24;
    private const double BottleDotSpacing = 6.2, BottleUnitPx = 1.8;
    private const int BottleColumns = 7;
    private const int GridColumns = 10, GridRows = 10;
    private const double GridSpacingX = 12.4;
    private static readonly double[] BottleX = [490, 548, 606];
    private static readonly double[] FieldX = [44, 171, 317, 449];
    private static readonly double[] GaugeTicks = [0, 150, 700, 2000, 5000];
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly IReadOnlyList<(string Group, IReadOnlyList<MsstStoryScene> Scenes)> Chapters =
        MsstStoryModel.Scenes.GroupBy(scene => scene.Group)
            .Select(group => (group.Key, (IReadOnlyList<MsstStoryScene>)group.ToArray())).ToArray();
    private static readonly IReadOnlyList<string> ChapterNames = Chapters.Select(chapter => chapter.Group).ToArray();
    private static readonly int[] DotSlots = BuildDotSlots();

    protected override int StepCount => MsstStoryModel.Steps.Count;
    protected override double MotionSeconds => MsstStoryModel.MotionSeconds;
    protected override bool StepMoves(int stepIndex) => MsstStoryModel.Steps[stepIndex].Moves;

    private MsstTourStep Step => MsstStoryModel.Steps[StepIndex];
    private MsstStoryScene Scene => Step.Scene;
    private double Progress => MsstStoryModel.ProgressAt(StepIndex, EffectiveMotionFraction);
    private MsstStoryState State => MsstStoryModel.StateAt(Scene.Index, Progress);
    private MsstFocus Focus => Step.Cue.Focus;
    private int ChapterIndex => ChapterOf(Scene);
    private IReadOnlyList<string>? SubSteps => Chapters[ChapterIndex].Scenes.Count > 1
        ? Chapters[ChapterIndex].Scenes.Select((part, index) => $"{index + 1}. {SubStepLabel(part)}").ToArray()
        : null;
    private int CurrentSubStep => Scene.Index - Chapters[ChapterIndex].Scenes[0].Index;
    private string SubStepsLabel => Scene.Stage > 0 ? $"Parts of stop {Scene.Stage}" : $"Parts of: {Scene.Group.ToLowerInvariant()}";
    private bool BoVisible => MsstStoryModel.BoVisibleAt(StepIndex);
    private bool CanReplayMotion => Scene.MotionCue is { } motion && Step.CueIndex >= motion && !ReducedMotion;
    private string ChapterLabel => Scene.Stage > 0
        ? $"Stop {Scene.Stage} of {MsstStoryModel.StageCount} · {MsstStoryModel.Stages[Scene.Stage].Name}"
        : Scene.Group;

    /// <summary>The stop of the field train the lab cell is copying: −1 none (intro), 0 the well, 1–3 a stage.</summary>
    private int ActiveStop => Scene.Phase switch
    {
        MsstStoryPhase.Intro => -1,
        MsstStoryPhase.Start => 0,
        MsstStoryPhase.Results or MsstStoryPhase.Summary => MsstStoryModel.StageCount,
        _ => Scene.Stage,
    };

    /// <summary>The bottle the hose leads to: the current stage's, or the first before any stage has started.</summary>
    private int HoseStage => Math.Max(1, ActiveStop);

    private string FocusLabel => Focus switch
    {
        MsstFocus.Field => ActiveStop switch
        {
            < 0 => "the trip from the well to the tank",
            0 => "the well",
            _ => $"{MsstStoryModel.Stages[ActiveStop].Name.ToLowerInvariant()} on the trip",
        },
        MsstFocus.Cell => "the lab cell",
        MsstFocus.Gauge => "the pressure gauge and the thermometer",
        MsstFocus.Thermometer => "the thermometer",
        MsstFocus.Valve => "the valve on the piston",
        MsstFocus.Piston => "the piston",
        MsstFocus.Bubble => State.FreeDots == 0 ? "the oil" : "the bubbles in the oil",
        MsstFocus.Liquid => "the oil",
        MsstFocus.GasCap => "the gas on top",
        MsstFocus.Bottle => BottleFocusStage is { } stage ? $"bottle {stage}" : "the three gas bottles",
        MsstFocus.Material => "the dots and the material bar",
        MsstFocus.Ruler => "the ruler beside the oil",
        MsstFocus.Graph => "the graph",
        _ => "",
    };

    // Cell geometry derived from the state. Free gas splits into a cap on top and bubbles still inside the oil.
    private double FluidTopY => CellBottomY - State.CellVolume * PxPerVo;
    private double CapBottomY => FluidTopY + State.GasCapVolume * PxPerVo;
    private double CapHeight => CapBottomY - FluidTopY;
    private double OilTopY => CellBottomY - State.LiquidVolume * PxPerVo;
    private double PistonTopY => FluidTopY - PistonThickness;
    private static double StartY => CellBottomY - PxPerVo;
    private static double TankY => CellBottomY - MsstStoryModel.StockTankOilVolume * PxPerVo;
    private double NeedleAngle => GaugeAngle(State.PressurePsia);
    private double ThermoFillHeight => 6 + Math.Clamp(State.TemperatureC / ThermoMaxC, 0, 1) * 62;
    private string HosePath
    {
        get
        {
            var start = PistonTopY - 23;
            var end = BottleX[HoseStage - 1];
            // Keep the loop inside the drawing when the piston is near the top of the cell.
            var rise = Math.Max(4, start - 46);
            return $"M372 {F(start)} C372 {F(rise)} {F(end)} {F(Math.Min(rise, 120))} {F(end)} {F(BottleNeckTopY)}";
        }
    }

    // Motion cues (arrows, flowing hose) appear only while a moving step is actually playing.
    private bool IsExpanding => Scene.Phase == MsstStoryPhase.Expand && Moving;
    private bool IsSettling => Scene.Phase == MsstStoryPhase.Settle && Moving;
    private bool IsWithdrawing => Scene.Phase == MsstStoryPhase.Withdraw && Moving;
    private bool ShowRuler => Scene.Phase is MsstStoryPhase.Record or MsstStoryPhase.Results or MsstStoryPhase.Summary;
    private bool ShowTankLine => Scene.Phase is MsstStoryPhase.Results or MsstStoryPhase.Summary;
    private bool ShowLabCheck => Focus == MsstFocus.Bottle && Scene.Phase is MsstStoryPhase.Results or MsstStoryPhase.Summary;
    private string ValveText => State.ValveOpen ? "valve open" : "valve closed";
    private string TemperatureText => F(State.TemperatureC, "0.0");
    private string PressureText => PsiaText(State.PressurePsia);
    private string PressureNote => Scene.Phase switch
    {
        MsstStoryPhase.Expand when Moving => "falling",
        MsstStoryPhase.Withdraw => "holding steady",
        _ => "steady",
    };
    private string TemperatureNote => Scene.Phase switch
    {
        MsstStoryPhase.Expand when Moving => "cooling",
        _ when State.TemperatureC <= MsstStoryModel.Stages[^1].TemperatureC + .05 => "= 60 °F",
        _ => "steady",
    };

    private int? BottleFocusStage => Scene.Phase is MsstStoryPhase.Withdraw or MsstStoryPhase.Record && Scene.Stage > 0
        ? Scene.Stage
        : null;

    // Highlight boxes in the cell drawing's 640 × 430 coordinates; the field train has its own strip.
    private (double X, double Y, double Width, double Height)? CellSpotlight => Focus switch
    {
        MsstFocus.Gauge => (38, 18, 148, 336),
        MsstFocus.Thermometer => (62, 232, 136, 120),
        MsstFocus.Material => (30, 358, 172, 62),
        MsstFocus.Cell => (234, 30, 172, 372),
        MsstFocus.Valve => (354, PistonTopY - 34, 36, 36),
        MsstFocus.Piston => (240, PistonTopY - 8, 160, 30),
        MsstFocus.Bottle => BottleFocusStage is { } stage
            ? (BottleX[stage - 1] - 30, BottleNeckTopY - 8, 60, 146)
            : (BottleX[0] - 32, BottleNeckTopY - 8, BottleX[^1] - BottleX[0] + 64, 146),
        MsstFocus.Bubble or MsstFocus.Liquid => (240, CapBottomY - 6, 160, CellBottomY - CapBottomY + 12),
        MsstFocus.GasCap => (240, FluidTopY - 4, 160, Math.Max(20, CapHeight + 8)),
        MsstFocus.Ruler => (390, OilTopY - 24, 76, CellBottomY - OilTopY + 30),
        _ => null,
    };

    private (double X, double Y, double Width, double Height)? FieldSpotlight => Focus != MsstFocus.Field
        ? null
        : ActiveStop switch
        {
            < 0 => (2, 6, 506, 116),
            0 => (2, 22, 120, 100),
            _ => (FieldX[ActiveStop] - 60, 6, 120, 116),
        };

    private string CellDescription =>
        $"{Scene.Title}. Pressure {PressureText} psia, temperature {TemperatureText} °C. " +
        $"Cell size {F(State.CellVolume, "0.00")} times the reservoir oil. Oil {F(State.LiquidVolume, "0.00")}, free gas {F(State.GasVolume, "0.00")}. " +
        $"The {ValveText}. Of 100 units, {State.UnitsInCell:0} are in the cell ({State.FreeDots} as free gas, {State.DissolvedDots} as gas dissolved in the oil); " +
        string.Join(", ", Enumerable.Range(1, MsstStoryModel.StageCount).Select(stage => $"{State.BottleDots(stage)} in bottle {stage}")) + ".";

    private string FieldDescription =>
        "The trip from the well to the tank: the well, then " +
        string.Join(", then ", MsstStoryModel.Stages.Skip(1).Select(stage =>
            $"{stage.Name.ToLowerInvariant()} at {PsiaText(stage.PressurePsia)} psia and {F(stage.TemperatureC, "0.#")} °C")) +
        ". Each stop sends its gas away and passes only the oil on." +
        (ActiveStop switch
        {
            < 0 => "",
            0 => " The lab cell now holds the oil as it was in the well.",
            _ => $" The lab cell is copying {MsstStoryModel.Stages[ActiveStop].Name.ToLowerInvariant()}.",
        });

    private string GraphDescription =>
        $"Oil size at each stop, with {State.RecordedPoints.Count} recorded points: " +
        string.Join("; ", State.RecordedPoints.Select(p => $"{MsstStoryModel.Stages[p.Stop].ShortName} {F(p.OilVolume, "0.00")}")) +
        (BoVisible ? $". Bo = 1 / {F(MsstStoryModel.StockTankOilVolume, "0.00")} ≈ {F(MsstStoryModel.Bo, "0.00")}." : ".");

    private void GoToScene(int sceneIndex) => GoToStep(MsstStoryModel.FirstStepOf(sceneIndex));
    private void GoToChapter(int chapter) => GoToScene(Chapters[chapter].Scenes[0].Index);
    private void GoToSubStep(int part) => GoToScene(Chapters[ChapterIndex].Scenes[part].Index);

    private void ReplayMotion()
    {
        if (Scene.MotionCue is { } motion)
            GoToStep(MsstStoryModel.FirstStepOf(Scene.Index) + motion);
    }

    private static int ChapterOf(MsstStoryScene scene)
    {
        for (var index = 0; index < Chapters.Count; index++)
        {
            if (Chapters[index].Group == scene.Group)
                return index;
        }

        return 0;
    }

    private static string SubStepLabel(MsstStoryScene scene) => scene.Phase switch
    {
        MsstStoryPhase.Expand => "Less squeeze, cooler",
        MsstStoryPhase.Settle => "Rest",
        MsstStoryPhase.Withdraw => "Gas out",
        MsstStoryPhase.Record => "Write it down",
        _ => scene.Title,
    };

    // Molecule layer: one dot per unit. Every dot keeps a stable key, so it glides instead of jumping. Oil and
    // dissolved gas share a 10 × 10 grid in the oil. Gas dots leave in key order: a freed dot gets a bubble ring
    // where it was dissolved, rises to the gas cap as the cell settles, then moves to its stage's bottle.
    private IEnumerable<(int Key, double X, double Y, bool Gas)> CellDots()
    {
        var removed = State.RemovedDots;
        var outOfOil = removed + State.FreeDots;
        for (var key = 0; key < MsstStoryModel.OilDots + MsstStoryModel.GasDots; key++)
        {
            var gasIndex = key - MsstStoryModel.OilDots;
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
            var key = MsstStoryModel.OilDots + gasIndex;
            var slot = SlotPosition(DotSlots[key]);
            var cap = CapPosition(key);
            yield return (key, slot.X + (cap.X - slot.X) * State.Settle, slot.Y + (cap.Y - slot.Y) * State.Settle, 1 - State.Settle);
        }
    }

    // Collected gas packs from a bottle's bottom up, in centred rows of up to seven dots.
    private IEnumerable<(double X, double Y)> BottleDotPositions(int stage)
    {
        var total = State.BottleDots(stage);
        var center = BottleX[stage - 1];
        for (var index = 0; index < total; index++)
        {
            var row = index / BottleColumns;
            var inRow = Math.Min(BottleColumns, total - row * BottleColumns);
            var column = index % BottleColumns;
            yield return (center + (column - (inRow - 1) / 2.0) * BottleDotSpacing, BottleBottomY - 6 - row * BottleDotSpacing);
        }
    }

    private double BottleFillHeight(int stage) => State.BottleDots(stage) * BottleUnitPx;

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
            var isGasCell = (slot % GridColumns + slot / GridColumns) % 2 == 1 && gasSlots.Count < MsstStoryModel.GasDots;
            (isGasCell ? gasSlots : oilSlots).Add(slot);
        }

        var slots = new int[MsstStoryModel.OilDots + MsstStoryModel.GasDots];
        for (var key = 0; key < MsstStoryModel.OilDots; key++)
            slots[key] = oilSlots[key];
        for (var gas = 0; gas < MsstStoryModel.GasDots; gas++)
            slots[MsstStoryModel.OilDots + gas] = gasSlots[gas * 17 % MsstStoryModel.GasDots];
        return slots;
    }

    // The dial is stretched at low pressure (angle ∝ √P) so the separator pressures, far below the reservoir's, still
    // move the needle visibly. The tick labels carry the true values.
    private static double GaugeAngle(double psia) =>
        -135 + Math.Sqrt(Math.Clamp(psia / MsstStoryModel.ReservoirPsia, 0, 1)) * 270;

    private static (double X, double Y) GaugePoint(double angleDegrees, double radius)
    {
        var radians = angleDegrees * Math.PI / 180;
        return (GaugeX + radius * Math.Sin(radians), GaugeY - radius * Math.Cos(radians));
    }

    // Graph: stop on x (0 = reservoir oil … 3 = stock tank), oil size on y (0.6–1.1 × the reservoir oil).
    private static double GraphX(double stop) => 56 + stop / MsstStoryModel.StageCount * 216;
    private static double GraphY(double oilVolume) => 170 - (oilVolume - .6) / .5 * 146;
    private string RecordedPolyline => string.Join(" ",
        State.RecordedPoints.Select(p => $"{F(GraphX(p.Stop))},{F(GraphY(p.OilVolume))}"));
    private bool ShowLiveMarker => Scene.Phase is MsstStoryPhase.Expand or MsstStoryPhase.Settle or MsstStoryPhase.Withdraw;
    private double LiveLabelX => GraphX(State.StopPosition) > 170 ? GraphX(State.StopPosition) - 9 : GraphX(State.StopPosition) + 9;
    private string LiveLabelAnchor => GraphX(State.StopPosition) > 170 ? "end" : "start";

    private static string PsiaText(double psia) => psia < 100 ? F(psia, "0.0") : psia.ToString("N0", Inv);

    private static string F(double value, string format = "0.0") => value.ToString(format, Inv);
}
