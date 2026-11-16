using System.Text.RegularExpressions;
using AgenticLab.Web.Pvt;
using Xunit;

namespace AgenticLab.Web.Tests;

public sealed class MsstStoryModelTests
{
    private const double Tolerance = 1e-9;
    private static readonly double[] Samples = [0, .25, .5, .75, 1];

    private static IEnumerable<MsstStoryState> Timeline() =>
        MsstStoryModel.Scenes.SelectMany(scene => Samples.Select(progress => MsstStoryModel.StateAt(scene.Index, progress)));

    private static IEnumerable<MsstStoryScene> ScenesOf(MsstStoryPhase phase) =>
        MsstStoryModel.Scenes.Where(scene => scene.Phase == phase);

    [Fact]
    public void Scenes_RepeatExpandSettleWithdrawRecord_ForEachStop_ThenResults()
    {
        var scenes = MsstStoryModel.Scenes;
        MsstStoryPhase[] stage = [MsstStoryPhase.Expand, MsstStoryPhase.Settle, MsstStoryPhase.Withdraw, MsstStoryPhase.Record];
        MsstStoryPhase[] expected =
        [
            MsstStoryPhase.Intro, MsstStoryPhase.Start,
            .. stage, .. stage, .. stage,
            MsstStoryPhase.Results, MsstStoryPhase.Summary,
        ];
        Assert.Equal(3, MsstStoryModel.StageCount);
        Assert.Equal(expected, scenes.Select(scene => scene.Phase));
        Assert.Equal(Enumerable.Range(0, scenes.Count), scenes.Select(scene => scene.Index));
        Assert.Equal(new[] { 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 0, 0 }, scenes.Select(scene => scene.Stage));
        Assert.Equal(
            new[] { "Well to tank", "Start", "Sep 1", "Sep 2", "Tank", "Results", "Summary" },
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
        var steps = MsstStoryModel.Steps;
        Assert.Equal(MsstStoryModel.Scenes.Sum(scene => scene.Cues.Count), steps.Count);
        Assert.Equal(Enumerable.Range(0, steps.Count), steps.Select(step => step.Index));
        foreach (var scene in MsstStoryModel.Scenes)
        {
            var moving = steps.Where(step => step.SceneIndex == scene.Index && step.Moves).ToArray();
            if (scene.Phase is MsstStoryPhase.Expand or MsstStoryPhase.Settle or MsstStoryPhase.Withdraw)
            {
                var step = Assert.Single(moving);
                Assert.Equal(scene.MotionCue, step.CueIndex);
                Assert.NotEqual(MsstFocus.None, step.Cue.Focus);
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
        var expand = ScenesOf(MsstStoryPhase.Expand).First();
        var first = MsstStoryModel.FirstStepOf(expand.Index);
        Assert.Equal(0, MsstStoryModel.ProgressAt(first, .7));
        Assert.Equal(.4, MsstStoryModel.ProgressAt(first + 1, .4), Tolerance);
        Assert.Equal(1, MsstStoryModel.ProgressAt(first + 1, 3));
        Assert.Equal(0, MsstStoryModel.ProgressAt(first + 1, double.NaN));
        Assert.Equal(1, MsstStoryModel.ProgressAt(first + 2, 0));
        Assert.Equal(1, MsstStoryModel.ProgressAt(0, 0));

        var laterSettle = ScenesOf(MsstStoryPhase.Settle).Last();
        Assert.Equal(.5, MsstStoryModel.ProgressAt(MsstStoryModel.FirstStepOf(laterSettle.Index), .5), Tolerance);
    }

    [Fact]
    public void StateAt_ClampsProgressAndSceneIndex()
    {
        var expand = ScenesOf(MsstStoryPhase.Expand).First();
        var start = MsstStoryModel.StateAt(expand.Index, 0);
        var end = MsstStoryModel.StateAt(expand.Index, 1);
        Assert.All(new[] { MsstStoryModel.StateAt(expand.Index, double.NaN), MsstStoryModel.StateAt(expand.Index, -2) }, state =>
        {
            Assert.Equal(0, state.Progress);
            Assert.Equal(start.PressurePsia, state.PressurePsia);
            Assert.Equal(start.TemperatureC, state.TemperatureC);
            Assert.Equal(start.CellVolume, state.CellVolume);
        });
        var past = MsstStoryModel.StateAt(expand.Index, 5);
        Assert.Equal(1, past.Progress);
        Assert.Equal(end.PressurePsia, past.PressurePsia);
        Assert.Equal(end.CellVolume, past.CellVolume);
        Assert.Equal(MsstStoryPhase.Summary, MsstStoryModel.StateAt(999, 0).Scene.Phase);
        Assert.Equal(MsstStoryPhase.Intro, MsstStoryModel.StateAt(-4, 0).Scene.Phase);
    }

    [Fact]
    public void Stages_MatchTheMsstWorkbenchSequence()
    {
        var experiment = PvtExperiments.Find("separator");
        Assert.NotNull(experiment);
        var stages = MsstStoryModel.Stages;
        Assert.Equal(experiment.Steps.Count, 1 + 2 * MsstStoryModel.StageCount);
        Assert.Equal(experiment.Steps[0].PressurePsia, MsstStoryModel.ReservoirPsia);
        Assert.Equal(experiment.Steps[0].TemperatureC, MsstStoryModel.ReservoirTemperatureC);
        Assert.Equal(1, stages[0].OilVolume);
        Assert.Equal(0, stages[0].RemovedUnits);
        for (var s = 1; s < stages.Count; s++)
        {
            var expand = experiment.Steps[2 * s - 1];
            var withdraw = experiment.Steps[2 * s];
            Assert.Equal(PvtOperation.Expand, expand.Operation);
            Assert.Equal(PvtOperation.Withdraw, withdraw.Operation);
            Assert.Equal(withdraw.PressurePsia, stages[s].PressurePsia);
            Assert.Equal(withdraw.TemperatureC, stages[s].TemperatureC);
            Assert.Equal(expand.CellVolume, stages[s].ExpandedVolume);
            Assert.Equal(withdraw.LiquidVolume, stages[s].OilVolume);
            Assert.Equal(withdraw.MolesRemoved, stages[s].RemovedUnits);
        }

        Assert.Equal(new[] { 5000, 700, 150, 14.7 }, stages.Select(stage => stage.PressurePsia));
        Assert.Equal(new[] { 110, 60, 35, 15.6 }, stages.Select(stage => stage.TemperatureC));
        Assert.Equal(new[] { 1, .86, .81, .79 }, stages.Select(stage => stage.OilVolume));
        Assert.Equal(new double[] { 38, 8, 1 }, Enumerable.Range(1, 3).Select(MsstStoryModel.StageUnits));
        Assert.Equal(MsstStoryModel.InitialGasUnits, stages[^1].RemovedUnits);
    }

    [Fact]
    public void Bo_IsReservoirOilOverStockTankOil()
    {
        Assert.Equal(.79, MsstStoryModel.StockTankOilVolume);
        Assert.Equal(1 / .79, MsstStoryModel.Bo, Tolerance);
        Assert.Equal(1.27, Math.Round(MsstStoryModel.Bo, 2));
        Assert.Contains("1.27", MsstStoryModel.Scenes.Single(scene => scene.Phase == MsstStoryPhase.Results).Cues[^1].Text);
    }

    [Fact]
    public void BoAppears_FromTheResultsKeyIdeaOnwards()
    {
        var results = ScenesOf(MsstStoryPhase.Results).Single();
        var key = MsstStoryModel.FirstStepOf(results.Index) + results.Cues.Count - 1;
        Assert.False(MsstStoryModel.BoVisibleAt(key - 1));
        Assert.True(MsstStoryModel.BoVisibleAt(key));
        Assert.True(MsstStoryModel.BoVisibleAt(MsstStoryModel.Steps.Count - 1));
        Assert.All(Enumerable.Range(0, key), index => Assert.False(MsstStoryModel.BoVisibleAt(index)));
    }

    [Fact]
    public void Material_IsConservedEverywhere_AndBottlesHoldTheRemovedGas()
    {
        Assert.Equal(MsstStoryModel.TotalUnits, MsstStoryModel.OilDots + MsstStoryModel.GasDots);
        Assert.Equal(MsstStoryModel.InitialGasUnits, MsstStoryModel.GasDots);
        Assert.All(Timeline(), state =>
        {
            Assert.Equal(MsstStoryModel.InitialGasUnits, state.RemovedUnits + state.FreeUnits + state.DissolvedUnits, 1e-6);
            Assert.Equal(MsstStoryModel.GasDots, state.RemovedDots + state.FreeDots + state.DissolvedDots);
            Assert.True(state.FreeDots >= 0 && state.DissolvedDots >= 0);
            Assert.Equal(state.RemovedDots, Enumerable.Range(1, MsstStoryModel.StageCount).Sum(state.BottleDots));
            Assert.InRange(state.LiquidVolume, 0, state.CellVolume + Tolerance);
            Assert.InRange(state.GasCapVolume, 0, state.GasVolume + Tolerance);
            Assert.InRange(state.Settle, 0, 1);
            // The drawing's cell holds at most twice the reservoir oil volume.
            Assert.InRange(state.CellVolume, .5, 2 + Tolerance);
            Assert.InRange(state.StopPosition, 0, MsstStoryModel.StageCount);
        });
    }

    [Fact]
    public void Withdraw_SendsAllOfAStopsGas_IntoThatStopsBottle_AsNarrated()
    {
        foreach (var scene in ScenesOf(MsstStoryPhase.Withdraw))
        {
            var units = MsstStoryModel.RoundUnits(MsstStoryModel.StageUnits(scene.Stage));
            var start = MsstStoryModel.StateAt(scene.Index, 0);
            var end = MsstStoryModel.StateAt(scene.Index, 1);
            Assert.Equal(0, start.BottleDots(scene.Stage));
            Assert.Equal(units, end.BottleDots(scene.Stage));
            for (var other = scene.Stage + 1; other <= MsstStoryModel.StageCount; other++)
                Assert.Equal(0, end.BottleDots(other));
            for (var earlier = 1; earlier < scene.Stage; earlier++)
                Assert.Equal(MsstStoryModel.RoundUnits(MsstStoryModel.StageUnits(earlier)), end.BottleDots(earlier));

            // The narration names the same number of units the bottle ends up holding.
            Assert.Contains(scene.Cues, cue => cue.Text.Contains(MsstStoryModel.UnitsText(units), StringComparison.Ordinal) &&
                cue.Text.Contains($"bottle {scene.Stage}", StringComparison.Ordinal));
            Assert.Contains(ScenesOf(MsstStoryPhase.Expand).Single(expand => expand.Stage == scene.Stage).Cues,
                cue => cue.Text.Contains(MsstStoryModel.UnitsText(units), StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Withdraw_HoldsPressureAndTemperature_AndRemovesAllFreeGas()
    {
        foreach (var scene in ScenesOf(MsstStoryPhase.Withdraw))
        {
            var after = MsstStoryModel.Stages[scene.Stage];
            var states = Samples.Select(progress => MsstStoryModel.StateAt(scene.Index, progress)).ToArray();
            Assert.All(states, state =>
            {
                Assert.Equal(after.PressurePsia, state.PressurePsia);
                Assert.Equal(after.TemperatureC, state.TemperatureC);
                Assert.Equal(after.OilVolume, state.LiquidVolume);
            });
            Assert.All(states[..^1], state => Assert.True(state.ValveOpen));

            var end = states[^1];
            Assert.False(end.ValveOpen);
            Assert.Equal(0, end.FreeUnits, Tolerance);
            Assert.Equal(0, end.FreeDots);
            Assert.Equal(after.OilVolume, end.CellVolume, Tolerance);
            Assert.Equal(after.RemovedUnits, end.RemovedUnits, Tolerance);
            for (var index = 1; index < states.Length; index++)
            {
                Assert.True(states[index].CellVolume < states[index - 1].CellVolume);
                Assert.True(states[index].RemovedUnits > states[index - 1].RemovedUnits);
            }
        }
    }

    [Fact]
    public void Expand_LowersPressureAndTemperatureTogether_AlongTheFittedPath()
    {
        foreach (var scene in ScenesOf(MsstStoryPhase.Expand))
        {
            var before = MsstStoryModel.Stages[scene.Stage - 1];
            var after = MsstStoryModel.Stages[scene.Stage];
            var start = MsstStoryModel.StateAt(scene.Index, 0);
            var middle = MsstStoryModel.StateAt(scene.Index, .5);
            var end = MsstStoryModel.StateAt(scene.Index, 1);

            Assert.Equal(before.PressurePsia, start.PressurePsia, Tolerance);
            Assert.Equal(before.TemperatureC, start.TemperatureC);
            Assert.Equal(0, start.FreeUnits, Tolerance);
            Assert.Equal(after.PressurePsia, end.PressurePsia);
            Assert.Equal(after.TemperatureC, end.TemperatureC);
            Assert.Equal(after.ExpandedVolume, end.CellVolume);
            Assert.Equal(after.OilVolume, end.LiquidVolume, Tolerance);
            Assert.Equal(MsstStoryModel.StageUnits(scene.Stage), end.FreeUnits, Tolerance);
            Assert.All(new[] { start, middle, end }, state => Assert.False(state.ValveOpen));

            // Temperature changes evenly in time; pressure follows P ∝ V^−γ through both equilibrium states.
            Assert.Equal((before.TemperatureC + after.TemperatureC) / 2, middle.TemperatureC, Tolerance);
            var gamma = Math.Log(before.PressurePsia / after.PressurePsia) / Math.Log(after.ExpandedVolume / before.OilVolume);
            Assert.Equal(before.PressurePsia * Math.Pow(middle.CellVolume / before.OilVolume, -gamma), middle.PressurePsia, 1e-6);
            Assert.InRange(middle.PressurePsia, after.PressurePsia, before.PressurePsia);

            // Gas released and oil shrinkage both follow the share of the pressure drop already taken.
            var share = (before.PressurePsia - middle.PressurePsia) / (before.PressurePsia - after.PressurePsia);
            Assert.Equal(MsstStoryModel.StageUnits(scene.Stage) * share, middle.FreeUnits, 1e-6);
            Assert.Equal(before.OilVolume + (after.OilVolume - before.OilVolume) * share, middle.LiquidVolume, 1e-6);
        }
    }

    [Fact]
    public void SaturatedStart_ReleasesGasAsSoonAsThePressureFalls()
    {
        var first = ScenesOf(MsstStoryPhase.Expand).First();
        var early = MsstStoryModel.StateAt(first.Index, .02);
        Assert.True(early.PressurePsia < MsstStoryModel.ReservoirPsia);
        Assert.True(early.FreeUnits > 0);
        Assert.Contains("saturated", ScenesOf(MsstStoryPhase.Start).Single().ScienceNote, StringComparison.Ordinal);
        Assert.Contains("undersaturated", ScenesOf(MsstStoryPhase.Start).Single().ScienceNote, StringComparison.Ordinal);
    }

    [Fact]
    public void ConsecutiveScenes_JoinWithoutJumps()
    {
        var scenes = MsstStoryModel.Scenes;
        for (var index = 1; index < scenes.Count; index++)
        {
            var end = MsstStoryModel.StateAt(index - 1, 1);
            var start = MsstStoryModel.StateAt(index, 0);
            Assert.Equal(end.PressurePsia, start.PressurePsia, Tolerance);
            Assert.Equal(end.TemperatureC, start.TemperatureC, Tolerance);
            Assert.Equal(end.CellVolume, start.CellVolume, Tolerance);
            Assert.Equal(end.LiquidVolume, start.LiquidVolume, Tolerance);
            Assert.Equal(end.GasCapVolume, start.GasCapVolume, Tolerance);
            Assert.Equal(end.FreeUnits, start.FreeUnits, Tolerance);
            Assert.Equal(end.RemovedUnits, start.RemovedUnits, Tolerance);
            Assert.Equal(end.RemovedDots, start.RemovedDots);
            Assert.Equal(end.FreeDots, start.FreeDots);
            Assert.Equal(end.StopPosition, start.StopPosition, Tolerance);
            // Writing the reading down is the one deliberate jump: a Record scene opens with its new graph point.
            var newPoints = start.Scene.Phase == MsstStoryPhase.Record ? 1 : 0;
            Assert.Equal(end.RecordedPoints.Count + newPoints, start.RecordedPoints.Count);
        }
    }

    [Fact]
    public void Timeline_NeverRaisesPressureOrTemperature_AndNeverGivesGasBack()
    {
        var states = Timeline().ToArray();
        for (var index = 1; index < states.Length; index++)
        {
            Assert.True(states[index].PressurePsia <= states[index - 1].PressurePsia + 1e-6);
            Assert.True(states[index].TemperatureC <= states[index - 1].TemperatureC + Tolerance);
            Assert.True(states[index].LiquidVolume <= states[index - 1].LiquidVolume + Tolerance);
            Assert.True(states[index].RemovedUnits >= states[index - 1].RemovedUnits - Tolerance);
            Assert.True(states[index].DissolvedUnits <= states[index - 1].DissolvedUnits + Tolerance);
            Assert.True(states[index].StopPosition >= states[index - 1].StopPosition - Tolerance);
            Assert.True(states[index].RecordedPoints.Count >= states[index - 1].RecordedPoints.Count);
        }

        var final = states[^1];
        Assert.Equal(MsstStoryModel.InitialGasUnits, final.RemovedUnits);
        Assert.Equal(0, final.DissolvedDots);
        Assert.Equal(MsstStoryModel.StockTankOilVolume, final.LiquidVolume);
        Assert.Equal(MsstStoryModel.AllRecordedPoints.Count, final.RecordedPoints.Count);
        Assert.Equal(new[] { 38, 8, 1 }, Enumerable.Range(1, 3).Select(final.BottleDots));
    }

    [Fact]
    public void RecordedPoints_AreEachStopsOilAtItsOwnConditions()
    {
        var points = MsstStoryModel.AllRecordedPoints;
        Assert.Equal(MsstStoryModel.Stages.Count, points.Count);
        for (var index = 0; index < points.Count; index++)
        {
            Assert.Equal(index, points[index].Stop);
            Assert.Equal(MsstStoryModel.Stages[index].PressurePsia, points[index].PressurePsia);
            Assert.Equal(MsstStoryModel.Stages[index].TemperatureC, points[index].TemperatureC);
            Assert.Equal(MsstStoryModel.Stages[index].OilVolume, points[index].OilVolume);
        }

        foreach (var scene in ScenesOf(MsstStoryPhase.Record))
            Assert.Equal(scene.Stage + 1, MsstStoryModel.StateAt(scene.Index, 0).RecordedPoints.Count);
    }

    [Fact]
    public void Narration_UsesCorrectSingularAndPluralUnits()
    {
        var texts = MsstStoryModel.Scenes.SelectMany(scene => scene.Cues.Select(cue => cue.Text).Append(scene.ScienceNote)).ToArray();
        Assert.DoesNotContain(texts, text => Regex.IsMatch(text, @"(?<![0-9.])1 units"));
        Assert.DoesNotContain(texts, text => Regex.IsMatch(text, @"(?<![0-9.])1 unit of gas are"));
        Assert.DoesNotContain(texts, text => text.Contains("units more", StringComparison.Ordinal));
    }
}
