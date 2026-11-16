using System.Globalization;
using AgenticLab.Web.Pvt;

namespace AgenticLab.Web.Components.Pages;

/// <summary>
/// Guided swelling-test tour for newcomers: one short line per step, a highlight on the part of the drawing it talks
/// about, and Next/Back controlled by the reader. Rendering reads only <see cref="SwellStoryModel.StateAt"/>; the
/// shared <see cref="Shared.StoryTourPage"/> clock runs only on a moving step.
/// </summary>
public partial class SwellStory
{
    // The bore is constant, so fluid heights are proportional to volume relative to the original oil. The cell must
    // fit the largest volume (the third portion just after injection, ≈ 1.40) below the piston and valve.
    private const double CellBottomY = 384;
    private const double PxPerV = 220;
    private const double PistonThickness = 14;
    private const double CellCenterX = 320;
    private const double GaugeX = 112, GaugeY = 112;
    private const double GaugeMaxPsia = 6000;
    private const double ThermoMaxC = 120;
    private const double PumpX = 540, PumpNeckTopY = 150, PumpBodyTopY = 164, PumpBottomY = 326, PumpHalfWidth = 30;
    private const int PumpColumns = 5;
    private const double PumpDotSpacingX = 10, PumpDotSpacingY = 14, PumpFirstRowY = 178;
    private const int GridColumns = 10, GridRows = 15;
    private const double GridSpacingX = 12.4;
    private const double GraphMinPsia = 2500, GraphMaxPsia = 6000;
    private static readonly double[] GaugeTicks = [0, 1500, 3000, 4500, 6000];
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly IReadOnlyList<(string Group, IReadOnlyList<SwellStoryScene> Scenes)> Chapters =
        SwellStoryModel.Scenes.GroupBy(scene => scene.Group)
            .Select(group => (group.Key, (IReadOnlyList<SwellStoryScene>)group.ToArray())).ToArray();
    private static readonly IReadOnlyList<string> ChapterNames = Chapters.Select(chapter => chapter.Group).ToArray();
    private static readonly int[] DotSlots = BuildDotSlots();

    protected override int StepCount => SwellStoryModel.Steps.Count;
    protected override double MotionSeconds => SwellStoryModel.MotionSeconds;
    protected override bool StepMoves(int stepIndex) => SwellStoryModel.Steps[stepIndex].Moves;

    private SwellTourStep Step => SwellStoryModel.Steps[StepIndex];
    private SwellStoryScene Scene => Step.Scene;
    private double Progress => SwellStoryModel.ProgressAt(StepIndex, EffectiveMotionFraction);
    private SwellStoryState State => SwellStoryModel.StateAt(Scene.Index, Progress);
    private SwellFocus Focus => Step.Cue.Focus;
    private int ChapterIndex => ChapterOf(Scene);
    private IReadOnlyList<string>? SubSteps => Chapters[ChapterIndex].Scenes.Count > 1
        ? Chapters[ChapterIndex].Scenes.Select((part, index) => $"{index + 1}. {SubStepLabel(part)}").ToArray()
        : null;
    private int CurrentSubStep => Scene.Index - Chapters[ChapterIndex].Scenes[0].Index;
    private string SubStepsLabel => Scene.Round > 0 ? $"Parts of gas portion {Scene.Round}" : $"Parts of: {Scene.Group.ToLowerInvariant()}";
    private bool CanReplayMotion => Scene.MotionCue is { } motion && Step.CueIndex >= motion && !ReducedMotion;
    private string ChapterLabel => Scene.Round > 0
        ? $"Gas portion {Scene.Round} of {SwellStoryModel.RoundCount} · {SubStepLabel(Scene).ToLowerInvariant()}"
        : Scene.Group;

    private string FocusLabel => Focus switch
    {
        SwellFocus.Field => "the oil field drawing",
        SwellFocus.Cell => "the lab cell",
        SwellFocus.Gauge => "the pressure gauge",
        SwellFocus.Thermometer => "the thermometer",
        SwellFocus.Valve => "the valve on the piston",
        SwellFocus.Piston => "the piston",
        SwellFocus.Pump => "the gas pump",
        SwellFocus.GasCap => "the green gas on top of the oil",
        SwellFocus.Liquid => "the oil",
        SwellFocus.Bubble => State.FirstBubble ? "the first bubble" : "the oil",
        SwellFocus.Material => "the dots and the material bar",
        SwellFocus.Ruler => "the ruler beside the oil",
        SwellFocus.Graph => "the graph",
        _ => "",
    };

    // Cell geometry derived from the state: free gas on top, the oil (with any dissolved gas) below.
    private double FluidTopY => CellBottomY - State.CellVolume * PxPerV;
    private double OilTopY => CellBottomY - State.LiquidVolume * PxPerV;
    private double CapHeight => OilTopY - FluidTopY;
    private double PistonTopY => FluidTopY - PistonThickness;
    private static double StartY => CellBottomY - PxPerV;
    private double NeedleAngle => GaugeAngle(State.PressurePsia);
    private double ThermoFillHeight => 6 + Math.Clamp(State.TemperatureC / ThermoMaxC, 0, 1) * 62;
    private (double X, double Y) BubblePoint => (300, OilTopY + 13);

    // Hose from the valve on the piston to the pump neck, as a cubic Bézier so travelling gas can follow it.
    private (double X, double Y)[] HoseControls
    {
        get
        {
            var start = PistonTopY - 23;
            var rise = Math.Max(4, start - 46);
            return [(372, start), (372, rise), (PumpX, Math.Min(rise, 120)), (PumpX, PumpNeckTopY)];
        }
    }

    private string HosePath
    {
        get
        {
            var c = HoseControls;
            return $"M{F(c[0].X)} {F(c[0].Y)} C{F(c[1].X)} {F(c[1].Y)} {F(c[2].X)} {F(c[2].Y)} {F(c[3].X)} {F(c[3].Y)}";
        }
    }

    // Motion cues (arrows, flowing hose, rocking) appear only while a moving step is actually playing.
    private bool IsInjecting => Scene.Phase == SwellStoryPhase.Inject && Moving;
    private bool IsMixing => Scene.Phase == SwellStoryPhase.Mix && Moving;
    private bool IsMeasuring => Scene.Phase == SwellStoryPhase.Measure && Moving;
    private bool ShowRuler => Scene.Phase is SwellStoryPhase.Record or SwellStoryPhase.Results or SwellStoryPhase.Summary;
    private bool ShowGraphNote => Scene.Phase is SwellStoryPhase.Results or SwellStoryPhase.Summary;
    private string ValveText => State.ValveOpen ? "valve open" : "valve closed";
    private string TemperatureText => F(State.TemperatureC, "0.0");
    private string PressureText => Psi(State.PressurePsia);
    private string PressureNote => Scene.Phase switch
    {
        SwellStoryPhase.Inject when Moving => "holding steady",
        SwellStoryPhase.Mix when Moving => "rising",
        SwellStoryPhase.Measure when Moving => "falling",
        _ => State.FirstBubble ? "bubble point" : "steady",
    };

    // Highlight boxes in the cell drawing's 640 × 430 coordinates; the field has its own strip.
    private (double X, double Y, double Width, double Height)? CellSpotlight => Focus switch
    {
        SwellFocus.Gauge => (38, 18, 148, 206),
        SwellFocus.Thermometer => (62, 232, 136, 120),
        SwellFocus.Material => (30, 358, 200, 62),
        SwellFocus.Cell => (234, 30, 172, 372),
        SwellFocus.Valve => (354, PistonTopY - 34, 36, 36),
        SwellFocus.Piston => (240, PistonTopY - 6, 160, 26),
        SwellFocus.Pump => (500, 140, 80, 228),
        SwellFocus.GasCap => (240, FluidTopY - 4, 160, Math.Max(20, CapHeight + 8)),
        SwellFocus.Bubble when State.FirstBubble => (BubblePoint.X - 16, BubblePoint.Y - 14, 104, 32),
        SwellFocus.Bubble or SwellFocus.Liquid => (240, OilTopY - 6, 160, CellBottomY - OilTopY + 12),
        SwellFocus.Ruler => (390, OilTopY - 24, 76, CellBottomY - OilTopY + 30),
        _ => null,
    };

    private string CellDescription =>
        $"{Scene.Title}. Pressure {PressureText} psia, temperature {TemperatureText} °C. " +
        $"Cell size {F(State.CellVolume, "0.00")} and oil size {F(State.LiquidVolume, "0.00")} times the original oil. " +
        $"The {ValveText}. The cell holds {SwellStoryModel.OilDots} units of oil and {State.AddedDots} units of added gas " +
        $"({State.FreeDots} still free on top, {State.DissolvedDots} dissolved in the oil); {State.PumpDots} units are still in the pump." +
        (State.FirstBubble ? " A first gas bubble marks the bubble point." : "");

    private const string FieldDescription =
        "An oil field: gas is pushed down an injection well into the rock, where it meets the oil and some of it dissolves; " +
        "oil is produced from another well.";

    private string GraphDescription =>
        $"Bubble point against gas added, with {State.RecordedPoints.Count} recorded points: " +
        string.Join("; ", State.RecordedPoints.Select(p =>
            $"{F(p.AddedUnits, "0")} units added, {Psi(p.SaturationPsia)} psia, oil {F(p.SwollenVolume, "0.00")} times its original size")) + ".";

    private void GoToScene(int sceneIndex) => GoToStep(SwellStoryModel.FirstStepOf(sceneIndex));
    private void GoToChapter(int chapter) => GoToScene(Chapters[chapter].Scenes[0].Index);
    private void GoToSubStep(int part) => GoToScene(Chapters[ChapterIndex].Scenes[part].Index);

    private void ReplayMotion()
    {
        if (Scene.MotionCue is { } motion)
            GoToStep(SwellStoryModel.FirstStepOf(Scene.Index) + motion);
    }

    private static int ChapterOf(SwellStoryScene scene)
    {
        for (var index = 0; index < Chapters.Count; index++)
        {
            if (Chapters[index].Group == scene.Group)
                return index;
        }

        return 0;
    }

    private static string SubStepLabel(SwellStoryScene scene) => scene.Phase switch
    {
        SwellStoryPhase.Inject => "Add gas",
        SwellStoryPhase.Mix => "Squeeze & mix",
        SwellStoryPhase.Measure => "Find bubble point",
        SwellStoryPhase.Record => "Write it down",
        _ => scene.Title,
    };

    // Molecule layer: one dot per unit, each with a stable key so it glides instead of jumping. Oil and dissolved gas
    // share a 10 × 15 grid in the oil. A gas dot leaves the pump, follows the hose to the valve, gathers on top of the
    // oil, then moves into its own slot in the oil as it dissolves. Dots past the valve are drawn with the cell (so they
    // rock with it); dots in the pump or the hose are drawn outside it.
    private const double ValveShare = .75;

    private IEnumerable<(int Key, double X, double Y, bool Gas)> CellDots()
    {
        for (var key = 0; key < SwellStoryModel.OilDots; key++)
        {
            var slot = SlotPosition(DotSlots[key]);
            yield return (key, slot.X, slot.Y, false);
        }

        for (var gas = 0; gas < SwellStoryModel.GasDots; gas++)
        {
            if (Arrival(gas) < ValveShare)
                continue;
            var position = GasPosition(gas);
            yield return (SwellStoryModel.OilDots + gas, position.X, position.Y, true);
        }
    }

    private IEnumerable<(int Key, double X, double Y)> OutsideDots()
    {
        for (var gas = 0; gas < SwellStoryModel.GasDots; gas++)
        {
            if (Arrival(gas) >= ValveShare)
                continue;
            var position = GasPosition(gas);
            yield return (SwellStoryModel.OilDots + gas, position.X, position.Y);
        }
    }

    private (double X, double Y) GasPosition(int gas)
    {
        var key = SwellStoryModel.OilDots + gas;
        var dissolve = Dissolving(gas);
        if (dissolve > 0)
            return Toward(CapPosition(key), SlotPosition(DotSlots[key]), dissolve);

        var arrival = Arrival(gas);
        if (arrival <= 0)
            return PumpSlot(gas);
        if (arrival < .25)
            return Toward(PumpSlot(gas), (PumpX, PumpNeckTopY), arrival / .25);
        if (arrival < ValveShare)
            return HosePoint(1 - (arrival - .25) / (ValveShare - .25));
        return Toward((372, PistonTopY - 16), CapPosition(key), (arrival - ValveShare) / (1 - ValveShare));
    }

    // 0 in the pump, 1 on top of the oil. In an injection each dot of the portion departs when the gas counter passes
    // it (so the pump never shows a different count from the readings) and takes the rest of the motion's tail to arrive.
    private double Arrival(int gas)
    {
        if (Scene.Phase == SwellStoryPhase.Inject && PortionRank(gas) is { } rank)
        {
            var count = PortionCount;
            var departs = (rank + .5) * SwellStoryModel.InjectFlowShare / count;
            return Math.Clamp((State.Progress - departs) / (1 - SwellStoryModel.InjectFlowShare), 0, 1);
        }

        return gas < State.AddedUnits - 1e-9 ? 1 : 0;
    }

    // 0 free on top of the oil, 1 dissolved in its slot. While mixing, dots dissolve in a staggered wave that follows the
    // dissolved share, so a few move at once rather than one at a time.
    private double Dissolving(int gas)
    {
        if (Scene.Phase == SwellStoryPhase.Mix && PortionRank(gas) is { } rank)
        {
            var count = PortionCount;
            var share = 1 - State.FreeUnits / SwellStoryModel.PortionUnits(Scene.Round);
            var spread = Math.Max(3.0, count / 3.0);
            return Math.Clamp((share * (count + spread) - rank) / spread, 0, 1);
        }

        return gas < State.DissolvedUnits - 1e-9 ? 1 : 0;
    }

    private int PortionCount => SwellStoryModel.RoundUnits(SwellStoryModel.PortionUnits(Scene.Round));

    private int? PortionRank(int gas)
    {
        if (Scene.Round < 1)
            return null;
        var first = SwellStoryModel.RoundUnits(SwellStoryModel.Rounds[Scene.Round - 1].AddedUnits);
        var rank = gas - first;
        return rank >= 0 && rank < PortionCount ? rank : null;
    }

    private (double X, double Y) HosePoint(double t)
    {
        var c = HoseControls;
        var u = 1 - t;
        double Blend(double a, double b, double cc, double d) => u * u * u * a + 3 * u * u * t * b + 3 * u * t * t * cc + t * t * t * d;
        return (Blend(c[0].X, c[1].X, c[2].X, c[3].X), Blend(c[0].Y, c[1].Y, c[2].Y, c[3].Y));
    }

    // The pump empties from the top, next to its outlet.
    private static (double X, double Y) PumpSlot(int gas) =>
        (PumpX + (gas % PumpColumns - (PumpColumns - 1) / 2.0) * PumpDotSpacingX, PumpFirstRowY + gas / PumpColumns * PumpDotSpacingY);

    private double PumpFillHeight => State.PumpDots / (double)SwellStoryModel.GasDots * (PumpBottomY - PumpBodyTopY - 12);

    private (double X, double Y) SlotPosition(int slot)
    {
        var row = slot / GridColumns;
        var column = slot % GridColumns;
        var height = Math.Max(20, CellBottomY - OilTopY);
        return (CellCenterX + (column - (GridColumns - 1) / 2.0) * GridSpacingX,
            CellBottomY - (row + .5) * height / GridRows);
    }

    private (double X, double Y) CapPosition(int key)
    {
        var height = Math.Max(12, CapHeight);
        return (259 + Fraction(.5 + key * .6180339887) * 122, FluidTopY + 6 + Fraction(.5 + key * .4142135624) * (height - 12));
    }

    private static (double X, double Y) Toward((double X, double Y) from, (double X, double Y) to, double fraction) =>
        (from.X + (to.X - from.X) * fraction, from.Y + (to.Y - from.Y) * fraction);

    private static double Fraction(double value) => value - Math.Floor(value);

    // Slot per dot key: gas takes the 50 cells of a diagonal lattice (one in three), visited in a stride-17 order so each
    // portion spreads through the whole oil; oil keys take the other 100 cells.
    private static int[] BuildDotSlots()
    {
        var oilSlots = new List<int>();
        var gasSlots = new List<int>();
        for (var slot = 0; slot < GridColumns * GridRows; slot++)
        {
            var isGasCell = (slot % GridColumns + 2 * (slot / GridColumns)) % 3 == 0 && gasSlots.Count < SwellStoryModel.GasDots;
            (isGasCell ? gasSlots : oilSlots).Add(slot);
        }

        var slots = new int[SwellStoryModel.OilDots + SwellStoryModel.GasDots];
        for (var key = 0; key < SwellStoryModel.OilDots; key++)
            slots[key] = oilSlots[key];
        for (var gas = 0; gas < SwellStoryModel.GasDots; gas++)
            slots[SwellStoryModel.OilDots + gas] = gasSlots[gas * 17 % SwellStoryModel.GasDots];
        return slots;
    }

    // Linear dial, 0–6,000 psia over 270°.
    private static double GaugeAngle(double psia) => -135 + Math.Clamp(psia / GaugeMaxPsia, 0, 1) * 270;

    private static (double X, double Y) GaugePoint(double angleDegrees, double radius)
    {
        var radians = angleDegrees * Math.PI / 180;
        return (GaugeX + radius * Math.Sin(radians), GaugeY - radius * Math.Cos(radians));
    }

    // Graph: gas added on x (0–50 units per 100 of original oil), bubble point on y (2,500–6,000 psia).
    private static double GraphX(double added) => 56 + added / SwellStoryModel.TotalGasUnits * 216;
    private static double GraphY(double psia) => 170 - (Math.Clamp(psia, GraphMinPsia, GraphMaxPsia) - GraphMinPsia) / (GraphMaxPsia - GraphMinPsia) * 146;
    private string RecordedPolyline => string.Join(" ",
        State.RecordedPoints.Select(p => $"{F(GraphX(p.AddedUnits))},{F(GraphY(p.SaturationPsia))}"));
    private bool ShowLiveMarker => Scene.Phase is SwellStoryPhase.Inject or SwellStoryPhase.Mix or SwellStoryPhase.Measure;
    private double LiveLabelX => GraphX(State.AddedUnits) > 170 ? GraphX(State.AddedUnits) - 9 : GraphX(State.AddedUnits) + 9;
    private string LiveLabelAnchor => GraphX(State.AddedUnits) > 170 ? "end" : "start";
    // Recorded labels sit above their points, so the live label goes below its marker unless that would reach the axis.
    private double LiveLabelY => GraphY(State.PressurePsia) + 16 <= 166 ? GraphY(State.PressurePsia) + 16 : GraphY(State.PressurePsia) - 9;

    private static string Psi(double psia) => psia.ToString("N0", Inv);

    private static string F(double value, string format = "0.0") => value.ToString(format, Inv);
}
