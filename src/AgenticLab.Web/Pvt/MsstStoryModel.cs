using System.Globalization;

namespace AgenticLab.Web.Pvt;

/// <summary>
/// What one scene of the guided MSST story shows. Each separator stage is Expand (and cool) → Settle → Withdraw →
/// Record; <see cref="Results"/> turns the readings into Bo and GOR.
/// </summary>
internal enum MsstStoryPhase { Intro, Start, Expand, Settle, Withdraw, Record, Results, Summary }

/// <summary>The part of the drawing a tour step asks the viewer to look at; the page highlights it.</summary>
internal enum MsstFocus
{
    None, Field, Cell, Gauge, Thermometer, Valve, Piston, Bubble, Liquid, GasCap, Bottle, Material, Ruler, Graph,
}

/// <summary>One line of a scene: what to look at and one short sentence about it. A key idea closes a scene.</summary>
internal sealed record MsstStoryCue(MsstFocus Focus, string Text, bool IsKeyIdea);

/// <summary>
/// One narrated scene. Each <see cref="Cues"/> line becomes one tour step; <see cref="ScienceNote"/> states the
/// scene precisely. The step at <see cref="MotionCue"/> plays the scene's motion; earlier steps show the scene's
/// start state and later steps its end state. <see cref="Stage"/> is 1–3 for the separator stages, otherwise 0.
/// </summary>
internal sealed record MsstStoryScene(
    int Index, MsstStoryPhase Phase, int Stage, string Group, string Title,
    IReadOnlyList<MsstStoryCue> Cues, string ScienceNote, int? MotionCue);

/// <summary>One click of the guided tour: a single line of one scene.</summary>
internal sealed record MsstTourStep(int Index, int SceneIndex, int CueIndex, MsstStoryCue Cue, bool Moves)
{
    internal MsstStoryScene Scene => MsstStoryModel.Scenes[SceneIndex];
}

/// <summary>A recorded oil volume after stop <see cref="Stop"/> (0 = reservoir oil), at that stop's own conditions.</summary>
internal sealed record MsstStoryPoint(int Stop, double PressurePsia, double TemperatureC, double OilVolume);

/// <summary>
/// One separator stage (index 0 is the reservoir oil): its conditions, the expanded cell volume, the oil volume
/// after all gas is removed and the cumulative gas units removed.
/// </summary>
internal sealed record MsstStage(
    string Name, string ShortName, double PressurePsia, double TemperatureC,
    double ExpandedVolume, double OilVolume, double RemovedUnits);

/// <summary>
/// Everything the story renders at one instant. Volumes are relative to the reservoir oil. Material is in
/// illustrative units with a fixed charge of 100: 53 that stay liquid and 47 of gas dissolved in the oil.
/// <see cref="FreeUnits"/> is gas out of solution but still in the cell; <see cref="Settle"/> is how far it has risen
/// to the gas cap. <see cref="RemovedUnits"/> is gas that has left through the valve into a stage bottle.
/// <see cref="StopPosition"/> places the state on the graph's stop axis (0 = reservoir oil, 3 = stock tank).
/// </summary>
internal sealed record MsstStoryState(
    MsstStoryScene Scene, double Progress, double PressurePsia, double TemperatureC,
    double CellVolume, double LiquidVolume, double GasCapVolume,
    double FreeUnits, double RemovedUnits, double Settle, bool ValveOpen,
    IReadOnlyList<MsstStoryPoint> RecordedPoints, double StopPosition)
{
    internal double GasVolume => CellVolume - LiquidVolume;
    internal double DissolvedUnits => Math.Max(0, MsstStoryModel.InitialGasUnits - RemovedUnits - FreeUnits);
    internal double UnitsInCell => MsstStoryModel.TotalUnits - RemovedUnits;

    /// <summary>Dots in the bottles. Gas dots leave in key order, so a removed dot never changes identity.</summary>
    internal int RemovedDots => MsstStoryModel.RoundUnits(RemovedUnits);

    /// <summary>Free-gas dots still in the cell, rounded so that removed + free + dissolved is always 47.</summary>
    internal int FreeDots => MsstStoryModel.RoundUnits(RemovedUnits + FreeUnits) - RemovedDots;

    internal int DissolvedDots => MsstStoryModel.GasDots - RemovedDots - FreeDots;

    /// <summary>Dots in the bottle of stage 1–3: the removed dots that belong to that stage.</summary>
    internal int BottleDots(int stage) =>
        Math.Clamp(RemovedDots - MsstStoryModel.RoundUnits(MsstStoryModel.Stages[stage - 1].RemovedUnits), 0,
            MsstStoryModel.RoundUnits(MsstStoryModel.StageUnits(stage)));
}

/// <summary>
/// Pure scene/progress → state mapping for the guided multi-stage separator test story. The stages come from
/// <see cref="PvtExperiments"/> ("separator"), so the story and the MSST workbench cannot disagree. During an
/// expansion the cell volume and the temperature change linearly in time and the pressure follows P ∝ V^−γ, with γ
/// fitted to the stage's two equilibrium states; oil volume and released gas follow the pressure drop. During a
/// withdrawal pressure, temperature and oil are fixed and removed gas is proportional to the gas volume pushed out,
/// which is exact at constant pressure and temperature. The reservoir oil is taken to be saturated.
/// </summary>
internal static class MsstStoryModel
{
    internal const double TotalUnits = 100;
    internal const double InitialGasUnits = 47;
    internal const int OilDots = 53;
    internal const int GasDots = 47;
    /// <summary>Duration of a moving tour step at normal speed.</summary>
    internal const double MotionSeconds = 6;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly string[] StageNames = ["Separator 1", "Separator 2", "Stock tank"];
    private static readonly string[] StageShortNames = ["Sep 1", "Sep 2", "Tank"];
    private static readonly PvtExperiment Experiment =
        PvtExperiments.Find("separator") ?? throw new InvalidOperationException("The MSST sequence is missing.");

    /// <summary>The reservoir oil (index 0) followed by the separator stages of the MSST workbench.</summary>
    internal static IReadOnlyList<MsstStage> Stages { get; } = ReadStages();

    /// <summary>Number of separator stages, the stock tank included.</summary>
    internal static int StageCount => Stages.Count - 1;

    internal static double ReservoirPsia => Stages[0].PressurePsia;
    internal static double ReservoirTemperatureC => Stages[0].TemperatureC;

    /// <summary>Stock-tank oil volume per reservoir oil volume.</summary>
    internal static double StockTankOilVolume => Stages[^1].OilVolume;

    /// <summary>Oil formation volume factor: reservoir oil volume per stock-tank oil volume.</summary>
    internal static double Bo => 1 / StockTankOilVolume;

    /// <summary>Every oil reading: the reservoir oil, then each stage at its own conditions.</summary>
    internal static IReadOnlyList<MsstStoryPoint> AllRecordedPoints { get; } =
        Stages.Select((stage, index) => new MsstStoryPoint(index, stage.PressurePsia, stage.TemperatureC, stage.OilVolume))
            .ToArray();

    /// <summary>The ordered scenes: intro, start, the separator stages, the results and the summary.</summary>
    internal static IReadOnlyList<MsstStoryScene> Scenes { get; } = BuildScenes();

    /// <summary>The guided tour: every line of every scene, in order.</summary>
    internal static IReadOnlyList<MsstTourStep> Steps { get; } = BuildSteps();

    internal static int RoundUnits(double units) => (int)Math.Round(units, MidpointRounding.AwayFromZero);

    /// <summary>Gas units removed at one stage (1–3).</summary>
    internal static double StageUnits(int stage) => Stages[stage].RemovedUnits - Stages[stage - 1].RemovedUnits;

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

    /// <summary>Whether the graph shows the Bo result: from the results scene's key idea onwards.</summary>
    internal static bool BoVisibleAt(int stepIndex)
    {
        var step = Steps[Math.Clamp(stepIndex, 0, Steps.Count - 1)];
        return step.Scene.Phase == MsstStoryPhase.Summary ||
            (step.Scene.Phase == MsstStoryPhase.Results && step.CueIndex == step.Scene.Cues.Count - 1);
    }

    /// <summary>The story state at a scene and a progress between 0 and 1 (clamped).</summary>
    internal static MsstStoryState StateAt(int sceneIndex, double progress)
    {
        var scene = Scenes[Math.Clamp(sceneIndex, 0, Scenes.Count - 1)];
        var p = double.IsFinite(progress) ? Math.Clamp(progress, 0, 1) : 0;
        var start = Stages[0];
        var last = Stages[^1];
        switch (scene.Phase)
        {
            case MsstStoryPhase.Intro:
            case MsstStoryPhase.Start:
                return new(scene, p, start.PressurePsia, start.TemperatureC, start.OilVolume, start.OilVolume, 0, 0, 0, 0,
                    false, Points(1), 0);
            case MsstStoryPhase.Expand:
            {
                var before = Stages[scene.Stage - 1];
                var after = Stages[scene.Stage];
                var volume = Lerp(before.OilVolume, after.ExpandedVolume, p);
                var gamma = Math.Log(before.PressurePsia / after.PressurePsia) / Math.Log(after.ExpandedVolume / before.OilVolume);
                var pressure = p >= 1 ? after.PressurePsia : before.PressurePsia * Math.Pow(volume / before.OilVolume, -gamma);
                var share = (before.PressurePsia - pressure) / (before.PressurePsia - after.PressurePsia);
                var liquid = Math.Min(volume, Lerp(before.OilVolume, after.OilVolume, share));
                return new(scene, p, pressure, Lerp(before.TemperatureC, after.TemperatureC, p), volume, liquid, 0,
                    StageUnits(scene.Stage) * share, before.RemovedUnits, 0, false, Points(scene.Stage), scene.Stage - 1 + share);
            }
            case MsstStoryPhase.Settle:
            {
                var before = Stages[scene.Stage - 1];
                var after = Stages[scene.Stage];
                var gas = after.ExpandedVolume - after.OilVolume;
                return new(scene, p, after.PressurePsia, after.TemperatureC, after.ExpandedVolume, after.OilVolume, gas * p,
                    StageUnits(scene.Stage), before.RemovedUnits, p, false, Points(scene.Stage), scene.Stage);
            }
            case MsstStoryPhase.Withdraw:
            {
                var before = Stages[scene.Stage - 1];
                var after = Stages[scene.Stage];
                var volume = Lerp(after.ExpandedVolume, after.OilVolume, p);
                var units = StageUnits(scene.Stage);
                return new(scene, p, after.PressurePsia, after.TemperatureC, volume, after.OilVolume, volume - after.OilVolume,
                    units * (1 - p), before.RemovedUnits + units * p, 1, p < 1, Points(scene.Stage), scene.Stage);
            }
            case MsstStoryPhase.Record:
            {
                var after = Stages[scene.Stage];
                return new(scene, p, after.PressurePsia, after.TemperatureC, after.OilVolume, after.OilVolume, 0, 0,
                    after.RemovedUnits, 1, false, Points(scene.Stage + 1), scene.Stage);
            }
            default:
                return new(scene, p, last.PressurePsia, last.TemperatureC, last.OilVolume, last.OilVolume, 0, 0,
                    last.RemovedUnits, 1, false, Points(Stages.Count), StageCount);
        }
    }

    private static IReadOnlyList<MsstStoryPoint> Points(int count) =>
        AllRecordedPoints.Take(Math.Clamp(count, 0, AllRecordedPoints.Count)).ToArray();

    // Exact at both ends, so a finished scene lands precisely on the next scene's start values.
    private static double Lerp(double from, double to, double fraction) =>
        fraction <= 0 ? from : fraction >= 1 ? to : from + (to - from) * fraction;

    // The workbench lists the reservoir oil, then a Flash (expand) and a Separate (withdraw) snapshot per stage.
    private static MsstStage[] ReadStages()
    {
        var steps = Experiment.Steps;
        var stages = new List<MsstStage>
        {
            new("Reservoir oil", "Feed", steps[0].PressurePsia, steps[0].TemperatureC, steps[0].CellVolume,
                steps[0].LiquidVolume, steps[0].MolesRemoved),
        };
        for (var index = 1; index + 1 < steps.Count; index += 2)
        {
            var expand = steps[index];
            var withdraw = steps[index + 1];
            var number = stages.Count - 1;
            stages.Add(new(
                number < StageNames.Length ? StageNames[number] : $"Stage {number + 1}",
                number < StageShortNames.Length ? StageShortNames[number] : $"St {number + 1}",
                withdraw.PressurePsia, withdraw.TemperatureC, expand.CellVolume, withdraw.LiquidVolume, withdraw.MolesRemoved));
        }

        return [.. stages];
    }

    private static MsstTourStep[] BuildSteps() =>
        Scenes.SelectMany(scene => scene.Cues.Select((cue, cueIndex) => (scene, cue, cueIndex)))
            .Select((item, index) => new MsstTourStep(
                index, item.scene.Index, item.cueIndex, item.cue, item.scene.MotionCue == item.cueIndex))
            .ToArray();

    private static string Psi(double value) => value < 100 ? value.ToString("0.0", Inv) : value.ToString("N0", Inv);
    private static string Num(double value, string format = "0") => value.ToString(format, Inv);

    /// <summary>"1 unit" or "8 units": the count of gas units as the narration says it.</summary>
    internal static string UnitsText(double units) => RoundUnits(units) == 1 ? "1 unit" : $"{Num(units)} units";

    private static string Verb(double units, string one, string many) => RoundUnits(units) == 1 ? one : many;

    private static List<MsstStoryScene> BuildScenes()
    {
        var scenes = new List<MsstStoryScene>();

        void Add(MsstStoryPhase phase, int stage, string group, string title, string science,
            int? motionCue, (MsstFocus Focus, string Text)? key, params (MsstFocus Focus, string Text)[] lines)
        {
            var cues = lines.Select(line => new MsstStoryCue(line.Focus, line.Text, false)).ToList();
            if (key is { } idea)
                cues.Add(new(idea.Focus, idea.Text, true));
            scenes.Add(new(scenes.Count, phase, stage, group, title, cues, science, motionCue));
        }

        var start = Stages[0];
        var last = Stages[^1];
        var p0 = Psi(start.PressurePsia);
        var t0 = Num(start.TemperatureC);
        var gas = Num(InitialGasUnits);
        var oil = Num(TotalUnits - InitialGasUnits);
        var tank = Num(StockTankOilVolume, "0.00");
        var bo = Num(Bo, "0.00");
        var split = string.Join(", ", Enumerable.Range(1, StageCount).Select(s => $"{UnitsText(StageUnits(s))} at {Stages[s].ShortName}"));

        Add(MsstStoryPhase.Intro, 0, "Well to tank", "From the well to the tank",
            "A multi-stage separator test (MSST, or separator test) flashes a reservoir oil sample through a series of " +
            "pressure and temperature stages that copy the field's separator train. At each stage the free gas is removed " +
            "and only the liquid goes on to the next stage. The last stage is the stock tank at standard conditions. " +
            "One laboratory cell plays every stage in turn; it is not a flowing separator.",
            null, (MsstFocus.Field, "The question: how much oil is still left when it reaches the tank?"),
            (MsstFocus.Field, "Oil from a well does not go straight into a tank. On the way it passes big steel vessels called separators."),
            (MsstFocus.Field, "Each stop has less squeeze and is cooler than the one before. At each stop, gas comes out and is sent away."),
            (MsstFocus.Field, "It is like opening a soda in a few small steps and pouring off the fizz each time."),
            (MsstFocus.Cell, "In the lab, one small cell plays every stop, one after another."));

        Add(MsstStoryPhase.Start, 0, "Start", "Start: oil from deep underground",
            $"Initial state: the oil sample at {p0} psia and {t0} °C. In this example the oil is taken to be saturated (at " +
            "its bubble point), as separator tests normally start, so gas leaves as soon as the pressure falls. An " +
            "undersaturated oil would first expand as a single liquid, with no bubbles, until it reached its bubble point. " +
            $"Volumes are relative to this oil. Material: {Num(TotalUnits)} illustrative units, {gas} of them gas dissolved " +
            $"in the oil; the other {oil} stay liquid even in the stock tank.",
            null, null,
            (MsstFocus.Material, $"The cell holds {Num(TotalUnits)} units, one dot each: {oil} oil (brown) and {gas} gas dissolved in the oil (blue)."),
            (MsstFocus.Gauge, $"The gauge shows {p0} psia and the thermometer {t0} °C: the squeeze and heat the oil had underground."),
            (MsstFocus.Liquid, "This oil holds all the gas it can, so gas starts to come out as soon as the squeeze drops."),
            (MsstFocus.Bottle, "Three empty bottles wait: one for the gas of each stop, so the lab can count it."),
            (MsstFocus.Graph, "First point on the graph: the oil's size now. We call it 1 and compare every later size with it."));

        for (var s = 1; s <= StageCount; s++)
        {
            var before = Stages[s - 1];
            var after = Stages[s];
            var group = after.ShortName;
            var isTank = s == StageCount;
            var first = s == 1;
            var p = Psi(after.PressurePsia);
            var t = Num(after.TemperatureC, "0.#");
            var units = UnitsText(StageUnits(s));
            var size = Num(after.OilVolume, "0.00");
            var dissolved = InitialGasUnits - after.RemovedUnits;
            var where = isTank ? "the stock tank" : after.Name;

            var expandScience =
                $"The cell is taken to {where} conditions with the valve closed: from {Psi(before.PressurePsia)} psia and " +
                $"{Num(before.TemperatureC, "0.#")} °C to {p} psia and {t} °C" +
                (isTank ? " (60 °F, standard conditions)" : "") + ". Gas comes out of solution, and the oil shrinks from " +
                $"{Num(before.OilVolume, "0.00")} to {size}, both because that gas was part of the liquid and because the oil " +
                $"cools. The cell grows to {Num(after.ExpandedVolume, "0.00")}. In the lab the conditions are set and the cell " +
                "is brought to equilibrium; here the pressure path is a smooth fit between the two equilibrium states, the " +
                "temperature changes evenly in time, and the gas released is drawn in proportion to the pressure drop.";
            if (first)
                Add(MsstStoryPhase.Expand, s, group, "Stop 1: less squeeze, cooler", expandScience, 1,
                    (MsstFocus.Bubble, "Less squeeze makes gas come out. Most of the gas leaves at this first stop."),
                    (MsstFocus.Field, $"Stop 1 is {after.Name}. We pull the piston up and cool the cell to copy it. The valve stays closed."),
                    (MsstFocus.Bubble, $"Watch: the gauge falls to {p} psia, the thermometer to {t} °C, and {units} of gas bubble out."),
                    (MsstFocus.Liquid, "The oil shrinks: the gas that left was part of it, and cooler oil takes less room."));
            else if (isTank)
                Add(MsstStoryPhase.Expand, s, group, "Last stop: the stock tank", expandScience, 1, null,
                    (MsstFocus.Field, $"Stop {s} is the stock tank, at everyday conditions: {p} psia and {t} °C (60 °F)."),
                    (MsstFocus.Bubble, $"Watch the gauge and thermometer fall: only {units} of gas is left to bubble out."));
            else
                Add(MsstStoryPhase.Expand, s, group, $"Stop {s}: {after.Name}", expandScience, 1, null,
                    (MsstFocus.Field, $"Stop {s} is {after.Name}. Only the oil came along; the gas from stop {s - 1} stays in its bottle."),
                    (MsstFocus.Bubble, $"Watch the gauge fall to {p} psia and the thermometer to {t} °C: another {units} of gas {Verb(StageUnits(s), "bubbles", "bubble")} out."));

            const string settleScience =
                "The cell is left to reach equilibrium, then oil and gas separate. Gas is less dense, so it collects on top. " +
                "Pressure, temperature and amounts do not change; only where the gas sits.";
            if (first)
                Add(MsstStoryPhase.Settle, s, group, "Rest: gas rises", settleScience, 1, null,
                    (MsstFocus.Cell, "We let the cell rest so the oil and the gas can separate, just like in a real separator."),
                    (MsstFocus.GasCap, "Watch the bubbles rise. Gas is lighter than oil, so it gathers on top."));
            else
                Add(MsstStoryPhase.Settle, s, group, "Rest: gas rises", settleScience, 0, null,
                    (MsstFocus.GasCap, "Watch the bubbles rise to the top."));

            var withdrawScience =
                $"With the valve open, the piston is pushed down at constant {p} psia and {t} °C until all the free gas has " +
                $"left; bottle {s} receives {units} of gas. The lab measures this gas at standard conditions, and its gravity; per " +
                "barrel of stock-tank oil it gives this stage's separator GOR. The oil left behind is what goes on to the next stage.";
            if (first)
                Add(MsstStoryPhase.Withdraw, s, group, "Send the gas away", withdrawScience, 1,
                    (MsstFocus.Liquid, "Only the oil goes on to the next stop. Its gas never comes back."),
                    (MsstFocus.Valve, "Now the valve opens, and ALL of the gas goes out to bottle 1."),
                    (MsstFocus.Piston, $"Watch the piston push down while the gauge stays at {p} psia and the thermometer at {t} °C."),
                    (MsstFocus.Bottle, $"Count them: {units} of gas in bottle 1, as many dots as units. A real separator sends this gas down a pipe."));
            else
                Add(MsstStoryPhase.Withdraw, s, group, "Send the gas away", withdrawScience, 0, null,
                    (MsstFocus.Bottle, $"Valve open: watch {Verb(StageUnits(s), "the last", "all")} {units} of gas go to bottle {s}, while pressure and temperature stay put."),
                    (MsstFocus.Piston, "The piston stops at the oil, and the valve closes."));

            var recordScience =
                $"Measured: oil volume {size} relative to the reservoir oil, at {p} psia and {t} °C. " +
                (isTank
                    ? "This is the stock-tank oil; the lab also measures its density (API gravity). All the illustrative gas has left."
                    : $"{UnitsText(dissolved)} of gas {Verb(dissolved, "is", "are")} still dissolved and {Verb(dissolved, "travels", "travel")} on with the oil to the next stage.");
            if (isTank)
                Add(MsstStoryPhase.Record, s, group, "Write it down: tank oil", recordScience, null, null,
                    (MsstFocus.Ruler, $"The ruler reads the tank oil: {size} of the starting size. This is the stock-tank oil."),
                    (MsstFocus.Material, "Count the dots: no gas is left in the oil. Every blue dot is in a bottle."),
                    (MsstFocus.Graph, "The last point goes on the graph."));
            else if (first)
                Add(MsstStoryPhase.Record, s, group, "Write it down", recordScience, null, null,
                    (MsstFocus.Ruler, $"The ruler reads the oil: {size} of the starting size, at {p} psia and {t} °C."),
                    (MsstFocus.Graph, "That reading becomes a new point on the graph."),
                    (MsstFocus.Material, $"Count the dots: {UnitsText(dissolved)} of gas {Verb(dissolved, "is", "are")} still dissolved, and {Verb(dissolved, "it travels", "they travel")} on with the oil."));
            else
                Add(MsstStoryPhase.Record, s, group, "Write it down", recordScience, null, null,
                    (MsstFocus.Graph, $"The oil now measures {size}. A new point goes on the graph."));
        }

        Add(MsstStoryPhase.Results, 0, "Results", "What the lab learned",
            $"Oil formation volume factor Bo = V(reservoir oil) / V(stock-tank oil) = 1 / {tank} ≈ {bo} reservoir barrels " +
            "per stock-tank barrel, here at the bubble point. The gas from each stage, measured at standard conditions per " +
            "stock-tank barrel, is that stage's separator GOR; their sum is the oil's solution GOR. This story counts gas " +
            $"in illustrative units ({split}) rather than scf/STB, and names the gas gravity and oil density without computing them.",
            null, (MsstFocus.Graph, $"Bo ≈ {bo}: {bo} barrels of oil underground fill 1 barrel in the tank."),
            (MsstFocus.Ruler, $"The oil started at 1 and reached the tank at {tank}: it shrank by {Num((1 - StockTankOilVolume) * 100)}%."),
            (MsstFocus.Bottle, $"The bottles show where the gas left: {split}."),
            (MsstFocus.Bottle, "The lab measures each bottle's gas and how heavy it is, and how dense the tank oil is. Gas per barrel of tank oil is called GOR."));

        Add(MsstStoryPhase.Summary, 0, "Summary", "Summary",
            "Separator tests start from the bubble-point oil and follow stages chosen to match the field's separator train. " +
            "Their Bo and GOR refer to stock-tank oil and are used to adjust differential liberation (DLE) results, which " +
            "refer to residual oil at reservoir temperature, to the field's surface process. The result depends on the " +
            "separator conditions, so labs usually run several first-stage pressures. This story uses one example fluid " +
            $"and one schedule, with illustrative numbers; the last stage is shown at standard conditions ({Psi(last.PressurePsia)} psia, 60 °F).",
            null, (MsstFocus.Ruler, "Bo and GOR from this test tell engineers how many tank barrels the oil underground will make."),
            (MsstFocus.Field, "Each stop is cooler with less squeeze, gas leaves at every stop, and only the oil goes on."),
            (MsstFocus.Graph, "DLE stays hot and takes gas away in many small steps; this test follows the oil's real trip to the tank."),
            (MsstFocus.Bottle, "Labs often repeat the test with other separator pressures, to find the one that leaves the most oil in the tank."));

        return scenes;
    }
}
