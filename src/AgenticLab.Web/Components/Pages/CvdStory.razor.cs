using System.Globalization;
using AgenticLab.Web.Pvt;

namespace AgenticLab.Web.Components.Pages;

/// <summary>
/// Guided CVD tour for newcomers: one short line per step, a highlight on the part of the drawing it talks about,
/// and Next/Back controlled by the reader. Rendering reads only <see cref="CvdStoryModel.StateAt"/>; the shared
/// <see cref="Shared.StoryTourPage"/> clock runs only on a moving step, and CSS transitions smooth its ticks.
/// </summary>
public partial class CvdStory
{
    // The bore is constant, so fluid column heights are proportional to volume relative to Vd.
    private const double CellBottomY = 384;
    private const double PxPerVd = 140;
    private const double PistonThickness = 14;
    private const double GaugeX = 112, GaugeY = 112, GaugeMaxPsia = 5000;
    private const double FlaskNeckX = 530, FlaskNeckTopY = 168;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly IReadOnlyList<(string Group, IReadOnlyList<CvdStoryScene> Scenes)> Chapters =
        CvdStoryModel.Scenes.GroupBy(scene => scene.Group)
            .Select(group => (group.Key, (IReadOnlyList<CvdStoryScene>)group.ToArray())).ToArray();
    private static readonly IReadOnlyList<string> ChapterNames = Chapters.Select(chapter => chapter.Group).ToArray();
    private static readonly (double X, double Y)[] RockGrains = BuildGrains();
    private static readonly (double X, double Y)[] RockPores = BuildPores();

    protected override int StepCount => CvdStoryModel.Steps.Count;
    protected override double MotionSeconds => CvdStoryModel.MotionSeconds;
    protected override bool StepMoves(int stepIndex) => CvdStoryModel.Steps[stepIndex].Moves;

    private CvdTourStep Step => CvdStoryModel.Steps[StepIndex];
    private CvdStoryScene Scene => Step.Scene;
    private double Progress => CvdStoryModel.ProgressAt(StepIndex, EffectiveMotionFraction);
    private CvdStoryState State => CvdStoryModel.StateAt(Scene.Index, Progress);
    private CvdFocus Focus => Step.Cue.Focus;
    private int ChapterIndex => ChapterOf(Scene);
    private IReadOnlyList<string>? SubSteps => Scene.Stage > 0
        ? Chapters[ChapterIndex].Scenes.Select(part => $"{part.Phase - CvdStoryPhase.Expand + 1}. {SubStepLabel(part)}").ToArray()
        : null;
    private int CurrentSubStep => Scene.Index - Chapters[ChapterIndex].Scenes[0].Index;
    private bool ShowReservoir => Scene.Phase is CvdStoryPhase.Intro or CvdStoryPhase.Summary;
    private bool ShowLabCheck => Scene.Phase == CvdStoryPhase.Record && Scene.Stage == 1 && Focus == CvdFocus.Flask;
    private bool CanReplayMotion => Scene.MotionCue is { } motion && Step.CueIndex >= motion && !ReducedMotion;
    private string ChapterLabel => Scene.Stage > 0 ? $"Stage {Scene.Stage} of {CvdStoryModel.StageCount}" : Scene.Group;
    private string FocusLabel => Focus switch
    {
        CvdFocus.Rock => "the rock",
        CvdFocus.Sample => "the sample on its way to the lab",
        CvdFocus.Cell => "the lab cell",
        CvdFocus.Gauge => "the pressure gauge",
        CvdFocus.Thermometer => "the thermometer",
        CvdFocus.VdLine => "the dashed line",
        CvdFocus.Valve => "the valve on the piston",
        CvdFocus.Piston => "the piston",
        CvdFocus.Liquid => "the liquid at the bottom",
        CvdFocus.Flask => "the flask",
        CvdFocus.Material => "the material bar",
        CvdFocus.Ruler => "the ruler next to the liquid",
        CvdFocus.Graph => "the graph",
        _ => "",
    };

    // Cell geometry derived from the state.
    private double FluidTopY => CellBottomY - State.CellVolume * PxPerVd;
    private double LiquidTopY => CellBottomY - State.LiquidVolume * PxPerVd;
    private double PistonTopY => FluidTopY - PistonThickness;
    private static double VdY => CellBottomY - PxPerVd;
    private string HosePath
    {
        get
        {
            var start = PistonTopY - 23;
            return $"M372 {F(start)} C372 {F(start - 46)} {F(FlaskNeckX)} {F(Math.Min(start - 46, 110))} {F(FlaskNeckX)} {F(FlaskNeckTopY)}";
        }
    }
    private double NeedleAngle => -135 + Math.Clamp(State.PressurePsia / GaugeMaxPsia, 0, 1) * 270;
    private double FlaskFillHeight => State.MolesCollected / CvdStoryModel.InitialMoles * 92;
    // Motion cues (arrows, droplets, flowing hose) appear only while a moving step is actually playing.
    private bool IsExpanding => Scene.Phase == CvdStoryPhase.Expand && Moving;
    private bool IsWithdrawing => Scene.Phase == CvdStoryPhase.Withdraw && Moving;
    private bool IsRecording => Scene.Phase is CvdStoryPhase.Record or CvdStoryPhase.Summary;
    private bool LiquidGrowing =>
        Scene.Phase == CvdStoryPhase.Expand &&
        CvdStoryModel.StateAt(Scene.Index, 1).LiquidVolume > CvdStoryModel.StateAt(Scene.Index, 0).LiquidVolume;
    private string ValveText => State.ValveOpen ? "Valve OPEN: gas flows out" : "Valve CLOSED";
    private string PressureNote => Scene.Phase switch
    {
        CvdStoryPhase.Expand when Moving => "falling",
        CvdStoryPhase.Withdraw => "holding steady",
        _ => "steady",
    };

    // Highlight boxes in the cell drawing's 640 × 430 coordinates; rock and sample live in the reservoir strip.
    private (double X, double Y, double Width, double Height)? CellSpotlight => Focus switch
    {
        CvdFocus.Gauge => (38, 18, 148, 206),
        CvdFocus.Thermometer => (62, 232, 136, 120),
        CvdFocus.Material => (30, 358, 172, 62),
        CvdFocus.Cell => (234, 30, 172, 372),
        CvdFocus.VdLine => (130, VdY - 20, 292, 30),
        CvdFocus.Valve => (354, PistonTopY - 34, 36, 36),
        CvdFocus.Piston => (240, PistonTopY - 8, 160, 30),
        CvdFocus.Liquid => (240, Math.Min(LiquidTopY, CellBottomY - 6) - 8, 160, Math.Max(22, CellBottomY - LiquidTopY + 14)),
        CvdFocus.Ruler => (390, LiquidTopY - 24, 92, CellBottomY - LiquidTopY + 30),
        CvdFocus.Flask => (466, 158, 134, 182),
        _ => null,
    };

    private (double X, double Y, double Width, double Height)? ReservoirSpotlight => Focus switch
    {
        CvdFocus.Rock => (8, 4, 250, 114),
        CvdFocus.Sample => (250, 12, 194, 94),
        _ => null,
    };
    private string CellDescription =>
        $"{Scene.Title}. Pressure {State.PressurePsia.ToString("N0", Inv)} psia, temperature {F(State.TemperatureC, "0")} °C. " +
        $"Cell size {F(State.CellVolume, "0.00")} times the starting volume. Liquid {F(State.DropoutPercent, "0.0")}% of the starting volume. " +
        $"{ValveText}. Material in cell {F(State.MolesInCell, "0")} of 100 units; {F(State.MolesCollected, "0")} taken out.";
    private string GraphDescription =>
        $"Liquid dropout graph with {State.RecordedPoints.Count} recorded points: " +
        string.Join("; ", State.RecordedPoints.Select(p => $"{p.PressurePsia.ToString("N0", Inv)} psia, {F(p.DropoutPercent, "0")}%")) + ".";

    private void GoToScene(int sceneIndex) => GoToStep(CvdStoryModel.FirstStepOf(sceneIndex));
    private void GoToChapter(int chapter) => GoToScene(Chapters[chapter].Scenes[0].Index);
    private void GoToSubStep(int part) => GoToScene(Chapters[ChapterIndex].Scenes[part].Index);

    private void ReplayMotion()
    {
        if (Scene.MotionCue is { } motion)
            GoToStep(CvdStoryModel.FirstStepOf(Scene.Index) + motion);
    }

    private static int ChapterOf(CvdStoryScene scene)
    {
        for (var index = 0; index < Chapters.Count; index++)
        {
            if (Chapters[index].Group == scene.Group)
                return index;
        }

        return 0;
    }

    private static string SubStepLabel(CvdStoryScene scene) => scene.Phase switch
    {
        CvdStoryPhase.Expand => "More room",
        CvdStoryPhase.Withdraw => "Let gas out",
        CvdStoryPhase.Record => "Measure",
        _ => scene.Title,
    };

    // Molecule layer: one dot per unit of material. Each dot keeps a stable key so it glides rather than jumps.
    // Gas dots use a 2-D Kronecker (golden-ratio / √2) sequence, which spreads any run of keys evenly across the
    // cell; liquid dots sit in rows centred on the cell axis.
    private IEnumerable<(int Key, double X, double Y, bool Heavy)> CellDots()
    {
        var dots = State.Dots;
        var liquid = dots.LiquidHeavy;
        if (liquid > 0)
        {
            var rows = (liquid + LiquidRowCapacity - 1) / LiquidRowCapacity;
            var perRow = (liquid + rows - 1) / rows;
            var middle = (Math.Min(LiquidTopY, CellBottomY - 5) + CellBottomY) / 2;
            for (var index = 0; index < liquid; index++)
            {
                var row = index / perRow;
                var inRow = Math.Min(perRow, liquid - row * perRow);
                var spacing = inRow > 1 ? Math.Min(7, 124.0 / (inRow - 1)) : 0;
                var x = CellCenterX + (index % perRow - (inRow - 1) / 2.0) * spacing;
                var y = middle + (row - (rows - 1) / 2.0) * 6;
                yield return (index, x, y, true);
            }
        }

        var gasHeight = Math.Max(16, LiquidTopY - FluidTopY);
        for (var index = liquid; index < liquid + dots.GasHeavy; index++)
            yield return (index, GasX(index), GasY(index, gasHeight), true);
        for (var index = CvdStoryModel.InitialHeavyDots; index < CvdStoryModel.InitialHeavyDots + dots.GasLight; index++)
            yield return (index, GasX(index), GasY(index, gasHeight), false);
    }

    // Collected gas packs from the flask's bottom up, in centred rows that follow its sloping sides.
    private IEnumerable<(double X, double Y, bool Heavy)> FlaskDots()
    {
        var dots = State.Dots;
        var heavy = dots.CollectedHeavy;
        var total = heavy + dots.CollectedLight;
        var placed = 0;
        for (var row = 0; placed < total && row < 20; row++)
        {
            var y = 285 - row * FlaskDotSpacing;
            var width = y < 205 ? 24 : 24 + 80 * (y - 205) / 85;
            var count = Math.Min((int)Math.Floor((width - 12) / FlaskDotSpacing) + 1, total - placed);
            for (var column = 0; column < count; column++, placed++)
            {
                // Spread the heavy dots evenly through the pile instead of stacking them in one corner.
                var isHeavy = (placed + 1) * heavy / total > placed * heavy / total;
                yield return (FlaskNeckX + (column - (count - 1) / 2.0) * FlaskDotSpacing, y, isHeavy);
            }
        }
    }

    private const int LiquidRowCapacity = 18;
    private const double CellCenterX = 320;
    private const double FlaskDotSpacing = 6.2;
    private static double GasX(int index) => 259 + Fraction(.5 + index * .6180339887) * 122;
    private double GasY(int index, double gasHeight) => FluidTopY + 7 + Fraction(.5 + index * .4142135624) * (gasHeight - 14);
    private static double Fraction(double value) => value - Math.Floor(value);

    private static (double X, double Y) GaugePoint(double angleDegrees, double radius)
    {
        var radians = angleDegrees * Math.PI / 180;
        return (GaugeX + radius * Math.Sin(radians), GaugeY - radius * Math.Cos(radians));
    }

    // Graph: pressure on x (0–4,000 psia), liquid dropout on y (0–20 % of Vd).
    private static double GraphX(double psia) => 46 + psia / 4000 * 256;
    private static double GraphY(double percent) => 176 - percent / 20 * 150;
    private string RecordedPolyline => string.Join(" ",
        State.RecordedPoints.Select(p => $"{F(GraphX(p.PressurePsia))},{F(GraphY(p.DropoutPercent))}"));
    private bool ShowLiveMarker => Scene.Phase is CvdStoryPhase.Expand or CvdStoryPhase.Withdraw;
    private double LiveLabelX => GraphX(State.PressurePsia) > 180 ? GraphX(State.PressurePsia) - 9 : GraphX(State.PressurePsia) + 9;
    private string LiveLabelAnchor => GraphX(State.PressurePsia) > 180 ? "end" : "start";

    // Rock analogy: pore liquid size follows the cell's liquid share; it is an illustration, not a pore-scale model.
    private double PoreLiquidRadius => 7.2 * Math.Sqrt(Math.Clamp(State.DropoutPercent / 15, 0, 1));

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
