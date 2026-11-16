using System.Globalization;
using AgenticLab.Web.Pvt;

namespace AgenticLab.Web.Components.Pages;

/// <summary>
/// Guided CCE tour for newcomers: one short line per step, a highlight on the part of the drawing it talks about,
/// and Next/Back controlled by the reader. Rendering reads only <see cref="CceStoryModel.StateAt"/>; the shared
/// <see cref="Shared.StoryTourPage"/> clock runs only on a moving step.
/// </summary>
public partial class CceStory
{
    // The bore is constant, so fluid heights are proportional to volume relative to Vb.
    private const double CellBottomY = 384;
    private const double PxPerVb = 150;
    private const double PistonThickness = 14;
    private const double CellCenterX = 320;
    private const double GaugeX = 112, GaugeY = 112, GaugeMaxPsia = 6000;
    private const double MagnifierX = 530, MagnifierY = 118, MagnifierRadius = 58, MagnifierZoom = 12;
    private const int GridColumns = 10, GridRows = 10;
    private const double GridSpacingX = 12.4;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly IReadOnlyList<(string Group, IReadOnlyList<CceStoryScene> Scenes)> Chapters =
        CceStoryModel.Scenes.GroupBy(scene => scene.Group)
            .Select(group => (group.Key, (IReadOnlyList<CceStoryScene>)group.ToArray())).ToArray();
    private static readonly IReadOnlyList<string> ChapterNames = Chapters.Select(chapter => chapter.Group).ToArray();
    private static readonly (double X, double Y)[] RockGrains = BuildGrains();
    private static readonly (double X, double Y)[] RockPores = BuildPores();
    private static readonly int[] DotSlots = BuildDotSlots();
    private static readonly double StartVolume = CceStoryModel.AllRecordedPoints[0].RelativeVolume;

    protected override int StepCount => CceStoryModel.Steps.Count;
    protected override double MotionSeconds => CceStoryModel.MotionSeconds;
    protected override bool StepMoves(int stepIndex) => CceStoryModel.Steps[stepIndex].Moves;

    private CceTourStep Step => CceStoryModel.Steps[StepIndex];
    private CceStoryScene Scene => Step.Scene;
    private double Progress => CceStoryModel.ProgressAt(StepIndex, EffectiveMotionFraction);
    private CceStoryState State => CceStoryModel.StateAt(Scene.Index, Progress);
    private CceFocus Focus => Step.Cue.Focus;
    private int ChapterIndex => ChapterOf(Scene);
    private IReadOnlyList<string>? SubSteps => Scene.Step > 0
        ? Chapters[ChapterIndex].Scenes.Select((part, index) => $"{index + 1}. {SubStepLabel(part)}").ToArray()
        : null;
    private int CurrentSubStep => Scene.Index - Chapters[ChapterIndex].Scenes[0].Index;
    private int BendReveal => CceStoryModel.BendRevealAt(StepIndex);
    private bool ShowReservoir => Scene.Phase is CceStoryPhase.Intro or CceStoryPhase.Summary;
    private bool ShowMagnifier => Scene.Phase == CceStoryPhase.Start || Scene.Step is 1 or 2;
    private bool CanReplayMotion => Scene.MotionCue is { } motion && Step.CueIndex >= motion && !ReducedMotion;
    private string ChapterLabel => Scene.Step > 0 ? $"Step {Scene.Step} of {CceStoryModel.StepCount}" : Scene.Group;
    private string FocusLabel => Focus switch
    {
        CceFocus.Rock => "the rock",
        CceFocus.Soda => "the soda bottle",
        CceFocus.Sample => "the sample on its way to the lab",
        CceFocus.Cell => "the lab cell",
        CceFocus.Gauge => "the pressure gauge",
        CceFocus.Thermometer => "the thermometer",
        CceFocus.Seal => "the seal on the piston",
        CceFocus.VbLine => "the dashed line",
        CceFocus.Piston => "the piston",
        CceFocus.Magnifier => "the magnifier",
        CceFocus.Bubble => FirstBubbleVisible || State.ReleasedDots == 0 ? "the top of the oil" : "the bubbles in the oil",
        CceFocus.Liquid => "the oil",
        CceFocus.GasCap => "the gas on top",
        CceFocus.Material => "the material bar",
        CceFocus.Graph => "the graph",
        _ => "",
    };

    // Cell geometry derived from the state. Free gas splits into a cap on top and bubbles still inside the oil.
    private double FluidTopY => CellBottomY - State.CellVolume * PxPerVb;
    private double CapBottomY => FluidTopY + State.GasCapVolume * PxPerVb;
    private double CapHeight => CapBottomY - FluidTopY;
    private double PistonTopY => FluidTopY - PistonThickness;
    private static double VbY => CellBottomY - PxPerVb;
    private double NeedleAngle => -135 + Math.Clamp(State.PressurePsia / GaugeMaxPsia, 0, 1) * 270;
    private bool IsExpanding => Scene.Phase == CceStoryPhase.Expand && Moving;
    private bool IsSettling => Scene.Phase == CceStoryPhase.Settle && Moving;
    private bool ShowBrackets =>
        (Scene.Phase is CceStoryPhase.Record or CceStoryPhase.FindBubblePoint or CceStoryPhase.Summary) && State.GasVolume > 0.01;
    // The first bubble is a marker drawn at exactly the bubble point, before any whole unit of gas has come out.
    private bool FirstBubbleVisible =>
        Scene.Step == 2 && Math.Abs(State.PressurePsia - CceStoryModel.BubblePointPsia) < 0.5 && State.ReleasedDots == 0;
    private string PressureNote => IsExpanding ? "falling" : "steady";
    private double OilGrowthPercent => (State.CellVolume / StartVolume - 1) * 100;
    private double MagnifiedPistonY => MagnifierY + (1 - State.CellVolume) * PxPerVb * MagnifierZoom;
    private static double MagnifiedStartY => MagnifierY + (1 - StartVolume) * PxPerVb * MagnifierZoom;

    // Highlight boxes in the cell drawing's 640 × 430 coordinates; rock, sample and soda live in the reservoir strip.
    private (double X, double Y, double Width, double Height)? CellSpotlight => Focus switch
    {
        CceFocus.Gauge => (38, 18, 148, 206),
        CceFocus.Thermometer => (62, 232, 136, 120),
        CceFocus.Material => (30, 358, 172, 62),
        CceFocus.Cell => (234, 30, 172, 372),
        CceFocus.VbLine => (130, VbY - 20, 292, 30),
        CceFocus.Seal => (356, PistonTopY - 30, 68, 30),
        CceFocus.Piston => (240, PistonTopY - 8, 160, 30),
        CceFocus.Magnifier when ShowMagnifier => (466, 54, 128, 156),
        CceFocus.Bubble when FirstBubbleVisible || State.ReleasedDots == 0 => (292, FluidTopY - 4, 56, 24),
        CceFocus.Bubble or CceFocus.Liquid => (240, CapBottomY - 6, 160, CellBottomY - CapBottomY + 12),
        CceFocus.GasCap => (240, FluidTopY - 4, 160, Math.Max(20, CapHeight + 8)),
        _ => null,
    };

    private (double X, double Y, double Width, double Height)? ReservoirSpotlight => Focus switch
    {
        CceFocus.Rock => (8, 4, 250, 114),
        CceFocus.Sample => (250, 12, 194, 94),
        CceFocus.Soda => (452, 8, 184, 100),
        _ => null,
    };

    private string CellDescription =>
        $"{Scene.Title}. Pressure {State.PressurePsia.ToString("N0", Inv)} psia, temperature {F(State.TemperatureC, "0")} °C. " +
        $"Cell size {F(State.CellVolume, "0.000")} times Vb. Oil {F(State.LiquidVolume, "0.00")} Vb, free gas {F(State.GasVolume, "0.00")} Vb. " +
        $"The cell is sealed: all 100 units stay inside; {State.ReleasedDots} are in the gas and {100 - State.ReleasedDots} in the oil.";
    private string GraphDescription =>
        $"Pressure against cell size with {State.RecordedPoints.Count} recorded points: " +
        string.Join("; ", State.RecordedPoints.Select(p => $"{p.PressurePsia.ToString("N0", Inv)} psia, {F(p.RelativeVolume, "0.000")} Vb")) +
        (BendReveal >= 4 ? $". Straight lines through the points cross near {CrossingText} psia." : ".");
    private static string CrossingText => (Math.Round(CceStoryModel.BendCrossing.PressurePsia / 10) * 10).ToString("N0", Inv);

    private void GoToScene(int sceneIndex) => GoToStep(CceStoryModel.FirstStepOf(sceneIndex));
    private void GoToChapter(int chapter) => GoToScene(Chapters[chapter].Scenes[0].Index);
    private void GoToSubStep(int part) => GoToScene(Chapters[ChapterIndex].Scenes[part].Index);

    private void ReplayMotion()
    {
        if (Scene.MotionCue is { } motion)
            GoToStep(CceStoryModel.FirstStepOf(Scene.Index) + motion);
    }

    private static int ChapterOf(CceStoryScene scene)
    {
        for (var index = 0; index < Chapters.Count; index++)
        {
            if (Chapters[index].Group == scene.Group)
                return index;
        }

        return 0;
    }

    private static string SubStepLabel(CceStoryScene scene) => scene.Phase switch
    {
        CceStoryPhase.Expand => "More room",
        CceStoryPhase.Settle => "Shake and settle",
        CceStoryPhase.Record => "Write it down",
        _ => scene.Title,
    };

    // Molecule layer: one dot per unit. Every dot keeps a stable key, so it glides instead of jumping. Oil and
    // dissolved gas share a 10 × 10 grid in the oil; a released gas dot first gets a bubble ring where it was
    // dissolved, then rises to a Kronecker-spread spot in the gas cap as the cell settles.
    private IEnumerable<(int Key, double X, double Y, bool Gas)> CellDots()
    {
        var released = State.ReleasedDots;
        var settledBefore = Math.Min(State.SettledDotsBefore, released);
        for (var key = 0; key < CceStoryModel.OilDots + CceStoryModel.GasDots; key++)
        {
            var gasIndex = key - CceStoryModel.OilDots;
            var slot = SlotPosition(DotSlots[key]);
            if (gasIndex < 0 || gasIndex >= released)
            {
                yield return (key, slot.X, slot.Y, gasIndex >= 0);
                continue;
            }

            var cap = CapPosition(key);
            var rise = gasIndex < settledBefore ? 1 : State.Settle;
            yield return (key, slot.X + (cap.X - slot.X) * rise, slot.Y + (cap.Y - slot.Y) * rise, true);
        }
    }

    // Bubbles: released gas that has not yet reached the cap. They fade as they arrive.
    private IEnumerable<(int Key, double X, double Y, double Opacity)> Bubbles()
    {
        var released = State.ReleasedDots;
        var settledBefore = Math.Min(State.SettledDotsBefore, released);
        if (State.Settle >= 1)
            yield break;
        for (var gasIndex = settledBefore; gasIndex < released; gasIndex++)
        {
            var key = CceStoryModel.OilDots + gasIndex;
            var slot = SlotPosition(DotSlots[key]);
            var cap = CapPosition(key);
            yield return (key, slot.X + (cap.X - slot.X) * State.Settle, slot.Y + (cap.Y - slot.Y) * State.Settle, 1 - State.Settle);
        }
    }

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

    // Slot per dot key: oil keys fill the oil cells of a diagonal 60/40 pattern in order; gas keys take the gas
    // cells in a stride-17 order, so the first gas to leave comes from all over the oil rather than one corner.
    private static int[] BuildDotSlots()
    {
        var oilSlots = new List<int>();
        var gasSlots = new List<int>();
        for (var slot = 0; slot < GridColumns * GridRows; slot++)
        {
            var residue = (slot % GridColumns + 2 * (slot / GridColumns)) % 5;
            (residue is 1 or 3 ? gasSlots : oilSlots).Add(slot);
        }

        var slots = new int[CceStoryModel.OilDots + CceStoryModel.GasDots];
        for (var key = 0; key < CceStoryModel.OilDots; key++)
            slots[key] = oilSlots[key];
        for (var gas = 0; gas < CceStoryModel.GasDots; gas++)
            slots[CceStoryModel.OilDots + gas] = gasSlots[gas * 17 % CceStoryModel.GasDots];
        return slots;
    }

    private static (double X, double Y) GaugePoint(double angleDegrees, double radius)
    {
        var radians = angleDegrees * Math.PI / 180;
        return (GaugeX + radius * Math.Sin(radians), GaugeY - radius * Math.Cos(radians));
    }

    // Graph: cell size on x (0.9–2.1 × Vb), pressure on y (0–5,000 psia).
    private static double GraphX(double relativeVolume) => 46 + (relativeVolume - .9) / 1.2 * 256;
    private static double GraphY(double psia) => 176 - psia / 5000 * 150;
    private string RecordedPolyline => string.Join(" ",
        State.RecordedPoints.Select(p => $"{F(GraphX(p.RelativeVolume))},{F(GraphY(p.PressurePsia))}"));
    private bool ShowLiveMarker => Scene.Phase is CceStoryPhase.Expand or CceStoryPhase.Settle;
    private static string AboveLinePoints
    {
        get
        {
            var line = CceStoryModel.AboveBendLine;
            double V(double p) => (p - line.InterceptPsia) / line.SlopePsiaPerVb;
            return $"{F(GraphX(V(5000)))},{F(GraphY(5000))} {F(GraphX(V(2300)))},{F(GraphY(2300))}";
        }
    }
    private static string BelowLinePoints
    {
        get
        {
            var line = CceStoryModel.BelowBendLine;
            return $"{F(GraphX(.99))},{F(GraphY(line.PressureAt(.99)))} {F(GraphX(1.35))},{F(GraphY(line.PressureAt(1.35)))}";
        }
    }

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
