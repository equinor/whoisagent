using System.Globalization;

namespace AgenticLab.Web.Pvt;

/// <summary>
/// What one scene of the guided DLE story shows. Each pressure stage is Expand → Settle → Withdraw → Record;
/// <see cref="LastStep"/> and <see cref="Cool"/> are story-only and bring the oil to standard conditions.
/// </summary>
internal enum DleStoryPhase { Intro, Start, Expand, Settle, Withdraw, Record, LastStep, Cool, Summary }

/// <summary>The part of the drawing a tour step asks the viewer to look at; the page highlights it.</summary>
internal enum DleFocus
{
    None, Rock, Soda, Sample, Cell, Gauge, Thermometer, Valve, Piston, Bubble, Liquid, GasCap, Flask, Material, Ruler,
    Graph,
}

/// <summary>One line of a scene: what to look at and one short sentence about it. A key idea closes a scene.</summary>
internal sealed record DleStoryCue(DleFocus Focus, string Text, bool IsKeyIdea);

/// <summary>
/// One narrated scene. Each <see cref="Cues"/> line becomes one tour step; <see cref="ScienceNote"/> states the
/// scene precisely. The step at <see cref="MotionCue"/> plays the scene's motion; earlier steps show the scene's
/// start state and later steps its end state. <see cref="Stage"/> is 1–4 for the pressure stages, otherwise 0.
/// </summary>
internal sealed record DleStoryScene(
    int Index, DleStoryPhase Phase, int Stage, string Group, string Title,
    IReadOnlyList<DleStoryCue> Cues, string ScienceNote, int? MotionCue);

/// <summary>One click of the guided tour: a single line of one scene.</summary>
internal sealed record DleTourStep(int Index, int SceneIndex, int CueIndex, DleStoryCue Cue, bool Moves)
{
    internal DleStoryScene Scene => DleStoryModel.Scenes[SceneIndex];
}

/// <summary>A recorded DLE reading: pressure and oil volume relative to the oil at the bubble point.</summary>
internal sealed record DleStoryPoint(double PressurePsia, double OilVolume)
{
    /// <summary>Differential oil formation volume factor: this oil volume per volume of residual oil.</summary>
    internal double Bod => OilVolume / DleStoryModel.ResidualOilVolume;
}

/// <summary>One equilibrium pressure stage: expanded cell volume, oil volume and cumulative gas units removed after it.</summary>
internal sealed record DleStage(double PressurePsia, double ExpandedVolume, double OilVolume, double RemovedUnits);

/// <summary>
/// Everything the story renders at one instant. Volumes are relative to the oil at the bubble point. Material is in
/// illustrative units with a fixed charge of 100: 53 that stay liquid and 47 of gas dissolved in the oil.
/// <see cref="FreeUnits"/> is gas out of solution but still in the cell; <see cref="Settle"/> is how far it has risen
/// to the gas cap. <see cref="RemovedUnits"/> is gas that has left through the valve into the flask.
/// </summary>
internal sealed record DleStoryState(
    DleStoryScene Scene, double Progress, double PressurePsia, double TemperatureC,
    double CellVolume, double LiquidVolume, double GasCapVolume,
    double FreeUnits, double RemovedUnits, double Settle, bool ValveOpen,
    IReadOnlyList<DleStoryPoint> RecordedPoints, bool ResidualMeasured)
{
    internal double GasVolume => CellVolume - LiquidVolume;
    internal double DissolvedUnits => Math.Max(0, DleStoryModel.InitialGasUnits - RemovedUnits - FreeUnits);
    internal double UnitsInCell => DleStoryModel.TotalUnits - RemovedUnits;

    /// <summary>Dots in the flask. Gas dots leave in key order, so a removed dot never changes identity.</summary>
    internal int RemovedDots => DleStoryModel.RoundUnits(RemovedUnits);

    /// <summary>Free-gas dots still in the cell, rounded so that removed + free + dissolved is always 47.</summary>
    internal int FreeDots => DleStoryModel.RoundUnits(RemovedUnits + FreeUnits) - RemovedDots;

    internal int DissolvedDots => DleStoryModel.GasDots - RemovedDots - FreeDots;
}

/// <summary>
/// Pure scene/progress → state mapping for the guided differential-liberation story. The four pressure stages come
/// from <see cref="PvtExperiments"/> ("dle"), so the story and the DLE workbench cannot disagree. During an expansion
/// the cell volume changes linearly in time and the pressure follows P ∝ V^−γ, with γ fitted to the stage's two
/// equilibrium states; oil volume and released gas follow the pressure drop. During a withdrawal the pressure and
/// oil are fixed and removed gas is proportional to the gas volume pushed out, which is exact at constant pressure
/// and temperature. The atmospheric step and the cooling to 60 °F are story-only and illustrative.
/// </summary>
internal static class DleStoryModel
{
    internal const double TotalUnits = 100;
    internal const double InitialGasUnits = 47;
    internal const int OilDots = 53;
    internal const int GasDots = 47;
    internal const double AtmosphericPsia = 14.7;
    internal const double StandardTemperatureC = 15.6;
    /// <summary>Oil volume after the last step at atmospheric pressure and reservoir temperature (story-only).</summary>
    internal const double OilAtAtmospheric = .64;
    /// <summary>Residual oil: the oil left at atmospheric pressure after cooling to 60 °F (story-only).</summary>
    internal const double ResidualOilVolume = .61;
    /// <summary>Gas units that leave during the last step, so that no dissolved gas remains.</summary>
    internal const double LastStepUnits = 7;
    /// <summary>Duration of a moving tour step at normal speed.</summary>
    internal const double MotionSeconds = 6;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly PvtExperiment Experiment =
        PvtExperiments.Find("dle") ?? throw new InvalidOperationException("The DLE sequence is missing.");

    /// <summary>The bubble-point start (index 0) followed by the four pressure stages of the DLE workbench.</summary>
    internal static IReadOnlyList<DleStage> Stages { get; } = ReadStages();

    internal static double TemperatureC => Experiment.Steps[0].TemperatureC;
    internal static double BubblePointPsia => Stages[0].PressurePsia;

    /// <summary>Number of pressure stages before the story-only last step.</summary>
    internal static int StageCount => Stages.Count - 1;

    /// <summary>Every oil reading at reservoir temperature: the stages, then atmospheric pressure.</summary>
    internal static IReadOnlyList<DleStoryPoint> AllRecordedPoints { get; } =
    [
        .. Stages.Select(stage => new DleStoryPoint(stage.PressurePsia, stage.OilVolume)),
        new(AtmosphericPsia, OilAtAtmospheric),
    ];

    /// <summary>The residual oil reading, at atmospheric pressure and 60 °F.</summary>
    internal static DleStoryPoint ResidualPoint { get; } = new(AtmosphericPsia, ResidualOilVolume);

    /// <summary>The ordered scenes: intro, start, the four stages, the last step, cooling and the summary.</summary>
    internal static IReadOnlyList<DleStoryScene> Scenes { get; } = BuildScenes();

    /// <summary>The guided tour: every line of every scene, in order.</summary>
    internal static IReadOnlyList<DleTourStep> Steps { get; } = BuildSteps();

    internal static int RoundUnits(double units) => (int)Math.Round(units, MidpointRounding.AwayFromZero);

    /// <summary>Gas units removed in one stage (1–4).</summary>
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

    /// <summary>Whether the graph shows the Bod scale: from the cooling scene's key idea onwards.</summary>
    internal static bool BodVisibleAt(int stepIndex)
    {
        var step = Steps[Math.Clamp(stepIndex, 0, Steps.Count - 1)];
        return step.Scene.Phase == DleStoryPhase.Summary ||
            (step.Scene.Phase == DleStoryPhase.Cool && step.CueIndex == step.Scene.Cues.Count - 1);
    }

    /// <summary>The story state at a scene and a progress between 0 and 1 (clamped).</summary>
    internal static DleStoryState StateAt(int sceneIndex, double progress)
    {
        var scene = Scenes[Math.Clamp(sceneIndex, 0, Scenes.Count - 1)];
        var p = double.IsFinite(progress) ? Math.Clamp(progress, 0, 1) : 0;
        var t = TemperatureC;
        var start = Stages[0];
        var last = Stages[^1];
        switch (scene.Phase)
        {
            case DleStoryPhase.Intro:
            case DleStoryPhase.Start:
                return new(scene, p, start.PressurePsia, t, start.OilVolume, start.OilVolume, 0, 0, 0, 0, false, Points(1), false);
            case DleStoryPhase.Expand:
            {
                var before = Stages[scene.Stage - 1];
                var after = Stages[scene.Stage];
                var volume = Lerp(before.OilVolume, after.ExpandedVolume, p);
                var gamma = Math.Log(before.PressurePsia / after.PressurePsia) / Math.Log(after.ExpandedVolume / before.OilVolume);
                var pressure = p >= 1 ? after.PressurePsia : before.PressurePsia * Math.Pow(volume / before.OilVolume, -gamma);
                var share = (before.PressurePsia - pressure) / (before.PressurePsia - after.PressurePsia);
                var liquid = Math.Min(volume, Lerp(before.OilVolume, after.OilVolume, share));
                return new(scene, p, pressure, t, volume, liquid, 0, StageUnits(scene.Stage) * share, before.RemovedUnits, 0,
                    false, Points(scene.Stage), false);
            }
            case DleStoryPhase.Settle:
            {
                var before = Stages[scene.Stage - 1];
                var after = Stages[scene.Stage];
                var gas = after.ExpandedVolume - after.OilVolume;
                return new(scene, p, after.PressurePsia, t, after.ExpandedVolume, after.OilVolume, gas * p,
                    StageUnits(scene.Stage), before.RemovedUnits, p, false, Points(scene.Stage), false);
            }
            case DleStoryPhase.Withdraw:
            {
                var before = Stages[scene.Stage - 1];
                var after = Stages[scene.Stage];
                var volume = Lerp(after.ExpandedVolume, after.OilVolume, p);
                var units = StageUnits(scene.Stage);
                return new(scene, p, after.PressurePsia, t, volume, after.OilVolume, volume - after.OilVolume,
                    units * (1 - p), before.RemovedUnits + units * p, 1, p < 1, Points(scene.Stage), false);
            }
            case DleStoryPhase.Record:
            {
                var after = Stages[scene.Stage];
                return new(scene, p, after.PressurePsia, t, after.OilVolume, after.OilVolume, 0, 0, after.RemovedUnits, 1,
                    false, Points(scene.Stage + 1), false);
            }
            case DleStoryPhase.LastStep:
            {
                // Gas is removed as it forms, so the cell holds only oil and the piston follows the oil surface.
                var liquid = Lerp(last.OilVolume, OilAtAtmospheric, p);
                return new(scene, p, Lerp(last.PressurePsia, AtmosphericPsia, p), t, liquid, liquid, 0, 0,
                    last.RemovedUnits + LastStepUnits * p, 1, p < 1, Points(p >= 1 ? StageCount + 2 : StageCount + 1), false);
            }
            case DleStoryPhase.Cool:
            {
                var liquid = Lerp(OilAtAtmospheric, ResidualOilVolume, p);
                return new(scene, p, AtmosphericPsia, Lerp(t, StandardTemperatureC, p), liquid, liquid, 0, 0, InitialGasUnits, 1,
                    false, Points(StageCount + 2), p >= 1);
            }
            default:
                return new(scene, p, AtmosphericPsia, StandardTemperatureC, ResidualOilVolume, ResidualOilVolume, 0, 0,
                    InitialGasUnits, 1, false, Points(StageCount + 2), true);
        }
    }

    private static IReadOnlyList<DleStoryPoint> Points(int count) =>
        AllRecordedPoints.Take(Math.Clamp(count, 0, AllRecordedPoints.Count)).ToArray();

    // Exact at both ends, so a finished scene lands precisely on the next scene's start values.
    private static double Lerp(double from, double to, double fraction) =>
        fraction <= 0 ? from : fraction >= 1 ? to : from + (to - from) * fraction;

    // The workbench lists the start, then an Expand and a Withdraw snapshot per stage.
    private static DleStage[] ReadStages()
    {
        var steps = Experiment.Steps;
        var stages = new List<DleStage> { new(steps[0].PressurePsia, steps[0].CellVolume, steps[0].LiquidVolume, steps[0].MolesRemoved) };
        for (var index = 1; index + 1 < steps.Count; index += 2)
        {
            var expand = steps[index];
            var withdraw = steps[index + 1];
            stages.Add(new(withdraw.PressurePsia, expand.CellVolume, withdraw.LiquidVolume, withdraw.MolesRemoved));
        }

        return [.. stages];
    }

    private static DleTourStep[] BuildSteps() =>
        Scenes.SelectMany(scene => scene.Cues.Select((cue, cueIndex) => (scene, cue, cueIndex)))
            .Select((item, index) => new DleTourStep(
                index, item.scene.Index, item.cueIndex, item.cue, item.scene.MotionCue == item.cueIndex))
            .ToArray();

    private static string Psi(double value) => value.ToString("N0", Inv);
    private static string Num(double value, string format = "0") => value.ToString(format, Inv);

    private static List<DleStoryScene> BuildScenes()
    {
        var scenes = new List<DleStoryScene>();

        void Add(DleStoryPhase phase, int stage, string group, string title, string science,
            int? motionCue, (DleFocus Focus, string Text)? key, params (DleFocus Focus, string Text)[] lines)
        {
            var cues = lines.Select(line => new DleStoryCue(line.Focus, line.Text, false)).ToList();
            if (key is { } idea)
                cues.Add(new(idea.Focus, idea.Text, true));
            scenes.Add(new(scenes.Count, phase, stage, group, title, cues, science, motionCue));
        }

        var t = Num(TemperatureC);
        var pb = Psi(BubblePointPsia);
        var gas = Num(InitialGasUnits);
        var oil = Num(TotalUnits - InitialGasUnits);
        var last = Stages[^1];

        Add(DleStoryPhase.Intro, 0, "Rock to lab", "Oil that loses its gas",
            "Differential liberation (DLE, also called differential vaporization) is run on a black-oil sample at reservoir " +
            "temperature, starting at its bubble point. At each pressure step all of the gas that comes out of solution is " +
            "removed at constant pressure, so the oil left in the cell changes from step to step. It is meant to approximate " +
            "a reservoir below its bubble point, where freed gas moves faster than the oil and leaves it behind.",
            null, (DleFocus.Cell, "In this test, every bit of gas that comes out is taken away. We follow the oil that is left."),
            (DleFocus.Rock, "Deep underground, oil sits in the tiny holes of rock, like water in a hard sponge."),
            (DleFocus.Rock, "It is hot and squeezed hard, so gas stays dissolved in it, like the fizz in a closed soda."),
            (DleFocus.Soda, "Open the soda a little, let the fizz out, close it again. Each time it gets flatter."),
            (DleFocus.Rock, "A reservoir does something similar: as pressure falls, gas bubbles out and flows away from the oil."),
            (DleFocus.Sample, "Scientists bring a sample of the oil to the lab to copy this, one step at a time."));

        Add(DleStoryPhase.Start, 0, "Start", "Start: oil full of gas",
            $"Initial state: saturated oil at its bubble point, {pb} psia and {t} °C. Volumes are given relative to this " +
            $"bubble-point oil. Material: {Num(TotalUnits)} illustrative units, {gas} of them gas dissolved in the oil; " +
            $"the other {oil} stay liquid even at room conditions.",
            null, null,
            (DleFocus.Cell, $"The cell holds {Num(TotalUnits)} units of material, one dot each: {oil} oil (brown) and {gas} dissolved gas (blue)."),
            (DleFocus.Gauge, $"The gauge shows {pb} psia: the bubble point. The oil holds all the gas it can. Any lower, and gas comes out."),
            (DleFocus.Thermometer, $"The thermometer is locked at {t} °C, the reservoir temperature, until the very end."),
            (DleFocus.Valve, "On top of the piston is a valve. It leads to a flask, and it is closed now."),
            (DleFocus.Flask, "The flask will catch the gas we take out, so the lab can count it and test it."),
            (DleFocus.Graph, "First point on the graph: the oil's size now. We call it 1 and compare every later size with it."));

        for (var s = 1; s <= StageCount; s++)
        {
            var group = $"Step {s}";
            var before = Stages[s - 1];
            var after = Stages[s];
            var p = Psi(after.PressurePsia);
            var units = Num(StageUnits(s));
            var size = Num(after.OilVolume, "0.00");
            var dissolved = Num(InitialGasUnits - after.RemovedUnits);
            var first = s == 1;

            var expandScience =
                $"The cell is expanded with the valve closed, from {Psi(before.PressurePsia)} to {p} psia at {t} °C. Below the " +
                $"bubble point gas comes out of solution, and the oil shrinks from {Num(before.OilVolume, "0.00")} to {size} " +
                $"because that gas was part of the liquid. The cell grows to {Num(after.ExpandedVolume, "0.00")}. The pressure " +
                "path between the two equilibrium states is a smooth fit, and the gas released is drawn in proportion to the pressure drop.";
            if (first)
                Add(DleStoryPhase.Expand, s, group, "More room: gas comes out", expandScience, 1,
                    (DleFocus.Bubble, "Less squeeze below the bubble point means gas comes out of the oil."),
                    (DleFocus.Piston, "Step 1: we pull the piston up to give the oil more room. The valve stays closed."),
                    (DleFocus.Bubble, $"Watch the gauge fall to {p} psia while bubbles appear: {units} units of gas leave the oil."),
                    (DleFocus.Liquid, "The oil part shrinks a little, because the gas that left was part of the liquid."));
            else
                Add(DleStoryPhase.Expand, s, group, "More room again", expandScience, 1, null,
                    (DleFocus.Piston, $"Step {s}: more room again. The valve stays closed."),
                    (DleFocus.Bubble, $"Watch the gauge fall to {p} psia: {units} more units of gas bubble out."));

            const string settleScience =
                "The lab rocks the cell until oil and gas are in equilibrium, then lets them separate. Gas is less dense, so it " +
                "collects on top. Pressure, temperature and amounts do not change; only where the gas sits.";
            if (first)
                Add(DleStoryPhase.Settle, s, group, "Rest: gas rises", settleScience, 1, null,
                    (DleFocus.Cell, "We let the cell rest so the oil and the gas can separate."),
                    (DleFocus.GasCap, "Watch the bubbles rise. Gas is lighter than oil, so it gathers on top."));
            else
                Add(DleStoryPhase.Settle, s, group, "Rest: gas rises", settleScience, 0, null,
                    (DleFocus.GasCap, "Watch the bubbles rise to the top."));

            var withdrawScience =
                $"With the valve open, the piston is pushed down at constant pressure ({p} psia) until all free gas has left. " +
                $"In DLE the whole gas phase is removed, so the piston stops at the oil surface. {units} units go to the flask, " +
                "where the lab measures the gas amount at standard conditions, its gravity and composition, and works out its Z-factor.";
            if (first)
                Add(DleStoryPhase.Withdraw, s, group, "Let ALL the gas out", withdrawScience, 1,
                    (DleFocus.Liquid, "This is the big difference from CCE: the gas is taken away, so the oil can never take it back."),
                    (DleFocus.Valve, "Now the valve opens. This time we let out ALL of the gas, every last bubble."),
                    (DleFocus.Piston, $"Watch the piston push down just fast enough to keep the pressure at {p} psia."),
                    (DleFocus.Flask, $"{units} dots went to the flask: {units} units of gas taken out."),
                    (DleFocus.Piston, "The piston stops when it touches the oil. Only oil is left, and the valve closes."));
            else
                Add(DleStoryPhase.Withdraw, s, group, "Let ALL the gas out", withdrawScience, 0, null,
                    (DleFocus.Flask, $"Valve open: watch all {units} units of gas go to the flask, while the pressure stays at {p} psia."),
                    (DleFocus.Piston, "The piston stops at the oil. Only oil is left, and the valve closes."));

            var recordScience =
                $"Measured: oil volume {size} relative to the bubble-point oil. Gas removed so far: " +
                $"{Num(after.RemovedUnits)} of {gas} units; {dissolved} are still dissolved. Later these readings become Bod " +
                "(oil volume per residual-oil volume) and Rsd (gas still dissolved per residual-oil volume).";
            if (first)
                Add(DleStoryPhase.Record, s, group, "Write it down", recordScience, null, null,
                    (DleFocus.Ruler, $"We measure the oil: {size} times its starting size. It shrank {Num((1 - after.OilVolume) * 100)}%."),
                    (DleFocus.Graph, "The new point goes on the graph."),
                    (DleFocus.Flask, "The lab also tests the gas in the flask: how much there is, how heavy it is, and its Z-factor."));
            else if (s < StageCount)
                Add(DleStoryPhase.Record, s, group, "Write it down", recordScience, null, null,
                    (DleFocus.Graph, $"The oil is now {size} times its starting size. Its point goes on the graph."));
            else
                Add(DleStoryPhase.Record, s, group, "Write it down", recordScience, null,
                    (DleFocus.Material, $"After {StageCount} steps, {Num(after.RemovedUnits)} of the {gas} gas units are gone. {dissolved} are still dissolved."),
                    (DleFocus.Graph, $"The oil is now {size} times its starting size. Its point goes on the graph."));
        }

        var atm = Num(AtmosphericPsia, "0.0");
        var lastUnits = Num(LastStepUnits);
        Add(DleStoryPhase.LastStep, 0, "Last step", "Down to air pressure",
            $"Story-only step (the workbench stops at {Psi(last.PressurePsia)} psia): the pressure is lowered to atmospheric, " +
            $"{atm} psia, at {t} °C, and gas is removed as it forms. It is drawn as one slow, continuous vent; a lab may instead " +
            $"do one more expand-and-remove step. The oil shrinks from {Num(last.OilVolume, "0.00")} to {Num(OilAtAtmospheric, "0.00")} " +
            $"and the last {lastUnits} dissolved units leave, so no gas remains in the oil (Rsd = 0 here by definition).",
            1, null,
            (DleFocus.Gauge, $"Last step: we lower the pressure all the way to the air pressure around us, {atm} psia."),
            (DleFocus.Valve, $"The valve stays open and the piston follows the oil, so gas leaves as soon as it forms. Watch the last {lastUnits} units go."),
            (DleFocus.Material, $"No gas is left in the oil now. All {gas} gas units are in the flask."),
            (DleFocus.Graph, $"We write this point down too: {Num(OilAtAtmospheric, "0.00")}."));

        var residual = Num(ResidualOilVolume, "0.00");
        Add(DleStoryPhase.Cool, 0, "Last step", "Cool to room temperature",
            $"The oil left at atmospheric pressure is cooled from {t} °C to {Num(StandardTemperatureC, "0.0")} °C (60 °F). Like " +
            $"most liquids it contracts as it cools: here by about 0.06% per °C, from {Num(OilAtAtmospheric, "0.00")} to {residual}. " +
            "This residual oil is the reference volume for Bod and Rsd. The numbers are illustrative.",
            1, (DleFocus.Graph, $"Every oil size is now compared with this residual oil. That ratio is called Bod."),
            (DleFocus.Thermometer, $"Finally, the lab cools the oil from {t} °C to {Num(StandardTemperatureC, "0.0")} °C (60 °F), a standard temperature."),
            (DleFocus.Thermometer, "Watch the thermometer fall. Cold oil shrinks a little, like most liquids do."),
            (DleFocus.Ruler, $"What is left is called the residual oil: {residual} times the oil we started with."));

        var bods = string.Join(", ", AllRecordedPoints.Select(point => $"{Psi(point.PressurePsia)} psia {Num(point.Bod, "0.00")}"));
        Add(DleStoryPhase.Summary, 0, "What we learned", "Same oil, different path",
            $"Bod = Vo / Vresidual: {bods}; residual oil 1.00. Rsd falls from {gas} units at the bubble point to zero at " +
            "standard conditions. DLE describes a differential path; engineers usually correct its Bod and Rsd with a separator " +
            "test before using them as the reservoir oil's formation volume factor (Bo) and solution gas–oil ratio (Rs).",
            null, (DleFocus.Cell, "Same oil, different path: CCE keeps the gas in the cell, DLE takes it away."),
            (DleFocus.Graph, $"At the bubble point the oil was {Num(AllRecordedPoints[0].Bod, "0.00")} times bigger than the residual oil: Bod = {Num(AllRecordedPoints[0].Bod, "0.00")}."),
            (DleFocus.Material, $"All {gas} gas units ended in the flask and {oil} oil units are left. Nothing was lost."),
            (DleFocus.Flask, "The gas from each step tells how much gas was still dissolved (Rsd) and what that gas is like."),
            (DleFocus.Rock, "In a reservoir, freed gas often flows away from the oil. DLE copies that."));

        return scenes;
    }
}
