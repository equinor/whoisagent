using System.Globalization;
using System.Text.RegularExpressions;
using AgenticLab.Web.Pvt;
using Xunit;

namespace AgenticLab.Web.Tests;

public sealed class SwellStoryModelTests
{
    private const double Tolerance = 1e-9;
    private static readonly double[] Samples = [0, .25, .5, .75, 1];
    private static readonly double[] Dense = Enumerable.Range(0, 41).Select(index => index / 40.0).ToArray();

    private static IEnumerable<SwellStoryState> Timeline() =>
        SwellStoryModel.Scenes.SelectMany(scene => Samples.Select(progress => SwellStoryModel.StateAt(scene.Index, progress)));

    private static IEnumerable<SwellStoryScene> ScenesOf(SwellStoryPhase phase) =>
        SwellStoryModel.Scenes.Where(scene => scene.Phase == phase);

    [Fact]
    public void Scenes_RepeatInjectMixMeasureRecord_ForEachPortion_ThenResults()
    {
        var scenes = SwellStoryModel.Scenes;
        SwellStoryPhase[] round = [SwellStoryPhase.Inject, SwellStoryPhase.Mix, SwellStoryPhase.Measure, SwellStoryPhase.Record];
        SwellStoryPhase[] expected =
        [
            SwellStoryPhase.Intro, SwellStoryPhase.Start,
            .. round, .. round, .. round,
            SwellStoryPhase.Results, SwellStoryPhase.Summary,
        ];
        Assert.Equal(3, SwellStoryModel.RoundCount);
        Assert.Equal(expected, scenes.Select(scene => scene.Phase));
        Assert.Equal(Enumerable.Range(0, scenes.Count), scenes.Select(scene => scene.Index));
        Assert.Equal(new[] { 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 0, 0 }, scenes.Select(scene => scene.Round));
        Assert.Equal(
            new[] { "Why add gas?", "Start", "Gas 1", "Gas 2", "Gas 3", "Results", "Summary" },
            scenes.Select(scene => scene.Group).Distinct());
        Assert.All(scenes, scene =>
        {
            Assert.NotEmpty(scene.Cues);
            Assert.False(string.IsNullOrWhiteSpace(scene.Title));
            Assert.False(string.IsNullOrWhiteSpace(scene.ScienceNote));
            Assert.All(scene.Cues, cue => Assert.False(string.IsNullOrWhiteSpace(cue.Text)));
            Assert.True(scene.Cues.Count(cue => cue.IsKeyIdea) <= 1);
            if (scene.Cues.Any(cue => cue.IsKeyIdea))
                Assert.True(scene.Cues[^1].IsKeyIdea);
        });
    }

    [Fact]
    public void Steps_MoveExactlyOncePerMovingScene_OnItsAnnouncedCue()
    {
        var steps = SwellStoryModel.Steps;
        Assert.Equal(SwellStoryModel.Scenes.Sum(scene => scene.Cues.Count), steps.Count);
        Assert.Equal(Enumerable.Range(0, steps.Count), steps.Select(step => step.Index));
        foreach (var scene in SwellStoryModel.Scenes)
        {
            var moving = steps.Where(step => step.SceneIndex == scene.Index && step.Moves).ToArray();
            if (scene.Phase is SwellStoryPhase.Inject or SwellStoryPhase.Mix or SwellStoryPhase.Measure)
            {
                var step = Assert.Single(moving);
                Assert.Equal(scene.MotionCue, step.CueIndex);
                Assert.NotEqual(SwellFocus.None, step.Cue.Focus);
                Assert.False(step.Cue.IsKeyIdea);
            }
            else
            {
                Assert.Empty(moving);
                Assert.Null(scene.MotionCue);
            }
        }
    }

    [Fact]
    public void ProgressAt_HoldsStartBeforeMotion_FollowsTheClockDuringIt_AndHoldsEndAfter()
    {
        var inject = ScenesOf(SwellStoryPhase.Inject).First();
        var first = SwellStoryModel.FirstStepOf(inject.Index);
        Assert.Equal(0, SwellStoryModel.ProgressAt(first, .7));
        Assert.Equal(.4, SwellStoryModel.ProgressAt(first + 1, .4), Tolerance);
        Assert.Equal(1, SwellStoryModel.ProgressAt(first + 1, 3));
        Assert.Equal(0, SwellStoryModel.ProgressAt(first + 1, double.NaN));
        Assert.Equal(1, SwellStoryModel.ProgressAt(first + 2, 0));
        Assert.Equal(1, SwellStoryModel.ProgressAt(0, 0));

        var laterMix = ScenesOf(SwellStoryPhase.Mix).Last();
        Assert.Equal(.5, SwellStoryModel.ProgressAt(SwellStoryModel.FirstStepOf(laterMix.Index), .5), Tolerance);
    }

    [Fact]
    public void StateAt_ClampsProgressAndSceneIndex()
    {
        var mix = ScenesOf(SwellStoryPhase.Mix).First();
        var start = SwellStoryModel.StateAt(mix.Index, 0);
        var end = SwellStoryModel.StateAt(mix.Index, 1);
        Assert.All(new[] { SwellStoryModel.StateAt(mix.Index, double.NaN), SwellStoryModel.StateAt(mix.Index, -2) }, state =>
        {
            Assert.Equal(0, state.Progress);
            Assert.Equal(start.PressurePsia, state.PressurePsia);
            Assert.Equal(start.CellVolume, state.CellVolume);
            Assert.Equal(start.FreeUnits, state.FreeUnits);
        });
        var past = SwellStoryModel.StateAt(mix.Index, 5);
        Assert.Equal(1, past.Progress);
        Assert.Equal(end.PressurePsia, past.PressurePsia);
        Assert.Equal(end.CellVolume, past.CellVolume);
        Assert.Equal(SwellStoryPhase.Summary, SwellStoryModel.StateAt(999, 0).Scene.Phase);
        Assert.Equal(SwellStoryPhase.Intro, SwellStoryModel.StateAt(-4, 0).Scene.Phase);
    }

    [Fact]
    public void Rounds_MatchTheSwellingWorkbenchSequence()
    {
        var experiment = PvtExperiments.Find("swelling");
        Assert.NotNull(experiment);
        var rounds = SwellStoryModel.Rounds;
        Assert.Equal(experiment.Steps.Count, 1 + 3 * SwellStoryModel.RoundCount);
        Assert.Equal(experiment.Steps[0].PressurePsia, SwellStoryModel.OriginalBubblePointPsia);
        Assert.Equal(experiment.Steps[0].TemperatureC, SwellStoryModel.TemperatureC);
        for (var r = 1; r < rounds.Count; r++)
        {
            var inject = experiment.Steps[3 * r - 2];
            var mix = experiment.Steps[3 * r - 1];
            var measure = experiment.Steps[3 * r];
            Assert.Equal(PvtOperation.Inject, inject.Operation);
            Assert.Equal(PvtOperation.Compress, mix.Operation);
            Assert.Equal(PvtOperation.Measure, measure.Operation);
            Assert.Equal(inject.PressurePsia, rounds[r].InjectionPsia);
            Assert.Equal(inject.CellVolume, rounds[r].InjectedCellVolume);
            Assert.Equal(mix.PressurePsia, rounds[r].MixPsia);
            Assert.Equal(mix.CellVolume, rounds[r].MixedVolume);
            Assert.Equal(measure.PressurePsia, rounds[r].SaturationPsia);
            Assert.Equal(measure.LiquidVolume, rounds[r].SwollenVolume);
            Assert.Equal(measure.MolesAdded, rounds[r].AddedUnits);

            // Each portion is injected at the previous mixture's bubble point, and the gas takes Δn / (k·P) of the cell.
            Assert.Equal(rounds[r - 1].SaturationPsia, rounds[r].InjectionPsia);
            var portion = rounds[r].AddedUnits - rounds[r - 1].AddedUnits;
            Assert.Equal(portion / (PvtExperiments.InjectionGasMolesPerPsiVref * rounds[r].InjectionPsia),
                rounds[r].InjectedCellVolume - rounds[r - 1].SwollenVolume, 1e-12);
            Assert.True(rounds[r].InjectedCellVolume > rounds[r].SwollenVolume);
            Assert.True(rounds[r].MixedVolume < rounds[r].SwollenVolume);
        }

        Assert.Equal(new double[] { 3000, 3400, 3900, 4400 }, rounds.Select(round => round.SaturationPsia));
        Assert.Equal(new[] { 1, 1.08, 1.19, 1.31 }, rounds.Select(round => round.SwollenVolume));
        Assert.Equal(new double[] { 0, 10, 25, 50 }, rounds.Select(round => round.AddedUnits));
        Assert.Equal(new double[] { 10, 15, 25 }, Enumerable.Range(1, 3).Select(SwellStoryModel.PortionUnits));
        Assert.Equal(SwellStoryModel.GasDots, SwellStoryModel.TotalGasUnits);
    }

    [Fact]
    public void Temperature_StaysAtReservoirTemperature_AndNothingEverLeaves()
    {
        var states = Timeline().ToArray();
        Assert.All(states, state =>
        {
            Assert.Equal(90, state.TemperatureC);
            Assert.Equal(SwellStoryModel.GasDots, state.AddedDots + state.PumpDots);
            Assert.Equal(state.AddedDots, state.DissolvedDots + state.FreeDots);
            Assert.True(state.FreeDots >= 0 && state.DissolvedDots >= 0 && state.PumpDots >= 0);
            Assert.True(state.FreeUnits >= -Tolerance);
            Assert.InRange(state.GasCapVolume, -Tolerance, state.CellVolume);
            Assert.InRange(state.LiquidVolume, .9, state.CellVolume + Tolerance);
            // The drawing's cell is sized for the largest volume, just after the third injection (≈ 1.40).
            Assert.InRange(state.CellVolume, .9, 1.41);
            Assert.Equal(SwellStoryModel.OilUnits + state.AddedUnits, state.UnitsInCell);
        });
        for (var index = 1; index < states.Length; index++)
        {
            Assert.True(states[index].AddedUnits >= states[index - 1].AddedUnits - Tolerance);
            Assert.True(states[index].RecordedPoints.Count >= states[index - 1].RecordedPoints.Count);
        }

        var final = states[^1];
        Assert.Equal(SwellStoryModel.GasDots, final.AddedDots);
        Assert.Equal(0, final.FreeDots);
        Assert.Equal(SwellStoryModel.AllRecordedPoints.Count, final.RecordedPoints.Count);
    }

    [Fact]
    public void Inject_HoldsPressure_MovesThePistonUp_AndAddsExactlyTheNarratedPortion()
    {
        foreach (var scene in ScenesOf(SwellStoryPhase.Inject))
        {
            var before = SwellStoryModel.Rounds[scene.Round - 1];
            var after = SwellStoryModel.Rounds[scene.Round];
            var states = Dense.Select(progress => SwellStoryModel.StateAt(scene.Index, progress)).ToArray();
            Assert.All(states, state =>
            {
                Assert.Equal(after.InjectionPsia, state.PressurePsia);
                Assert.Equal(before.SwollenVolume, state.LiquidVolume);
                Assert.Equal(state.AddedUnits - before.AddedUnits, state.FreeUnits, Tolerance);
            });
            Assert.All(states[..^1], state => Assert.True(state.ValveOpen));
            Assert.False(states[^1].ValveOpen);
            for (var index = 1; index < states.Length; index++)
            {
                Assert.True(states[index].CellVolume > states[index - 1].CellVolume);
                Assert.True(states[index].AddedUnits >= states[index - 1].AddedUnits);
            }

            // The pump finishes early, so the last gas can still travel to the cell before the motion ends.
            Assert.Equal(after.AddedUnits, SwellStoryModel.StateAt(scene.Index, SwellStoryModel.InjectFlowShare).AddedUnits, Tolerance);
            var end = states[^1];
            var portion = SwellStoryModel.RoundUnits(SwellStoryModel.PortionUnits(scene.Round));
            Assert.Equal(after.InjectedCellVolume, end.CellVolume);
            Assert.Equal(portion, end.FreeDots);
            Assert.Equal(portion, end.AddedDots - SwellStoryModel.StateAt(scene.Index, 0).AddedDots);
            Assert.Contains(scene.Cues, cue => cue.Text.Contains(SwellStoryModel.UnitsText(portion), StringComparison.Ordinal));
            Assert.Contains(scene.Cues, cue => cue.Text.Contains(
                (SwellStoryModel.OilUnits + after.AddedUnits).ToString("0", CultureInfo.InvariantCulture) + " units", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Mix_RaisesPressure_ShrinksTheCell_AndDissolvesAllTheGas()
    {
        foreach (var scene in ScenesOf(SwellStoryPhase.Mix))
        {
            var after = SwellStoryModel.Rounds[scene.Round];
            var states = Dense.Select(progress => SwellStoryModel.StateAt(scene.Index, progress)).ToArray();
            Assert.All(states, state => Assert.False(state.ValveOpen));
            for (var index = 1; index < states.Length; index++)
            {
                Assert.True(states[index].PressurePsia > states[index - 1].PressurePsia);
                Assert.True(states[index].CellVolume < states[index - 1].CellVolume);
                Assert.True(states[index].FreeUnits <= states[index - 1].FreeUnits + Tolerance);
            }

            // The last bubble goes at the new saturation pressure; then the single liquid is squeezed to the mixing pressure.
            var saturated = SwellStoryModel.StateAt(scene.Index, SwellStoryModel.DissolveShare);
            Assert.Equal(after.SaturationPsia, saturated.PressurePsia, Tolerance);
            Assert.Equal(after.SwollenVolume, saturated.CellVolume, Tolerance);
            Assert.Equal(0, saturated.FreeUnits, Tolerance);
            Assert.Equal(0, saturated.GasCapVolume, Tolerance);

            var end = states[^1];
            Assert.Equal(6000, end.PressurePsia);
            Assert.Equal(after.MixPsia, end.PressurePsia);
            Assert.Equal(after.MixedVolume, end.CellVolume);
            Assert.Equal(end.CellVolume, end.LiquidVolume);
            Assert.Equal(0, end.FreeDots);
            Assert.Equal(end.AddedDots, end.DissolvedDots);
            Assert.Contains("6,000", string.Join(" ", scene.Cues.Select(cue => cue.Text)), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Measure_IsACce_LoweringPressureToTheNewBubblePoint()
    {
        foreach (var scene in ScenesOf(SwellStoryPhase.Measure))
        {
            var after = SwellStoryModel.Rounds[scene.Round];
            var states = Dense.Select(progress => SwellStoryModel.StateAt(scene.Index, progress)).ToArray();
            Assert.All(states, state =>
            {
                Assert.False(state.ValveOpen);
                Assert.Equal(after.AddedUnits, state.AddedUnits);
                Assert.Equal(0, state.FreeUnits);
                Assert.Equal(state.CellVolume, state.LiquidVolume);
                Assert.InRange(state.PressurePsia, after.SaturationPsia, after.MixPsia);
            });
            for (var index = 1; index < states.Length; index++)
            {
                Assert.True(states[index].PressurePsia < states[index - 1].PressurePsia);
                Assert.True(states[index].CellVolume > states[index - 1].CellVolume);
            }

            Assert.All(states[..^1], state => Assert.False(state.FirstBubble));
            var end = states[^1];
            Assert.True(end.FirstBubble);
            Assert.Equal(after.SaturationPsia, end.PressurePsia);
            Assert.Equal(after.SwollenVolume, end.CellVolume);
            Assert.Contains(scene.Cues, cue => cue.Text.Contains(
                after.SaturationPsia.ToString("N0", CultureInfo.InvariantCulture), StringComparison.Ordinal));
        }
    }

    [Fact]
    public void BubblePointAndSwelling_RiseWithEveryPortion()
    {
        var points = SwellStoryModel.AllRecordedPoints;
        Assert.Equal(SwellStoryModel.Rounds.Count, points.Count);
        for (var index = 1; index < points.Count; index++)
        {
            Assert.Equal(index, points[index].Round);
            Assert.True(points[index].AddedUnits > points[index - 1].AddedUnits);
            Assert.True(points[index].SaturationPsia > points[index - 1].SaturationPsia);
            Assert.True(points[index].SwollenVolume > points[index - 1].SwollenVolume);
        }

        foreach (var scene in ScenesOf(SwellStoryPhase.Record))
        {
            var state = SwellStoryModel.StateAt(scene.Index, 0);
            Assert.Equal(scene.Round + 1, state.RecordedPoints.Count);
            Assert.Equal(SwellStoryModel.Rounds[scene.Round].SwollenVolume, state.RecordedPoints[^1].SwollenVolume);
        }
    }

    [Fact]
    public void ConsecutiveScenes_JoinWithoutJumps()
    {
        var scenes = SwellStoryModel.Scenes;
        for (var index = 1; index < scenes.Count; index++)
        {
            var end = SwellStoryModel.StateAt(index - 1, 1);
            var start = SwellStoryModel.StateAt(index, 0);
            Assert.Equal(end.PressurePsia, start.PressurePsia, Tolerance);
            Assert.Equal(end.TemperatureC, start.TemperatureC, Tolerance);
            Assert.Equal(end.CellVolume, start.CellVolume, Tolerance);
            Assert.Equal(end.LiquidVolume, start.LiquidVolume, Tolerance);
            Assert.Equal(end.GasCapVolume, start.GasCapVolume, Tolerance);
            Assert.Equal(end.AddedUnits, start.AddedUnits, Tolerance);
            Assert.Equal(end.FreeUnits, start.FreeUnits, Tolerance);
            Assert.Equal(end.AddedDots, start.AddedDots);
            Assert.Equal(end.FreeDots, start.FreeDots);
            // Writing the reading down is the one deliberate jump: a Record scene opens with its new graph point.
            var newPoints = start.Scene.Phase == SwellStoryPhase.Record ? 1 : 0;
            Assert.Equal(end.RecordedPoints.Count + newPoints, start.RecordedPoints.Count);
        }
    }

    [Fact]
    public void Narration_UsesCorrectSingularAndPluralUnits()
    {
        var texts = SwellStoryModel.Scenes.SelectMany(scene => scene.Cues.Select(cue => cue.Text).Append(scene.ScienceNote)).ToArray();
        Assert.DoesNotContain(texts, text => Regex.IsMatch(text, @"(?<![0-9.])1 units"));
        Assert.DoesNotContain(texts, text => text.Contains("units more", StringComparison.Ordinal));
    }
}
