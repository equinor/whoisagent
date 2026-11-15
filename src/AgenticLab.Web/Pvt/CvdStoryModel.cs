using System.Globalization;

namespace AgenticLab.Web.Pvt;

/// <summary>What one scene of the guided CVD story shows; every depletion stage repeats Expand, Withdraw and Record.</summary>
internal enum CvdStoryPhase { Intro, Start, Expand, Withdraw, Record, Summary }

/// <summary>The part of the drawing a tour step asks the viewer to look at; the page highlights it.</summary>
internal enum CvdFocus { None, Rock, Sample, Cell, Gauge, Thermometer, VdLine, Valve, Piston, Liquid, Flask, Material, Ruler, Graph }

/// <summary>One line of a scene: what to look at and one short sentence about it. A key idea closes a scene.</summary>
internal sealed record CvdStoryCue(CvdFocus Focus, string Text, bool IsKeyIdea);

/// <summary>
/// One narrated scene. Each <see cref="Cues"/> line becomes one tour step; <see cref="ScienceNote"/> states the
/// scene precisely. The step at <see cref="MotionCue"/> plays the scene's motion; earlier steps show the scene's
/// start state and later steps its end state, so nothing moves before the viewer has read what is about to happen.
/// </summary>
internal sealed record CvdStoryScene(
    int Index, CvdStoryPhase Phase, int Stage, string Group, string Title,
    IReadOnlyList<CvdStoryCue> Cues, string ScienceNote, int? MotionCue)
{
    /// <summary>The scene's lines as one paragraph, excluding the closing key idea.</summary>
    internal string Narration => string.Join(" ", Cues.Where(c => !c.IsKeyIdea).Select(c => c.Text));

    /// <summary>The closing key idea, if the scene has one.</summary>
    internal string? Callout => Cues.FirstOrDefault(c => c.IsKeyIdea)?.Text;
}

/// <summary>One click of the guided tour: a single line of one scene.</summary>
internal sealed record CvdTourStep(int Index, int SceneIndex, int CueIndex, CvdStoryCue Cue, bool Moves)
{
    internal CvdStoryScene Scene => CvdStoryModel.Scenes[SceneIndex];
}

/// <summary>A recorded liquid-dropout reading: stage pressure and liquid volume as a percentage of Vd.</summary>
internal sealed record CvdStoryPoint(double PressurePsia, double DropoutPercent);

/// <summary>
/// Schematic molecule counts for the drawing layer, not a composition model. One dot is one unit of material, so
/// dot counts match the material readings. A closed cell conserves every dot; a withdrawal sends gas dots to the
/// flask at the gas's current heavy share, and liquid dots stay behind.
/// </summary>
internal sealed record CvdMoleculeDots(int LiquidHeavy, int GasHeavy, int GasLight)
{
    internal int InCell => LiquidHeavy + GasHeavy + GasLight;
    internal int CollectedHeavy => CvdStoryModel.InitialHeavyDots - LiquidHeavy - GasHeavy;
    internal int CollectedLight => CvdStoryModel.InitialDots - CvdStoryModel.InitialHeavyDots - GasLight;
}

/// <summary>
/// Everything the story renders at one instant. Volumes are relative to Vd (the dew-point volume); material is in
/// illustrative mole units with an initial charge of 100.
/// </summary>
internal sealed record CvdStoryState(
    CvdStoryScene Scene, double Progress, double PressurePsia, double TemperatureC,
    double CellVolume, double LiquidVolume, double MolesInCell, double MolesCollected,
    bool ValveOpen, CvdMoleculeDots Dots, IReadOnlyList<CvdStoryPoint> RecordedPoints)
{
    internal double GasVolume => CellVolume - LiquidVolume;
    internal double DropoutPercent => LiquidVolume * 100;
}

/// <summary>
/// Pure scene/progress → state mapping for the guided constant-volume-depletion story. Stage endpoints come from
/// the synthetic CVD sequence in <see cref="PvtExperiments"/>, so the story and the workbench cannot disagree.
/// Between endpoints: expansion follows a smooth P ∝ V^-γ path fitted to both ends (an interpolation, not an
/// equation of state); withdrawal holds pressure, temperature and liquid fixed and removes moles in proportion to
/// displaced gas volume, which is exact while the equilibrium gas density is constant.
/// </summary>
internal static class CvdStoryModel
{
    internal const double InitialMoles = 100;
    /// <summary>One dot per unit of material, so "16 units taken out" shows 16 dots in the flask.</summary>
    internal const int InitialDots = 100;
    internal const int InitialHeavyDots = 30;
    internal const double DotsPerMole = InitialDots / InitialMoles;
    internal const double LiquidDotsPerVd = 150;
    /// <summary>Duration of a moving tour step at normal speed; long enough to watch the gauge and the drops.</summary>
    internal const double MotionSeconds = 6;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly PvtExperiment Source = PvtExperiments.Find("cvd")!;
    private static readonly PvtSnapshot Initial = Source.Steps[0];
    private static readonly CvdMoleculeDots InitialDotLedger = new(0, InitialHeavyDots, InitialDots - InitialHeavyDots);
    private static readonly IReadOnlyList<Stage> Stages = BuildStages();
    private static readonly CvdStoryPoint[] AllPoints =
        Source.Measurements.Select(m => new CvdStoryPoint(m.PressurePsia, m.PlotY)).ToArray();

    /// <summary>The ordered scenes: intro, start, Expand/Withdraw/Record per stage, then the summary.</summary>
    internal static IReadOnlyList<CvdStoryScene> Scenes { get; } = BuildScenes();

    /// <summary>The guided tour: every line of every scene, in order. Next/Back move one step at a time.</summary>
    internal static IReadOnlyList<CvdTourStep> Steps { get; } = BuildSteps();

    /// <summary>Number of depletion stages in the illustrative sequence.</summary>
    internal static int StageCount => Stages.Count;

    /// <summary>The fixed test temperature in °C.</summary>
    internal static double TemperatureC => Initial.TemperatureC;

    /// <summary>The dew-point pressure in psia, where the story starts.</summary>
    internal static double DewPointPsia => Initial.PressurePsia;

    /// <summary>Every dropout reading in the sequence, including the zero at the dew point.</summary>
    internal static IReadOnlyList<CvdStoryPoint> AllRecordedPoints => AllPoints;

    /// <summary>
    /// Scene progress shown at a tour step. A moving step maps its own animation fraction (0–1) to progress; steps
    /// before it hold the scene's start state and steps after it the end state. Scenes without motion are static.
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

    private static CvdTourStep[] BuildSteps() =>
        Scenes.SelectMany(scene => scene.Cues.Select((cue, cueIndex) => (scene, cue, cueIndex)))
            .Select((item, index) => new CvdTourStep(
                index, item.scene.Index, item.cueIndex, item.cue, item.scene.MotionCue == item.cueIndex))
            .ToArray();

    /// <summary>The story state at a scene and a progress between 0 and 1 (clamped).</summary>
    internal static CvdStoryState StateAt(int sceneIndex, double progress)
    {
        var scene = Scenes[Math.Clamp(sceneIndex, 0, Scenes.Count - 1)];
        var p = double.IsFinite(progress) ? Math.Clamp(progress, 0, 1) : 0;
        switch (scene.Phase)
        {
            case CvdStoryPhase.Intro:
                return Snapshot(scene, p, Initial, InitialDotLedger, 0);
            case CvdStoryPhase.Start:
                return Snapshot(scene, p, Initial, InitialDotLedger, 1);
            case CvdStoryPhase.Summary:
                return Snapshot(scene, p, Stages[^1].Withdrawn, Stages[^1].DotsWithdrawn, AllPoints.Length);
            case CvdStoryPhase.Record:
            {
                var stage = Stages[scene.Stage - 1];
                return Snapshot(scene, p, stage.Withdrawn, stage.DotsWithdrawn, scene.Stage + 1);
            }
            case CvdStoryPhase.Expand:
            {
                var stage = Stages[scene.Stage - 1];
                var volume = Lerp(stage.Before.CellVolume, stage.Expanded.CellVolume, p);
                var pressure = p >= 1
                    ? stage.Expanded.PressurePsia
                    : stage.Before.PressurePsia * Math.Pow(volume / stage.Before.CellVolume, -stage.Exponent);
                var pressureShare = (stage.Before.PressurePsia - pressure) /
                    (stage.Before.PressurePsia - stage.Expanded.PressurePsia);
                var liquid = Lerp(stage.Before.LiquidVolume, stage.Expanded.LiquidVolume, pressureShare);
                return new(scene, p, pressure, TemperatureC, volume, liquid,
                    stage.Before.MolesRemaining, stage.Before.MolesRemoved, false,
                    ExpandedDots(stage.DotsBefore, liquid), Points(scene.Stage));
            }
            default:
            {
                var stage = Stages[scene.Stage - 1];
                var removed = Lerp(stage.Expanded.MolesRemoved, stage.Withdrawn.MolesRemoved, p);
                var moles = InitialMoles - removed;
                return new(scene, p, stage.Withdrawn.PressurePsia, TemperatureC,
                    Lerp(stage.Expanded.CellVolume, stage.Withdrawn.CellVolume, p), stage.Withdrawn.LiquidVolume,
                    moles, removed, p < 1, WithdrawnDots(stage.DotsExpanded, moles), Points(scene.Stage));
            }
        }
    }

    private static CvdStoryState Snapshot(
        CvdStoryScene scene, double progress, PvtSnapshot state, CvdMoleculeDots dots, int pointCount) =>
        new(scene, progress, state.PressurePsia, state.TemperatureC, state.CellVolume, state.LiquidVolume,
            state.MolesRemaining, state.MolesRemoved, false, dots, Points(pointCount));

    private static IReadOnlyList<CvdStoryPoint> Points(int count) => AllPoints[..Math.Min(count, AllPoints.Length)];

    private static double Lerp(double from, double to, double t) =>
        t <= 0 ? from : t >= 1 ? to : from + (to - from) * t;

    private static int Round(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);

    // Heavy dots move between gas and liquid in a closed cell; the total never changes during expansion.
    private static CvdMoleculeDots ExpandedDots(CvdMoleculeDots start, double liquidVolume)
    {
        var heavy = start.LiquidHeavy + start.GasHeavy;
        var liquid = Math.Clamp(Round(liquidVolume * LiquidDotsPerVd), 0, heavy);
        return new(liquid, heavy - liquid, start.GasLight);
    }

    // Withdrawn gas has the equilibrium gas's composition, so heavy and light dots leave at the start-of-step share.
    private static CvdMoleculeDots WithdrawnDots(CvdMoleculeDots start, double molesInCell)
    {
        var target = Math.Clamp(Round(molesInCell * DotsPerMole), start.LiquidHeavy, start.InCell);
        var gasOut = start.InCell - target;
        var gas = start.GasHeavy + start.GasLight;
        var heavyOut = gas == 0 ? 0 : Math.Clamp(
            Round(gasOut * (double)start.GasHeavy / gas),
            Math.Max(0, gasOut - start.GasLight), Math.Min(gasOut, start.GasHeavy));
        return new(start.LiquidHeavy, start.GasHeavy - heavyOut, start.GasLight - (gasOut - heavyOut));
    }

    private static Stage[] BuildStages()
    {
        var stages = new List<Stage>();
        var before = Initial;
        var dots = InitialDotLedger;
        for (var index = 1; index + 1 < Source.Steps.Count; index += 2)
        {
            var expanded = Source.Steps[index];
            var withdrawn = Source.Steps[index + 1];
            var expandedDots = ExpandedDots(dots, expanded.LiquidVolume);
            var withdrawnDots = WithdrawnDots(expandedDots, withdrawn.MolesRemaining);
            stages.Add(new(stages.Count + 1, before, expanded, withdrawn, dots, expandedDots, withdrawnDots));
            before = withdrawn;
            dots = withdrawnDots;
        }

        return [.. stages];
    }

    private static string Psi(double value) => value.ToString("N0", Inv);
    private static string Num(double value, string format = "0") => value.ToString(format, Inv);

    private static List<CvdStoryScene> BuildScenes()
    {
        var scenes = new List<CvdStoryScene>();

        // One short line per tour step. Motion plays only on the line at motionCue, after the line before it has
        // said what is about to change.
        void Add(CvdStoryPhase phase, int stage, string group, string title, string science,
            int? motionCue, (CvdFocus Focus, string Text)? key, params (CvdFocus Focus, string Text)[] lines)
        {
            var cues = lines.Select(line => new CvdStoryCue(line.Focus, line.Text, false)).ToList();
            if (key is { } idea)
                cues.Add(new(idea.Focus, idea.Text, true));
            scenes.Add(new(scenes.Count, phase, stage, group, title, cues, science, motionCue));
        }

        var t = Num(TemperatureC);
        var dew = Psi(DewPointPsia);
        Add(CvdStoryPhase.Intro, 0, "Rock to lab", "Gas from deep underground",
            "The fluid is a gas condensate: one gas phase in the reservoir that can drop out liquid as pressure falls. " +
            "A representative sample (often separator gas and liquid recombined) is loaded into a PVT cell at reservoir temperature. " +
            "CVD imitates the pressure depletion of such a reservoir.",
            null, (CvdFocus.Cell, "The lab cell stands in for one small piece of the reservoir."),
            (CvdFocus.Rock, "Deep underground, some rock is like a hard sponge. Its tiny holes are full of gas."),
            (CvdFocus.Rock, "Down there the gas is squeezed very hard. That squeeze is called pressure."),
            (CvdFocus.Sample, "Scientists bring a sample of the gas to the lab, to see what happens when the gas is produced."));

        Add(CvdStoryPhase.Start, 0, "Start", "Start: only gas, at the dew point",
            $"Initial state: single-phase gas at its dew-point pressure ({dew} psia) and the reservoir temperature " +
            $"({t} °C). Its volume, Vd, is the reference for every liquid-dropout reading. Material starts at {Num(InitialMoles)} units.",
            null, null,
            (CvdFocus.Cell, $"The lab cell holds only gas: {Num(InitialMoles)} units of material, one dot each. No liquid yet."),
            (CvdFocus.Gauge, $"The gauge shows the squeeze: {dew} psia. This is the dew point: any less squeeze and liquid starts to appear."),
            (CvdFocus.Thermometer, $"The thermometer is locked at {t} °C. The temperature never changes in this test."),
            (CvdFocus.VdLine, "The dashed line marks the gas's starting size, Vd. We will come back to it after every stage."));

        var wasGrowing = false;
        var lastRecordRose = true;
        double? previousDropout = null;
        foreach (var stage in Stages)
        {
            var s = stage.Number;
            var group = $"Stage {s}";
            var p = Psi(stage.Expanded.PressurePsia);
            var dropoutValue = stage.Withdrawn.LiquidVolume * 100;
            var dropout = Num(dropoutValue);
            var growing = stage.Expanded.LiquidVolume > stage.Before.LiquidVolume;
            var expandScience =
                $"Closed, isothermal expansion from {Psi(stage.Before.PressurePsia)} to {p} psia (cell {Num(stage.Expanded.CellVolume, "0.00")} Vd). " +
                $"Nothing leaves, so the material stays at {Num(stage.Before.MolesRemaining)} units. " +
                (growing ? "Below the dew point the heavier components condense (retrograde condensation). "
                         : "At this lower pressure part of the liquid re-vaporizes; the dropout curve has passed its peak. ") +
                "In the lab the cell is mixed and left to reach equilibrium before reading.";
            var expandTitle = $"Stage {s}: give the gas more room";
            if (s == 1)
            {
                Add(CvdStoryPhase.Expand, s, group, expandTitle, expandScience, 1,
                    (CvdFocus.Liquid, "Nothing was cooled! Less squeeze alone made liquid appear. This is called retrograde condensation."),
                    (CvdFocus.Valve, "Stage 1. The valve on top is closed: nothing can get in or out."),
                    (CvdFocus.Piston, "We pull the piston up. The gas gets more room, so the squeeze gets smaller."),
                    (CvdFocus.Gauge, $"The pressure has fallen to {p} psia."),
                    (CvdFocus.Liquid, "Heavy molecules dropped out of the gas as liquid. It sank to the bottom."),
                    (CvdFocus.Material, $"Still {Num(stage.Before.MolesRemaining)} units in the cell: some gas just turned into liquid."));
            }
            else
            {
                var firstShrink = !growing && wasGrowing;
                var liquidLine = growing
                    ? "More liquid dropped out. The puddle grew."
                    : firstShrink
                        ? "This time the puddle got smaller! Some liquid turned back into gas."
                        : "The puddle shrank again.";
                (CvdFocus, string)? key = firstShrink
                    ? (CvdFocus.Liquid, "Liquid turning back into gas at low pressure is called re-vaporization. Where it starts depends on the fluid.")
                    : null;
                Add(CvdStoryPhase.Expand, s, group, expandTitle, expandScience, 1, key,
                    (CvdFocus.Valve, $"Stage {s}. The valve is closed again."),
                    (CvdFocus.Piston, "Pull the piston up: more room, less squeeze."),
                    (CvdFocus.Gauge, $"Pressure: {p} psia."),
                    (CvdFocus.Liquid, liquidLine));
            }
            wasGrowing = growing;

            var after = Num(stage.Withdrawn.MolesRemaining);
            var taken = Num(stage.Withdrawn.MolesRemoved - stage.Expanded.MolesRemoved);
            var withdrawScience =
                "Constant-pressure withdrawal of equilibrium gas until the cell is back at Vd. With pressure, temperature and the gas's " +
                "composition fixed, the moles removed are proportional to the gas volume pushed out. The liquid volume does not change.";
            var withdrawTitle = $"Stage {s}: let some gas out";
            if (s == 1)
            {
                Add(CvdStoryPhase.Withdraw, s, group, withdrawTitle, withdrawScience, 1, null,
                    (CvdFocus.Valve, "Now we open the valve on top."),
                    (CvdFocus.Piston, "We push the piston back to the dashed line. Gas flows out into the flask."),
                    (CvdFocus.Gauge, $"The pressure stayed at {p} psia: we let gas out just as fast as we pushed."),
                    (CvdFocus.Liquid, "Only gas left. The liquid stayed behind."),
                    (CvdFocus.Flask, $"{taken} units of gas went to the flask. {after} units are left in the cell."));
            }
            else
            {
                Add(CvdStoryPhase.Withdraw, s, group, withdrawTitle, withdrawScience, 1, null,
                    (CvdFocus.Valve, "Open the valve."),
                    (CvdFocus.Piston, "Push the piston back to the dashed line. Gas flows into the flask."),
                    (CvdFocus.Flask, $"{taken} more units went to the flask. The liquid stayed, and the pressure held at {p} psia."));
            }

            var recordScience =
                $"Liquid dropout = V_liquid / Vd = {Num(stage.Withdrawn.LiquidVolume, "0.00")} = {dropout}% at {p} psia. " +
                "The produced gas is analysed for amount (moles), composition and Z-factor. " +
                $"Cumulative gas produced: {Num(stage.Withdrawn.MolesRemoved)} of {Num(InitialMoles)} units.";
            var recordTitle = $"Stage {s}: measure and write it down";
            if (s == 1)
            {
                Add(CvdStoryPhase.Record, s, group, recordTitle, recordScience, null,
                    (CvdFocus.Ruler, $"Liquid dropout = liquid volume ÷ Vd = {dropout}%"),
                    (CvdFocus.Ruler, $"The piston is back at the dashed line. Now we measure the liquid: {dropout}% of the starting size."),
                    (CvdFocus.Graph, $"That number goes on the graph, at {p} psia."),
                    (CvdFocus.Flask, "A lab instrument checks the gas in the flask: how much, what it is made of, and how it squeezes (its Z-factor)."));
            }
            else
            {
                var rose = dropoutValue > (previousDropout ?? 0);
                var trend = rose
                    ? $"A new point at {p} psia, higher than the last one."
                    : lastRecordRose
                        ? $"A new point at {p} psia, lower than the last one: the curve has passed its top."
                        : $"A new point at {p} psia. The curve keeps going down.";
                Add(CvdStoryPhase.Record, s, group, recordTitle, recordScience, null, null,
                    (CvdFocus.Ruler, $"Back at the dashed line. Liquid: {dropout}% of the starting size."),
                    (CvdFocus.Graph, trend));
                lastRecordRose = rose;
            }
            previousDropout = dropoutValue;
        }

        var peak = AllPoints.MaxBy(point => point.DropoutPercent)!;
        var last = Stages[^1].Withdrawn;
        Add(CvdStoryPhase.Summary, 0, "Summary", "What the test tells us",
            "CVD imitates depletion of a gas-condensate reservoir in which condensed liquid is assumed to stay behind while gas is produced. " +
            $"Outputs: the liquid-dropout curve, cumulative gas produced ({Num(last.MolesRemoved)} of {Num(InitialMoles)} units here), " +
            "produced-gas composition and Z-factor. The shape and size of the curve are specific to each fluid; this example is illustrative.",
            null, (CvdFocus.Rock, "That is why engineers run CVD tests: to know how much liquid may be left behind."),
            (CvdFocus.Graph, $"Look at the whole curve: the liquid grew to {Num(peak.DropoutPercent)}% at {Psi(peak.PressurePsia)} psia, then became less again."),
            (CvdFocus.Flask, $"{Num(last.MolesRemoved)} units went to the flask. {Num(last.MolesRemaining)} are still in the cell."),
            (CvdFocus.Liquid, "The liquid stayed in the cell while the gas was taken out."),
            (CvdFocus.Rock, "In a real reservoir, liquid like this can get stuck in the rock's tiny holes, where it is hard to produce."));
        return scenes;
    }

    private sealed record Stage(
        int Number, PvtSnapshot Before, PvtSnapshot Expanded, PvtSnapshot Withdrawn,
        CvdMoleculeDots DotsBefore, CvdMoleculeDots DotsExpanded, CvdMoleculeDots DotsWithdrawn)
    {
        // Exponent of the smooth P ∝ V^-γ path that joins the two measured endpoints of an expansion.
        internal double Exponent =>
            Math.Log(Before.PressurePsia / Expanded.PressurePsia) / Math.Log(Expanded.CellVolume / Before.CellVolume);
    }
}
