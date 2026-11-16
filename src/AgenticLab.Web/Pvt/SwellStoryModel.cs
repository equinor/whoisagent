using System.Globalization;

namespace AgenticLab.Web.Pvt;

/// <summary>
/// What one scene of the guided swelling-test story shows. Each gas portion is Inject → Mix (pressurize and rock) →
/// Measure (a CCE down to the new saturation pressure) → Record; <see cref="Results"/> reads the swell-test curve.
/// </summary>
internal enum SwellStoryPhase { Intro, Start, Inject, Mix, Measure, Record, Results, Summary }

/// <summary>The part of the drawing a tour step asks the viewer to look at; the page highlights it.</summary>
internal enum SwellFocus
{
    None, Field, Cell, Gauge, Thermometer, Valve, Piston, Pump, GasCap, Liquid, Bubble, Material, Ruler, Graph,
}

/// <summary>One line of a scene: what to look at and one short sentence about it. A key idea closes a scene.</summary>
internal sealed record SwellStoryCue(SwellFocus Focus, string Text, bool IsKeyIdea);

/// <summary>
/// One narrated scene. Each <see cref="Cues"/> line becomes one tour step; <see cref="ScienceNote"/> states the
/// scene precisely. The step at <see cref="MotionCue"/> plays the scene's motion; earlier steps show the scene's
/// start state and later steps its end state. <see cref="Round"/> is 1–3 for the gas portions, otherwise 0.
/// </summary>
internal sealed record SwellStoryScene(
    int Index, SwellStoryPhase Phase, int Round, string Group, string Title,
    IReadOnlyList<SwellStoryCue> Cues, string ScienceNote, int? MotionCue);

/// <summary>One click of the guided tour: a single line of one scene.</summary>
internal sealed record SwellTourStep(int Index, int SceneIndex, int CueIndex, SwellStoryCue Cue, bool Moves)
{
    internal SwellStoryScene Scene => SwellStoryModel.Scenes[SceneIndex];
}

/// <summary>A recorded saturation pressure and swollen volume after <see cref="Round"/> portions (0 = original oil).</summary>
internal sealed record SwellStoryPoint(int Round, double AddedUnits, double SaturationPsia, double SwollenVolume);

/// <summary>
/// One gas portion (index 0 is the original oil): cumulative gas added per 100 units of original oil, the pressure and
/// cell volume just after injection, the pressurized single-phase state, and the new saturation pressure with the
/// swollen volume measured there. Volumes are relative to the original oil at its bubble point.
/// </summary>
internal sealed record SwellRound(
    double AddedUnits, double InjectionPsia, double InjectedCellVolume,
    double MixPsia, double MixedVolume, double SaturationPsia, double SwollenVolume);

/// <summary>
/// Everything the story renders at one instant. Temperature is fixed. Material is in illustrative units: 100 of
/// original oil plus the injection gas added so far, which only ever grows. <see cref="FreeUnits"/> is added gas not
/// yet dissolved (it sits on top); <see cref="FirstBubble"/> marks the first gas bubble seen at a saturation pressure.
/// </summary>
internal sealed record SwellStoryState(
    SwellStoryScene Scene, double Progress, double PressurePsia, double TemperatureC,
    double CellVolume, double LiquidVolume, double AddedUnits, double FreeUnits,
    bool ValveOpen, bool FirstBubble, IReadOnlyList<SwellStoryPoint> RecordedPoints)
{
    internal double GasCapVolume => CellVolume - LiquidVolume;
    internal double DissolvedUnits => AddedUnits - FreeUnits;
    internal double UnitsInCell => SwellStoryModel.OilUnits + AddedUnits;

    /// <summary>Gas dots that have left the pump. Gas dots move in key order, so a dot never changes identity.</summary>
    internal int AddedDots => SwellStoryModel.RoundUnits(AddedUnits);

    /// <summary>Gas dots inside the liquid; rounding is monotonic, so it never exceeds <see cref="AddedDots"/>.</summary>
    internal int DissolvedDots => SwellStoryModel.RoundUnits(DissolvedUnits);

    internal int FreeDots => AddedDots - DissolvedDots;
    internal int PumpDots => SwellStoryModel.GasDots - AddedDots;
}

/// <summary>
/// Pure scene/progress → state mapping for the guided swelling-test story. The gas portions come from
/// <see cref="PvtExperiments"/> ("swelling"), so the story and the swelling workbench cannot disagree. Injection
/// happens at constant pressure (the piston makes room). Pressurizing has two parts: while gas dissolves, the volume
/// is linear in time and the pressure follows P ∝ V^−γ fitted between the injected state and the new saturation
/// state; above saturation the single-phase liquid follows the workbench's constant compressibility. The CCE then
/// retraces that single-phase path back down to the saturation pressure. Temperature never changes.
/// </summary>
internal static class SwellStoryModel
{
    internal const double OilUnits = 100;
    internal const int OilDots = 100;
    internal const int GasDots = 50;
    /// <summary>Duration of a moving tour step at normal speed.</summary>
    internal const double MotionSeconds = 6;
    /// <summary>Share of the mixing motion spent dissolving the gas; the rest compresses the single liquid.</summary>
    internal const double DissolveShare = .6;
    /// <summary>Share of the injection motion during which gas leaves the pump; the rest lets the last gas reach the cell.</summary>
    internal const double InjectFlowShare = .7;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly PvtExperiment Experiment =
        PvtExperiments.Find("swelling") ?? throw new InvalidOperationException("The swelling sequence is missing.");

    /// <summary>The original oil (index 0) followed by each gas portion of the swelling workbench.</summary>
    internal static IReadOnlyList<SwellRound> Rounds { get; } = ReadRounds();

    /// <summary>The fixed test temperature (reservoir temperature).</summary>
    internal static double TemperatureC { get; } = Experiment.Steps[0].TemperatureC;

    /// <summary>Number of gas portions.</summary>
    internal static int RoundCount => Rounds.Count - 1;

    internal static double OriginalBubblePointPsia => Rounds[0].SaturationPsia;
    internal static double TotalGasUnits => Rounds[^1].AddedUnits;

    /// <summary>Every saturation reading: the original oil, then each swollen mixture.</summary>
    internal static IReadOnlyList<SwellStoryPoint> AllRecordedPoints { get; } =
        Rounds.Select((round, index) => new SwellStoryPoint(index, round.AddedUnits, round.SaturationPsia, round.SwollenVolume))
            .ToArray();

    /// <summary>The ordered scenes: intro, start, the gas portions, the results and the summary.</summary>
    internal static IReadOnlyList<SwellStoryScene> Scenes { get; } = BuildScenes();

    /// <summary>The guided tour: every line of every scene, in order.</summary>
    internal static IReadOnlyList<SwellTourStep> Steps { get; } = BuildSteps();

    internal static int RoundUnits(double units) => (int)Math.Round(units, MidpointRounding.AwayFromZero);

    /// <summary>Gas units added in one portion (1–3).</summary>
    internal static double PortionUnits(int round) => Rounds[round].AddedUnits - Rounds[round - 1].AddedUnits;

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

    /// <summary>The story state at a scene and a progress between 0 and 1 (clamped).</summary>
    internal static SwellStoryState StateAt(int sceneIndex, double progress)
    {
        var scene = Scenes[Math.Clamp(sceneIndex, 0, Scenes.Count - 1)];
        var p = double.IsFinite(progress) ? Math.Clamp(progress, 0, 1) : 0;
        var c = PvtExperiments.SwollenOilCompressibilityPerPsi;
        var t = TemperatureC;
        switch (scene.Phase)
        {
            case SwellStoryPhase.Intro:
            case SwellStoryPhase.Start:
            {
                var start = Rounds[0];
                return new(scene, p, start.SaturationPsia, t, start.SwollenVolume, start.SwollenVolume, 0, 0, false, false, Points(1));
            }
            case SwellStoryPhase.Inject:
            {
                var before = Rounds[scene.Round - 1];
                var after = Rounds[scene.Round];
                var added = Lerp(before.AddedUnits, after.AddedUnits, Math.Min(1, p / InjectFlowShare));
                return new(scene, p, after.InjectionPsia, t, Lerp(before.SwollenVolume, after.InjectedCellVolume, p),
                    before.SwollenVolume, added, added - before.AddedUnits, p < 1, scene.Round > 1 && p <= 0, Points(scene.Round));
            }
            case SwellStoryPhase.Mix:
            {
                var before = Rounds[scene.Round - 1];
                var after = Rounds[scene.Round];
                if (p <= DissolveShare)
                {
                    // Two phases: the gas dissolves as the squeeze rises; the last bubble goes at the new saturation pressure.
                    var q = p / DissolveShare;
                    var volume = Lerp(after.InjectedCellVolume, after.SwollenVolume, q);
                    var gamma = Math.Log(after.SaturationPsia / after.InjectionPsia) / Math.Log(after.InjectedCellVolume / after.SwollenVolume);
                    var pressure = q >= 1 ? after.SaturationPsia : after.InjectionPsia * Math.Pow(after.InjectedCellVolume / volume, gamma);
                    var share = q >= 1 ? 1 : (pressure - after.InjectionPsia) / (after.SaturationPsia - after.InjectionPsia);
                    var liquid = Math.Min(volume, Lerp(before.SwollenVolume, after.SwollenVolume, share));
                    return new(scene, p, pressure, t, volume, liquid, after.AddedUnits, PortionUnits(scene.Round) * (1 - share),
                        false, false, Points(scene.Round));
                }

                // One liquid: it compresses slightly up to the mixing pressure.
                var r = (p - DissolveShare) / (1 - DissolveShare);
                var squeezed = Lerp(after.SwollenVolume, after.MixedVolume, r);
                var high = r >= 1 ? after.MixPsia : after.SaturationPsia - Math.Log(squeezed / after.SwollenVolume) / c;
                return new(scene, p, high, t, squeezed, squeezed, after.AddedUnits, 0, false, false, Points(scene.Round));
            }
            case SwellStoryPhase.Measure:
            {
                var after = Rounds[scene.Round];
                var volume = Lerp(after.MixedVolume, after.SwollenVolume, p);
                var pressure = p <= 0 ? after.MixPsia
                    : p >= 1 ? after.SaturationPsia
                    : after.SaturationPsia - Math.Log(volume / after.SwollenVolume) / c;
                return new(scene, p, pressure, t, volume, volume, after.AddedUnits, 0, false, p >= 1, Points(scene.Round));
            }
            case SwellStoryPhase.Record:
            {
                var after = Rounds[scene.Round];
                return new(scene, p, after.SaturationPsia, t, after.SwollenVolume, after.SwollenVolume, after.AddedUnits, 0,
                    false, true, Points(scene.Round + 1));
            }
            default:
            {
                var last = Rounds[^1];
                return new(scene, p, last.SaturationPsia, t, last.SwollenVolume, last.SwollenVolume, last.AddedUnits, 0,
                    false, true, Points(Rounds.Count));
            }
        }
    }

    private static IReadOnlyList<SwellStoryPoint> Points(int count) =>
        AllRecordedPoints.Take(Math.Clamp(count, 0, AllRecordedPoints.Count)).ToArray();

    // Exact at both ends, so a finished scene lands precisely on the next scene's start values.
    private static double Lerp(double from, double to, double fraction) =>
        fraction <= 0 ? from : fraction >= 1 ? to : from + (to - from) * fraction;

    // The workbench lists the original oil, then Inject, Compress and Measure snapshots for each gas portion.
    private static SwellRound[] ReadRounds()
    {
        var steps = Experiment.Steps;
        var start = steps[0];
        var rounds = new List<SwellRound>
        {
            new(0, start.PressurePsia, start.CellVolume, start.PressurePsia, start.LiquidVolume, start.PressurePsia, start.LiquidVolume),
        };
        for (var index = 1; index + 2 < steps.Count; index += 3)
        {
            var inject = steps[index];
            var mix = steps[index + 1];
            var measure = steps[index + 2];
            rounds.Add(new(measure.MolesAdded, inject.PressurePsia, inject.CellVolume, mix.PressurePsia, mix.CellVolume,
                measure.PressurePsia, measure.LiquidVolume));
        }

        return [.. rounds];
    }

    private static SwellTourStep[] BuildSteps() =>
        Scenes.SelectMany(scene => scene.Cues.Select((cue, cueIndex) => (scene, cue, cueIndex)))
            .Select((item, index) => new SwellTourStep(
                index, item.scene.Index, item.cueIndex, item.cue, item.scene.MotionCue == item.cueIndex))
            .ToArray();

    private static string Psi(double value) => value.ToString("N0", Inv);
    private static string Num(double value, string format = "0") => value.ToString(format, Inv);

    /// <summary>"1 unit" or "10 units": a count of units as the narration says it.</summary>
    internal static string UnitsText(double units) => RoundUnits(units) == 1 ? "1 unit" : $"{Num(units)} units";

    private static List<SwellStoryScene> BuildScenes()
    {
        var scenes = new List<SwellStoryScene>();

        void Add(SwellStoryPhase phase, int round, string group, string title, string science,
            int? motionCue, (SwellFocus Focus, string Text)? key, params (SwellFocus Focus, string Text)[] lines)
        {
            var cues = lines.Select(line => new SwellStoryCue(line.Focus, line.Text, false)).ToList();
            if (key is { } idea)
                cues.Add(new(idea.Focus, idea.Text, true));
            scenes.Add(new(scenes.Count, phase, round, group, title, cues, science, motionCue));
        }

        var start = Rounds[0];
        var last = Rounds[^1];
        var p0 = Psi(start.SaturationPsia);
        var t = Num(TemperatureC);
        var total = UnitsText(TotalGasUnits);
        var mix = Psi(Rounds[1].MixPsia);
        var portions = string.Join(", ", Enumerable.Range(1, RoundCount).Select(r => Num(PortionUnits(r))));
        var pressures = string.Join(" → ", Rounds.Select(round => Psi(round.SaturationPsia)));
        var sizes = string.Join(" → ", Rounds.Select(round => Num(round.SwollenVolume, "0.00")));

        Add(SwellStoryPhase.Intro, 0, "Why add gas?", "Why push gas into an oil field?",
            "Gas is injected into some oil reservoirs to keep their pressure up and to recover more oil. Where the injection " +
            "gas meets the reservoir oil, some of it dissolves. A swelling test measures how the oil changes as more and more " +
            "of a chosen injection gas is mixed into it: its saturation pressure and its volume, at reservoir temperature. " +
            "Engineers use the results to tune the equation-of-state model that predicts gas injection.",
            null, (SwellFocus.Field, "The question: what does the gas do to the oil?"),
            (SwellFocus.Field, "Some oil fields push gas down one well, to help push more oil out of another well."),
            (SwellFocus.Field, "Deep in the rock the gas meets the oil, and some of the gas dissolves into it."),
            (SwellFocus.Cell, "In the lab we copy this in a small cell: add a little gas, mix, measure, and repeat."));

        Add(SwellStoryPhase.Start, 0, "Start", "Start: the oil on its own",
            $"Initial state: the original reservoir oil at its bubble point, {p0} psia, and {t} °C. Its volume here is the " +
            $"reference size 1. Material: {Num(OilUnits)} illustrative units of oil, counting the gas it already held. The " +
            $"pump holds the {total} of injection gas that will be added in {RoundCount} portions ({portions}). The gas is a " +
            "generic injection gas; a real test uses a specific one, such as CO₂ or a hydrocarbon gas.",
            null, null,
            (SwellFocus.Liquid, $"The cell holds the oil: {Num(OilUnits)} units, one brown dot each."),
            (SwellFocus.Gauge, $"The gauge shows {p0} psia: this oil's bubble point, found earlier with a CCE test. Any less squeeze and gas would come out."),
            (SwellFocus.Thermometer, $"The thermometer is locked at {t} °C, the heat deep underground. It stays there the whole test."),
            (SwellFocus.Pump, $"The pump holds {total} of injection gas (green). We will add {Verb(RoundCount)} portions, one at a time."),
            (SwellFocus.Graph, $"First point on the graph: no gas added, bubble point {p0} psia."));

        for (var r = 1; r <= RoundCount; r++)
        {
            var before = Rounds[r - 1];
            var after = Rounds[r];
            var group = $"Gas {r}";
            var first = r == 1;
            var isLast = r == RoundCount;
            var portion = UnitsText(PortionUnits(r));
            var added = UnitsText(after.AddedUnits);
            var pIn = Psi(after.InjectionPsia);
            var pSat = Psi(after.SaturationPsia);
            var pPrev = Psi(before.SaturationPsia);
            var size = Num(after.SwollenVolume, "0.00");
            var injected = Num(after.InjectedCellVolume - before.SwollenVolume, "0.00");

            var injectScience =
                $"Injection gas is pumped in at the current mixture's saturation pressure, {pIn} psia, and {t} °C; the piston " +
                $"moves up to make room, so the pressure stays put. {portion} bring the total to {added} per 100 units of " +
                $"original oil (relative moles injected {Num(after.AddedUnits / OilUnits, "0.00")}). At these conditions the gas " +
                $"takes {injected} of the cell. It is drawn sitting on top: without mixing it dissolves only slowly. Nothing is removed.";
            if (first)
                Add(SwellStoryPhase.Inject, r, group, "Add a little gas", injectScience, 1, null,
                    (SwellFocus.Valve, "The valve opens and the pump pushes gas in."),
                    (SwellFocus.GasCap, $"Watch {portion} of green gas come in and gather on top. The piston moves up to make room."),
                    (SwellFocus.Gauge, $"The gauge stays at {pIn} psia: the piston makes room as fast as the gas comes in."),
                    (SwellFocus.Material, $"Nothing leaves this test. The cell now holds {Num(OilUnits + after.AddedUnits)} units."));
            else
                Add(SwellStoryPhase.Inject, r, group, "Add another portion", injectScience, 0, null,
                    (SwellFocus.GasCap, $"Valve open: watch another {portion} of gas come in, at {pIn} psia, the new oil's bubble point."),
                    (SwellFocus.Material, $"Now {added} of gas have been added: {Num(OilUnits + after.AddedUnits)} units in the cell."));

            var mixScience =
                $"The valve is closed, the piston pushes down and the cell is rocked. As the pressure rises the gas dissolves; " +
                $"at equilibrium the last bubble disappears at the new saturation pressure ({pSat} psia). Mixing a real cell " +
                $"takes time, so the lab squeezes well past that point, here to {mix} psia, to be sure the mixture is a single " +
                "liquid. Above saturation the liquid only compresses slightly. The pressure path while gas dissolves is a " +
                "smooth fit, and the gas is drawn dissolving in proportion to the pressure rise.";
            if (first)
                Add(SwellStoryPhase.Mix, r, group, "Squeeze and mix", mixScience, 1,
                    (SwellFocus.Liquid, "Now gas and oil are one liquid: the gas has become part of the oil."),
                    (SwellFocus.Piston, "The valve closes. The piston squeezes down and the cell rocks back and forth to mix."),
                    (SwellFocus.GasCap, "Watch the green dots move into the oil as the squeeze rises. The gas layer shrinks and vanishes."),
                    (SwellFocus.Gauge, $"The squeeze goes on to {mix} psia, well past where the last bubble went, to be sure it is all one liquid."));
            else
                Add(SwellStoryPhase.Mix, r, group, "Squeeze and mix", mixScience, 0, null,
                    (SwellFocus.GasCap, $"Squeeze and rock: watch the new {portion} of gas dissolve as the gauge climbs to {mix} psia."));

            var measureScience =
                $"A constant composition expansion (CCE) at {t} °C: the closed cell is expanded slowly and nothing is added or " +
                $"removed. The single liquid expands a little as the pressure falls, until the first gas bubble appears at " +
                $"{pSat} psia. This is the mixture's saturation pressure; it is a bubble point because a gas phase appears. " +
                $"The liquid then measures {size} of the original oil. Labs find this point from the change in slope of pressure " +
                "against volume (see the CCE story); the bubble is drawn much larger than a real first bubble.";
            if (first)
                Add(SwellStoryPhase.Measure, r, group, "Find the new bubble point", measureScience, 1,
                    (SwellFocus.Bubble, "More gas in the oil means more squeeze is needed to keep it all dissolved."),
                    (SwellFocus.Piston, "Now the piston moves up slowly. Nothing goes in or out: this is a CCE test, like in the CCE story."),
                    (SwellFocus.Gauge, $"Watch the gauge fall until the first tiny bubble appears, at {pSat} psia."),
                    (SwellFocus.Bubble, $"That is the new bubble point: {pSat} psia, higher than the {pPrev} psia we started from."));
            else
                Add(SwellStoryPhase.Measure, r, group, "Find the new bubble point", measureScience, 0, null,
                    (SwellFocus.Gauge, $"The piston rises slowly. Watch for the first bubble: it appears at {pSat} psia."));

            var recordScience =
                $"Recorded: saturation pressure {pSat} psia (a bubble point) with {added} of gas added per 100 units of original " +
                $"oil, and the swollen volume at that pressure, {size} times the original oil (the swelling factor). " +
                (isLast
                    ? "This is the last mixture in this example."
                    : "This mixture, at its bubble point, is where the next portion of gas is added.");
            if (first)
                Add(SwellStoryPhase.Record, r, group, "Write it down", recordScience, null, null,
                    (SwellFocus.Graph, $"A new point on the graph: {added} of gas added, bubble point {pSat} psia."),
                    (SwellFocus.Ruler, $"The ruler reads the oil: {size} times its original size. The oil has swollen."),
                    (SwellFocus.Cell, "This new oil, at its bubble point, is where the next round starts."));
            else
                Add(SwellStoryPhase.Record, r, group, "Write it down", recordScience, null, null,
                    (SwellFocus.Graph, $"New point: {added} of gas added, bubble point {pSat} psia."),
                    (SwellFocus.Ruler, $"The oil now measures {size} times its original size."));
        }

        Add(SwellStoryPhase.Results, 0, "Results", "What the lab learned",
            $"The saturation pressure rises with the gas added ({pressures} psia), and so does the swelling factor ({sizes}). " +
            "With more gas, a real swell-test curve often flattens and can switch from bubble points to dew points. The highest " +
            "saturation pressure on the curve is used to estimate the first-contact minimum miscibility pressure (MMP): above it, " +
            "gas and oil mix completely in any amounts. Some curves keep rising and show no maximum. This example stays on the " +
            "bubble-point branch, so it shows no MMP.",
            null, (SwellFocus.Liquid, "More dissolved gas makes the oil bigger, and it needs a harder squeeze to hold its gas."),
            (SwellFocus.Graph, $"Every portion of gas pushed the bubble point higher: {pressures} psia."),
            (SwellFocus.Ruler, $"And the oil swelled: {Num(last.SwollenVolume, "0.00")} times its original size after {total} of gas."),
            (SwellFocus.Graph, "With even more gas, real curves can bend over. The top of the curve tells how hard you must squeeze for gas and oil to mix completely. This example does not go that far."));

        Add(SwellStoryPhase.Summary, 0, "Summary", "Summary",
            "A swelling test repeats one round: add a measured portion of injection gas at the current saturation pressure, " +
            "pressurize and mix to a single phase, then run a CCE to find the new saturation pressure and the swollen volume. " +
            "The temperature stays at reservoir temperature and nothing is removed. This story uses one illustrative oil, a " +
            "generic injection gas and three portions; real tests use a specific gas, often more portions, and also measure densities.",
            null, (SwellFocus.Graph, "Swelling tests tell engineers how injected gas will change the oil deep underground."),
            (SwellFocus.Pump, "Add a little gas. Nothing is taken out."),
            (SwellFocus.Piston, "Squeeze and mix until it is all one liquid."),
            (SwellFocus.Gauge, "Let the squeeze off slowly, and find the first bubble."),
            (SwellFocus.Graph, "Write it down, and repeat with more gas."));

        return scenes;
    }

    private static string Verb(int count) => count switch
    {
        1 => "one",
        2 => "two",
        3 => "three",
        _ => Num(count),
    };
}
