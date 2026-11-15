using System.Globalization;

namespace AgenticLab.Web.Pvt;

/// <summary>What one scene of the guided CCE story shows. Steps below the bubble point add a Settle scene.</summary>
internal enum CceStoryPhase { Intro, Start, Expand, Settle, Record, FindBubblePoint, Summary }

/// <summary>The part of the drawing a tour step asks the viewer to look at; the page highlights it.</summary>
internal enum CceFocus
{
    None, Rock, Soda, Sample, Cell, Gauge, Thermometer, Seal, VbLine, Piston, Magnifier, Bubble, Liquid, GasCap,
    Material, Graph,
}

/// <summary>One line of a scene: what to look at and one short sentence about it. A key idea closes a scene.</summary>
internal sealed record CceStoryCue(CceFocus Focus, string Text, bool IsKeyIdea);

/// <summary>
/// One narrated scene. Each <see cref="Cues"/> line becomes one tour step; <see cref="ScienceNote"/> states the
/// scene precisely. The step at <see cref="MotionCue"/> plays the scene's motion; earlier steps show the scene's
/// start state and later steps its end state.
/// </summary>
internal sealed record CceStoryScene(
    int Index, CceStoryPhase Phase, int Step, string Group, string Title,
    IReadOnlyList<CceStoryCue> Cues, string ScienceNote, int? MotionCue);

/// <summary>One click of the guided tour: a single line of one scene.</summary>
internal sealed record CceTourStep(int Index, int SceneIndex, int CueIndex, CceStoryCue Cue, bool Moves)
{
    internal CceStoryScene Scene => CceStoryModel.Scenes[SceneIndex];
}

/// <summary>A recorded CCE reading: pressure and total cell volume relative to Vb.</summary>
internal sealed record CceStoryPoint(double PressurePsia, double RelativeVolume);

/// <summary>A straight line P = Intercept + Slope · V on the pressure–volume graph.</summary>
internal sealed record CceLine(double InterceptPsia, double SlopePsiaPerVb)
{
    internal double PressureAt(double relativeVolume) => InterceptPsia + SlopePsiaPerVb * relativeVolume;
}

/// <summary>
/// Everything the story renders at one instant. Volumes are relative to Vb (the bubble-point volume). Material is
/// in illustrative units with a fixed charge of 100, of which 40 start as gas dissolved in the oil.
/// <see cref="Settle"/> is how far the bubbles released before this instant have risen to the gas cap.
/// </summary>
internal sealed record CceStoryState(
    CceStoryScene Scene, double Progress, double PressurePsia, double TemperatureC,
    double CellVolume, double LiquidVolume, double GasCapVolume,
    double ReleasedUnits, double SettledUnitsBefore, double Settle, IReadOnlyList<CceStoryPoint> RecordedPoints)
{
    internal double GasVolume => CellVolume - LiquidVolume;
    internal double DispersedGasVolume => GasVolume - GasCapVolume;
    internal double DissolvedUnits => CceStoryModel.InitialGasUnits - ReleasedUnits;

    /// <summary>One dot per unit; released gas dots are the first gas keys, so a freed dot never changes identity.</summary>
    internal int ReleasedDots => CceStoryModel.RoundUnits(ReleasedUnits);

    /// <summary>Dots that were already in the gas cap when the current step began.</summary>
    internal int SettledDotsBefore => CceStoryModel.RoundUnits(SettledUnitsBefore);
}

/// <summary>
/// Pure scene/progress → state mapping for the guided constant-composition-expansion story. Pressure, total volume
/// and liquid volume come from <see cref="CceExperimentModel"/>, so the story and the CCE demo cannot disagree.
/// During an expansion the cell volume changes linearly in time and the pressure is the model's equilibrium value at
/// that volume. Released gas is illustrative: it grows linearly from zero at the bubble point to 40 units at zero
/// pressure, which keeps the free-gas density roughly proportional to pressure.
/// </summary>
internal static class CceStoryModel
{
    internal const double TotalUnits = 100;
    internal const double InitialGasUnits = 40;
    internal const int OilDots = 60;
    internal const int GasDots = 40;
    internal const double TemperatureC = 90;
    /// <summary>Duration of a moving tour step at normal speed.</summary>
    internal const double MotionSeconds = 6;
    internal static readonly double[] StagePressures = [5000, 4000, 3000, 2000, 1000];

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly CceStoryPoint[] AllPoints = StagePressures
        .Select(pressure => new CceStoryPoint(pressure, VolumeAt(pressure))).ToArray();

    /// <summary>Extra readings every 250 psia, as a real test with finer steps would produce.</summary>
    internal static IReadOnlyList<CceStoryPoint> DensePoints { get; } = Enumerable.Range(0, 17)
        .Select(index => 5000 - index * 250.0).Select(pressure => new CceStoryPoint(pressure, VolumeAt(pressure))).ToArray();

    /// <summary>Least-squares straight line through the dense readings at or above the bubble point.</summary>
    internal static CceLine AboveBendLine { get; } = FitAbove();

    /// <summary>Straight line through the first two dense readings below the bubble point (2,750 and 2,500 psia).</summary>
    internal static CceLine BelowBendLine { get; } = LineThrough(VolumeAt(2750), 2750, VolumeAt(2500), 2500);

    /// <summary>Where the two straight lines cross: the graphical bubble-point estimate.</summary>
    internal static CceStoryPoint BendCrossing { get; } = Cross(AboveBendLine, BelowBendLine);

    /// <summary>The ordered scenes: intro, start, the four steps, finding the bubble point and the summary.</summary>
    internal static IReadOnlyList<CceStoryScene> Scenes { get; } = BuildScenes();

    /// <summary>The guided tour: every line of every scene, in order.</summary>
    internal static IReadOnlyList<CceTourStep> Steps { get; } = BuildSteps();

    /// <summary>Number of pressure steps in the illustrative sequence.</summary>
    internal static int StepCount => StagePressures.Length - 1;

    internal static double BubblePointPsia => CceExperimentModel.BubblePointPsi;

    /// <summary>Every recorded reading of the coarse sequence, starting at 5,000 psia.</summary>
    internal static IReadOnlyList<CceStoryPoint> AllRecordedPoints => AllPoints;

    /// <summary>Gas units out of solution at a pressure: zero at and above Pb, rising linearly to 40 at zero pressure.</summary>
    internal static double ReleasedUnitsAt(double pressurePsia) =>
        pressurePsia >= BubblePointPsia ? 0 : InitialGasUnits * (BubblePointPsia - pressurePsia) / BubblePointPsia;

    internal static int RoundUnits(double units) => (int)Math.Round(units, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Scene progress shown at a tour step. A moving step maps its animation fraction (0–1) to progress; steps
    /// before it hold the scene's start state and steps after it the end state.
    /// </summary>
    internal static double ProgressAt(int stepIndex, double motionFraction)
    {
        var step = Steps[Math.Clamp(stepIndex, 0, Steps.Count - 1)];
        if (step.Moves)
            return double.IsFinite(motionFraction) ? Math.Clamp(motionFraction, 0, 1) : 0;
        return step.Scene.MotionCue is { } motion && step.CueIndex < motion ? 0 : 1;
    }

    /// <summary>The first tour step of a scene.</summary>
    internal static int FirstStepOf(int sceneIndex) =>
        Steps.First(step => step.SceneIndex == Math.Clamp(sceneIndex, 0, Scenes.Count - 1)).Index;

    /// <summary>
    /// How much of the bubble-point construction the graph shows at a tour step: 0 none, 1 the dense points,
    /// 2 plus the line above the bend, 3 plus the line below it, 4 plus their crossing.
    /// </summary>
    internal static int BendRevealAt(int stepIndex)
    {
        var step = Steps[Math.Clamp(stepIndex, 0, Steps.Count - 1)];
        return step.Scene.Phase switch
        {
            CceStoryPhase.FindBubblePoint => Math.Min(4, step.CueIndex + 1),
            CceStoryPhase.Summary => 4,
            _ => 0,
        };
    }

    /// <summary>The story state at a scene and a progress between 0 and 1 (clamped).</summary>
    internal static CceStoryState StateAt(int sceneIndex, double progress)
    {
        var scene = Scenes[Math.Clamp(sceneIndex, 0, Scenes.Count - 1)];
        var p = double.IsFinite(progress) ? Math.Clamp(progress, 0, 1) : 0;
        switch (scene.Phase)
        {
            case CceStoryPhase.Intro:
                return Equilibrium(scene, p, StagePressures[0], 0, 1, 0);
            case CceStoryPhase.Start:
                return Equilibrium(scene, p, StagePressures[0], 0, 1, 1);
            case CceStoryPhase.Expand:
            {
                var before = StagePressures[scene.Step - 1];
                var after = StagePressures[scene.Step];
                var settledBefore = ReleasedUnitsAt(before);
                if (p <= 0)
                    return Equilibrium(scene, p, before, settledBefore, 0, scene.Step);
                if (p >= 1)
                    return Equilibrium(scene, p, after, settledBefore, 0, scene.Step);
                var volume = VolumeAt(before) + (VolumeAt(after) - VolumeAt(before)) * p;
                var pressure = CceExperimentModel.PressureAtRelativeVolume(
                    Math.Clamp(volume, CceExperimentModel.MinimumRelativeVolume, CceExperimentModel.MaximumRelativeVolume));
                return State(scene, p, pressure, volume, settledBefore, 0, scene.Step);
            }
            case CceStoryPhase.Settle:
                return Equilibrium(scene, p, StagePressures[scene.Step], ReleasedUnitsAt(StagePressures[scene.Step - 1]), p, scene.Step);
            case CceStoryPhase.Record:
                return Equilibrium(scene, p, StagePressures[scene.Step], ReleasedUnitsAt(StagePressures[scene.Step]), 1, scene.Step + 1);
            default:
                return Equilibrium(scene, p, StagePressures[^1], ReleasedUnitsAt(StagePressures[^1]), 1, AllPoints.Length);
        }
    }

    private static CceStoryState Equilibrium(
        CceStoryScene scene, double progress, double pressure, double settledBefore, double settle, int pointCount) =>
        State(scene, progress, pressure, VolumeAt(pressure), settledBefore, settle, pointCount);

    // All free gas is at one pressure and temperature, so its volume splits between cap and bubbles in proportion to
    // the units in each.
    private static CceStoryState State(
        CceStoryScene scene, double progress, double pressure, double volume, double settledBefore, double settle, int pointCount)
    {
        var liquid = CceExperimentModel.LiquidRelativeVolumeAtPressure(
            Math.Clamp(pressure, CceExperimentModel.MinimumPressurePsi, CceExperimentModel.MaximumPressurePsi));
        liquid = Math.Min(liquid, volume);
        var released = ReleasedUnitsAt(pressure);
        var settledBeforeUnits = Math.Min(settledBefore, released);
        var capUnits = settledBeforeUnits + settle * (released - settledBeforeUnits);
        var gas = volume - liquid;
        var cap = released > 0 ? gas * capUnits / released : 0;
        return new(scene, progress, pressure, TemperatureC, volume, liquid, cap, released, settledBeforeUnits, settle,
            AllPoints[..Math.Min(pointCount, AllPoints.Length)]);
    }

    private static double VolumeAt(double pressure) => CceExperimentModel.RelativeVolumeAtPressure(pressure);

    private static CceLine FitAbove()
    {
        var points = DensePoints.Where(point => point.PressurePsia >= BubblePointPsia).ToArray();
        var meanV = points.Average(point => point.RelativeVolume);
        var meanP = points.Average(point => point.PressurePsia);
        var sxy = points.Sum(point => (point.RelativeVolume - meanV) * (point.PressurePsia - meanP));
        var sxx = points.Sum(point => (point.RelativeVolume - meanV) * (point.RelativeVolume - meanV));
        var slope = sxy / sxx;
        return new(meanP - slope * meanV, slope);
    }

    private static CceLine LineThrough(double v1, double p1, double v2, double p2)
    {
        var slope = (p2 - p1) / (v2 - v1);
        return new(p1 - slope * v1, slope);
    }

    private static CceStoryPoint Cross(CceLine a, CceLine b)
    {
        var volume = (b.InterceptPsia - a.InterceptPsia) / (a.SlopePsiaPerVb - b.SlopePsiaPerVb);
        return new(a.PressureAt(volume), volume);
    }

    private static CceTourStep[] BuildSteps() =>
        Scenes.SelectMany(scene => scene.Cues.Select((cue, cueIndex) => (scene, cue, cueIndex)))
            .Select((item, index) => new CceTourStep(
                index, item.scene.Index, item.cueIndex, item.cue, item.scene.MotionCue == item.cueIndex))
            .ToArray();

    private static string Psi(double value) => value.ToString("N0", Inv);
    private static string Num(double value, string format = "0") => value.ToString(format, Inv);

    private static List<CceStoryScene> BuildScenes()
    {
        var scenes = new List<CceStoryScene>();

        void Add(CceStoryPhase phase, int step, string group, string title, string science,
            int? motionCue, (CceFocus Focus, string Text)? key, params (CceFocus Focus, string Text)[] lines)
        {
            var cues = lines.Select(line => new CceStoryCue(line.Focus, line.Text, false)).ToList();
            if (key is { } idea)
                cues.Add(new(idea.Focus, idea.Text, true));
            scenes.Add(new(scenes.Count, phase, step, group, title, cues, science, motionCue));
        }

        var t = Num(TemperatureC);
        var pb = Psi(BubblePointPsia);
        var start = AllPoints[0];
        Add(CceStoryPhase.Intro, 0, "Rock to lab", "Oil with gas hidden inside",
            "The fluid is a black oil above its bubble point: one liquid phase, with the dissolved gas part of that liquid. " +
            "A representative sample is loaded into a PVT cell at reservoir temperature. In a constant composition expansion " +
            "(CCE, also called constant mass expansion) the cell is never opened, so the overall composition never changes.",
            null, (CceFocus.Cell, "In this test the lab cell stays closed. Nothing goes in or out: we only give the oil more room."),
            (CceFocus.Rock, "Deep underground, some rock is like a hard sponge. Its tiny holes are full of oil."),
            (CceFocus.Rock, "Down there the oil is hot and squeezed very hard. Gas is dissolved in it, like sugar in tea."),
            (CceFocus.Soda, "It is like soda with the cap on: the gas is mixed into the liquid, so you can't see any bubbles."),
            (CceFocus.Sample, "Scientists bring a sample of the oil to the lab, to learn when its gas starts to bubble out."));

        Add(CceStoryPhase.Start, 0, "Start", "Start: only oil, squeezed hard",
            $"Initial state: undersaturated oil at {Psi(start.PressurePsia)} psia and {t} °C. Volumes are reported relative " +
            $"to Vb, the volume at the bubble point; here V = {Num(start.RelativeVolume, "0.000")} Vb. Material: " +
            $"{Num(TotalUnits)} illustrative units, {Num(InitialGasUnits)} of them dissolved gas.",
            null, null,
            (CceFocus.Cell, $"The cell holds {Num(TotalUnits)} units of material, one dot each: {OilDots} oil (brown) and {GasDots} dissolved gas (blue)."),
            (CceFocus.Gauge, $"The gauge shows a big squeeze: {Psi(start.PressurePsia)} psia. That is more than the oil needs to keep its gas dissolved."),
            (CceFocus.Thermometer, $"The thermometer is locked at {t} °C. The temperature never changes in this test."),
            (CceFocus.Seal, "The piston is sealed: no valve, no flask. Everything stays inside, so the mix never changes. That is why it is called constant composition."),
            (CceFocus.Graph, "We write down the first point: the pressure and the cell's size."),
            (CceFocus.VbLine, "The dashed line marks Vb, the size at the bubble point. The lab only finds it at the end; we show it now to help you."));

        for (var s = 1; s <= StepCount; s++)
        {
            var group = $"Step {s}";
            var before = AllPoints[s - 1];
            var after = AllPoints[s];
            var p = Psi(after.PressurePsia);
            var v = Num(after.RelativeVolume, after.RelativeVolume < 1.1 ? "0.000" : "0.00");
            var released = ReleasedUnitsAt(after.PressurePsia);
            var dots = RoundUnits(released);
            var liquid = CceExperimentModel.LiquidRelativeVolumeAtPressure(after.PressurePsia);
            var gas = after.RelativeVolume - liquid;
            var expandScience = after.PressurePsia > BubblePointPsia
                ? $"Closed, isothermal expansion from {Psi(before.PressurePsia)} to {p} psia. Above the bubble point the oil is a " +
                  "single liquid with a small isothermal compressibility (here about 1.2 × 10⁻⁵ 1/psi), so V/Vb = exp(−c(P − Pb)) " +
                  $"rises only from {Num(before.RelativeVolume, "0.000")} to {v}. The magnifier enlarges this change 12 times."
                : after.PressurePsia == BubblePointPsia
                    ? $"At Pb = {pb} psia the oil is saturated: an infinitesimal amount of gas appears. The bubble is drawn much " +
                      "larger than it really is. In this example a step lands exactly on Pb; in a real test Pb usually lies between two steps."
                    : $"Closed, isothermal expansion from {Psi(before.PressurePsia)} to {p} psia. Below Pb dissolved gas comes out of " +
                      "solution and the total volume grows quickly. The gauge shows the equilibrium pressure for each cell size; a real " +
                      "cell that is not mixed can briefly read differently (supersaturation), which is why labs agitate the cell.";

            switch (s)
            {
                case 1:
                    Add(CceStoryPhase.Expand, s, group, "Step 1: give the oil more room", expandScience, 1,
                        (CceFocus.Magnifier, "Oil is stiff. A big drop in squeeze makes it only a tiny bit bigger."),
                        (CceFocus.Seal, "Step 1. The cell is still sealed."),
                        (CceFocus.Piston, $"We pull the piston up until the gauge reads {p} psia."),
                        (CceFocus.Magnifier, $"The squeeze fell by 1,000 psia, but the oil grew only {Num((after.RelativeVolume / before.RelativeVolume - 1) * 100, "0.0")}%. You need the magnifier to see it."));
                    break;
                case 2:
                    Add(CceStoryPhase.Expand, s, group, "Step 2: a little more room", expandScience, 1,
                        (CceFocus.Bubble, "The pressure where the first bubble appears is called the bubble point."),
                        (CceFocus.Seal, "Step 2. Sealed again."),
                        (CceFocus.Piston, $"Pull the piston up until the gauge reads {p} psia."),
                        (CceFocus.Bubble, "Look! The very first tiny bubble of gas appears."));
                    break;
                case 3:
                    Add(CceStoryPhase.Expand, s, group, "Step 3: below the bubble point", expandScience, 1,
                        (CceFocus.Cell, "Below the bubble point the cell's contents grow much faster for the same drop in squeeze."),
                        (CceFocus.Seal, "Step 3. Still sealed: nothing can get out."),
                        (CceFocus.Piston, $"Pull the piston up until the gauge reads {p} psia."),
                        (CceFocus.Bubble, "Bubbles appear all through the oil: gas is coming out of it."),
                        (CceFocus.Piston, "The piston had to move much further this time. Gas needs lots of room."));
                    break;
                default:
                    Add(CceStoryPhase.Expand, s, group, $"Step {s}: even less squeeze", expandScience, 1, null,
                        (CceFocus.Seal, $"Step {s}. Sealed."),
                        (CceFocus.Piston, $"Pull the piston up until the gauge reads {p} psia."),
                        (CceFocus.Bubble, "More bubbles come out of the oil. The gas on top grows too: it has less squeeze."));
                    break;
            }

            if (after.PressurePsia < BubblePointPsia)
            {
                var settleScience =
                    "The cell is agitated to reach equilibrium, then gravity separates the phases: free gas above, oil below. " +
                    $"Total material is unchanged (closed cell). At {p} psia the oil occupies {Num(liquid, "0.00")} Vb, smaller than " +
                    $"before because dissolved gas left it, and the free gas {Num(gas, "0.00")} Vb.";
                var settleTitle = $"Step {s}: shake, then let it settle";
                if (s == 3)
                {
                    Add(CceStoryPhase.Settle, s, group, settleTitle, settleScience, 1, null,
                        (CceFocus.Cell, "The lab shakes the cell so the gas and oil can share out evenly."),
                        (CceFocus.GasCap, "Then it rests. The bubbles rise and gather on top as a layer of gas."),
                        (CceFocus.Material, $"{dots} units of gas came out of the oil. All {Num(TotalUnits)} units are still in the cell."),
                        (CceFocus.Liquid, "The oil got a bit smaller, because some of its gas left it."));
                }
                else
                {
                    Add(CceStoryPhase.Settle, s, group, settleTitle, settleScience, 1, null,
                        (CceFocus.Cell, "Shake the cell, then let it rest."),
                        (CceFocus.GasCap, "The new bubbles rise and join the gas on top."),
                        (CceFocus.Material, $"Now {dots} units are in the gas and {GasDots - dots} are still dissolved. Still {Num(TotalUnits)} in total."),
                        (CceFocus.Liquid, $"The oil shrank again, to {Num(liquid, "0.00")} Vb."));
                }
            }

            var recordScience = after.PressurePsia >= BubblePointPsia
                ? $"Recorded: P = {p} psia, V/Vb = {Num(after.RelativeVolume, "0.0000")}. " +
                  (after.PressurePsia == BubblePointPsia
                      ? "By definition V/Vb = 1 at the bubble point; every other volume is divided by this one."
                      : "A windowed cell confirms the sample is still a single phase.")
                : $"Recorded: P = {p} psia, total V/Vb = {Num(after.RelativeVolume, "0.000")} (oil {Num(liquid, "0.000")}, gas " +
                  $"{Num(gas, "0.000")}). CCE reports the total volume; a windowed cell can also read the oil volume.";
            var recordTitle = $"Step {s}: write it down";
            switch (s)
            {
                case 1:
                    Add(CceStoryPhase.Record, s, group, recordTitle, recordScience, null, null,
                        (CceFocus.Graph, $"New point: {p} psia, size {v} Vb."),
                        (CceFocus.Liquid, $"Still no bubbles. All {GasDots} units of gas are still dissolved in the oil."));
                    break;
                case 2:
                    Add(CceStoryPhase.Record, s, group, recordTitle, recordScience, null, null,
                        (CceFocus.Graph, $"New point: {p} psia, size exactly {Num(after.RelativeVolume, "0.000")} Vb."),
                        (CceFocus.VbLine, "The piston has reached the dashed line. This size, at the bubble point, is called Vb."));
                    break;
                case 3:
                    Add(CceStoryPhase.Record, s, group, recordTitle, recordScience, null, null,
                        (CceFocus.Graph, $"New point: {p} psia, size {v} Vb. The line has bent!"),
                        (CceFocus.GasCap, "Now the cell holds two layers: gas on top, oil below."));
                    break;
                default:
                    Add(CceStoryPhase.Record, s, group, recordTitle, recordScience, null, null,
                        (CceFocus.Graph, $"New point: {p} psia, size {v} Vb: about twice the bubble-point size!"),
                        (CceFocus.GasCap, $"The gas takes more room than the oil now, though it is only {dots} of the {Num(TotalUnits)} units."));
                    break;
            }
        }

        var crossing = Psi(Math.Round(BendCrossing.PressurePsia / 10) * 10);
        Add(CceStoryPhase.FindBubblePoint, 0, "Bubble point", "Finding the bubble point from the graph",
            "The bubble point is read where the single-phase and two-phase trends change slope. Here a least-squares line through " +
            $"the 3,000–5,000 psia points and a line through the 2,750 and 2,500 psia points cross at about {crossing} psia, a little " +
            $"below the true {pb} psia because the two-phase curve bends. Closer pressure steps near the bend, or a windowed cell, " +
            "sharpen the estimate. Below Pb, labs often smooth the data with the Y-function, Y = (Pb − P) / (P (V/Vb − 1)).",
            null, (CceFocus.Cell, "A cell without a window finds the bubble point from this bend. A cell with a window can also see the first bubble."),
            (CceFocus.Graph, "A real test takes many more steps. The faint dots are extra points every 250 psia."),
            (CceFocus.Graph, "Above the bubble point the points make a steep, straight line: the oil barely grows."),
            (CceFocus.Graph, "Below it, they lean over: freed gas takes up lots of room."),
            (CceFocus.Graph, $"The two lines cross near {crossing} psia, close to the real bubble point, {pb} psia."));

        var end = ReleasedUnitsAt(StagePressures[^1]);
        Add(CceStoryPhase.Summary, 0, "Summary", "What the test tells us",
            "CCE outputs: the bubble-point pressure, relative volume V/Vb versus pressure, the oil's compressibility above Pb and, in a " +
            "windowed cell, the oil volume below Pb. Because the freed gas stays with the oil, CCE follows a closed (flash) liberation. " +
            "For a gas condensate the same test finds the dew point instead. This fluid is illustrative, not lab data.",
            null, (CceFocus.Cell, "In a CCE nothing ever leaves the cell. Only the room, and so the squeeze, changes."),
            (CceFocus.Material, $"Start and end: {Num(TotalUnits)} units in the cell. Nothing ever left."),
            (CceFocus.Liquid, $"But the oil shrank: {RoundUnits(end)} units of its gas came out and made a gas layer."),
            (CceFocus.Graph, $"The graph shows the bubble point ({pb} psia) and how much the contents grow below it."),
            (CceFocus.Rock, "In a reservoir the same happens when production lowers the pressure: gas starts to bubble out of the oil in the rock."));
        return scenes;
    }
}
