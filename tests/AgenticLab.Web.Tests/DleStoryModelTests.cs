using AgenticLab.Web.Pvt;
using Xunit;

namespace AgenticLab.Web.Tests;

public sealed class DleStoryModelTests
{
    private const double Tolerance = 1e-9;
    private static readonly double[] Samples = [0, .25, .5, .75, 1];

    private static IEnumerable<DleStoryState> Timeline() =>
        DleStoryModel.Scenes.SelectMany(scene => Samples.Select(progress => DleStoryModel.StateAt(scene.Index, progress)));

    private static IEnumerable<DleStoryScene> ScenesOf(DleStoryPhase phase) =>
        DleStoryModel.Scenes.Where(scene => scene.Phase == phase);

    [Fact]
    public void Scenes_RepeatExpandSettleWithdrawRecord_ThenTheLastStepAndCooling()
    {
        var scenes = DleStoryModel.Scenes;
        DleStoryPhase[] stage = [DleStoryPhase.Expand, DleStoryPhase.Settle, DleStoryPhase.Withdraw, DleStoryPhase.Record];
        DleStoryPhase[] expected =
        [
            DleStoryPhase.Intro, DleStoryPhase.Start,
            .. stage, .. stage, .. stage, .. stage,
            DleStoryPhase.LastStep, DleStoryPhase.Cool, DleStoryPhase.Summary,
        ];
        Assert.Equal(4, DleStoryModel.StageCount);
        Assert.Equal(expected, scenes.Select(scene => scene.Phase));
        Assert.Equal(Enumerable.Range(0, scenes.Count), scenes.Select(scene => scene.Index));
        Assert.Equal(
            new[] { 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 0, 0, 0 },
            scenes.Select(scene => scene.Stage));
        Assert.All(scenes, scene =>
        {
            Assert.NotEmpty(scene.Cues);
            Assert.False(string.IsNullOrWhiteSpace(scene.Title));
            Assert.False(string.IsNullOrWhiteSpace(scene.Group));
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
        var steps = DleStoryModel.Steps;
        Assert.Equal(DleStoryModel.Scenes.Sum(scene => scene.Cues.Count), steps.Count);
        Assert.Equal(Enumerable.Range(0, steps.Count), steps.Select(step => step.Index));
        foreach (var scene in DleStoryModel.Scenes)
        {
            var moving = steps.Where(step => step.SceneIndex == scene.Index && step.Moves).ToArray();
            if (scene.Phase is DleStoryPhase.Expand or DleStoryPhase.Settle or DleStoryPhase.Withdraw
                or DleStoryPhase.LastStep or DleStoryPhase.Cool)
            {
                var step = Assert.Single(moving);
                Assert.Equal(scene.MotionCue, step.CueIndex);
                Assert.NotEqual(DleFocus.None, step.Cue.Focus);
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
        var expand = ScenesOf(DleStoryPhase.Expand).First();
        var first = DleStoryModel.FirstStepOf(expand.Index);
        Assert.Equal(0, DleStoryModel.ProgressAt(first, .7));
        Assert.Equal(.4, DleStoryModel.ProgressAt(first + 1, .4), Tolerance);
        Assert.Equal(1, DleStoryModel.ProgressAt(first + 1, 3));
        Assert.Equal(0, DleStoryModel.ProgressAt(first + 1, double.NaN));
        Assert.Equal(1, DleStoryModel.ProgressAt(first + 2, 0));
        Assert.Equal(1, DleStoryModel.ProgressAt(0, 0));

        var laterSettle = ScenesOf(DleStoryPhase.Settle).Last();
        Assert.Equal(.5, DleStoryModel.ProgressAt(DleStoryModel.FirstStepOf(laterSettle.Index), .5), Tolerance);
    }

    [Fact]
    public void StateAt_ClampsProgressAndSceneIndex()
    {
        var expand = ScenesOf(DleStoryPhase.Expand).First();
        var start = DleStoryModel.StateAt(expand.Index, 0);
        var end = DleStoryModel.StateAt(expand.Index, 1);
        Assert.All(new[] { DleStoryModel.StateAt(expand.Index, double.NaN), DleStoryModel.StateAt(expand.Index, -2) }, state =>
        {
            Assert.Equal(0, state.Progress);
            Assert.Equal(start.PressurePsia, state.PressurePsia);
            Assert.Equal(start.CellVolume, state.CellVolume);
        });
        var past = DleStoryModel.StateAt(expand.Index, 5);
        Assert.Equal(1, past.Progress);
        Assert.Equal(end.PressurePsia, past.PressurePsia);
        Assert.Equal(end.CellVolume, past.CellVolume);
        Assert.Equal(DleStoryPhase.Summary, DleStoryModel.StateAt(999, 0).Scene.Phase);
        Assert.Equal(DleStoryPhase.Intro, DleStoryModel.StateAt(-4, 0).Scene.Phase);
    }

    [Fact]
    public void Stages_MatchTheDleWorkbenchSequence()
    {
        var experiment = PvtExperiments.Find("dle");
        Assert.NotNull(experiment);
        var stages = DleStoryModel.Stages;
        Assert.Equal(DleStoryModel.StageCount + 1, stages.Count);
        Assert.Equal(experiment.Steps.Count, 1 + 2 * DleStoryModel.StageCount);
        Assert.Equal(experiment.Steps[0].TemperatureC, DleStoryModel.TemperatureC);
        Assert.Equal(experiment.Steps[0].PressurePsia, DleStoryModel.BubblePointPsia);
        for (var s = 1; s < stages.Count; s++)
        {
            var expand = experiment.Steps[2 * s - 1];
            var withdraw = experiment.Steps[2 * s];
            Assert.Equal(withdraw.PressurePsia, stages[s].PressurePsia);
            Assert.Equal(expand.CellVolume, stages[s].ExpandedVolume);
            Assert.Equal(withdraw.LiquidVolume, stages[s].OilVolume);
            Assert.Equal(withdraw.MolesRemoved, stages[s].RemovedUnits);
            Assert.Equal(withdraw.LiquidVolume, withdraw.CellVolume, Tolerance);
        }

        Assert.Equal(new double[] { 3000, 2400, 1800, 1200, 600 }, stages.Select(stage => stage.PressurePsia));
        Assert.Equal(new double[] { 0, 8, 18, 30, 40 }, stages.Select(stage => stage.RemovedUnits));
        Assert.Equal(DleStoryModel.InitialGasUnits, stages[^1].RemovedUnits + DleStoryModel.LastStepUnits);
    }

    [Fact]
    public void StageData_RemovesGasRoughlyInProportionToPressureTimesGasVolume()
    {
        // n ∝ P·V/(Z·T) at constant T. Z drifts with pressure, so the ratio only has to stay within ±15 %.
        var stages = DleStoryModel.Stages;
        var ratios = Enumerable.Range(1, DleStoryModel.StageCount)
            .Select(s => DleStoryModel.StageUnits(s) /
                (stages[s].PressurePsia * (stages[s].ExpandedVolume - stages[s].OilVolume)))
            .ToArray();
        var mean = ratios.Average();
        Assert.All(ratios, ratio => Assert.InRange(ratio, mean * .85, mean * 1.15));
    }

    [Fact]
    public void Temperature_StaysAtReservoirTemperature_UntilTheOilIsCooled()
    {
        Assert.All(Timeline(), state =>
        {
            switch (state.Scene.Phase)
            {
                case DleStoryPhase.Cool:
                    Assert.InRange(state.TemperatureC, DleStoryModel.StandardTemperatureC, DleStoryModel.TemperatureC);
                    break;
                case DleStoryPhase.Summary:
                    Assert.Equal(DleStoryModel.StandardTemperatureC, state.TemperatureC);
                    break;
                default:
                    Assert.Equal(DleStoryModel.TemperatureC, state.TemperatureC);
                    break;
            }
        });

        var cool = ScenesOf(DleStoryPhase.Cool).Single();
        Assert.Equal(DleStoryModel.AtmosphericPsia, DleStoryModel.StateAt(cool.Index, 0).PressurePsia);
        Assert.Equal(DleStoryModel.AtmosphericPsia, DleStoryModel.StateAt(cool.Index, 1).PressurePsia);
    }

    [Fact]
    public void Material_IsConserved_AndEveryDotIsAccountedFor()
    {
        Assert.Equal(DleStoryModel.TotalUnits, DleStoryModel.OilDots + DleStoryModel.GasDots);
        Assert.Equal(DleStoryModel.InitialGasUnits, DleStoryModel.GasDots);
        Assert.All(Timeline(), state =>
        {
            Assert.InRange(state.FreeUnits, 0, DleStoryModel.InitialGasUnits);
            Assert.InRange(state.RemovedUnits, 0, DleStoryModel.InitialGasUnits);
            Assert.Equal(DleStoryModel.InitialGasUnits, state.RemovedUnits + state.FreeUnits + state.DissolvedUnits, Tolerance);
            Assert.True(state.RemovedUnits + state.FreeUnits <= DleStoryModel.InitialGasUnits + Tolerance);
            Assert.InRange(state.FreeDots, 0, DleStoryModel.GasDots);
            Assert.InRange(state.DissolvedDots, 0, DleStoryModel.GasDots);
            Assert.Equal(DleStoryModel.GasDots, state.RemovedDots + state.FreeDots + state.DissolvedDots);
            Assert.InRange(state.Settle, 0, 1);
        });
    }

    [Fact]
    public void Volumes_AreConsistent_AndTheGasCapNeverExceedsTheGas()
    {
        Assert.All(Timeline(), state =>
        {
            Assert.True(state.LiquidVolume > 0);
            Assert.True(state.LiquidVolume <= state.CellVolume + Tolerance);
            Assert.InRange(state.GasCapVolume, 0, state.GasVolume + Tolerance);
            if (state.FreeUnits == 0)
                Assert.Equal(state.CellVolume, state.LiquidVolume, Tolerance);
        });
    }

    [Fact]
    public void Expansion_LowersPressureSmoothly_WithTheValveClosed()
    {
        foreach (var scene in ScenesOf(DleStoryPhase.Expand))
        {
            var before = DleStoryModel.Stages[scene.Stage - 1];
            var after = DleStoryModel.Stages[scene.Stage];
            var states = Samples.Select(progress => DleStoryModel.StateAt(scene.Index, progress)).ToArray();
            Assert.Equal(before.PressurePsia, states[0].PressurePsia, Tolerance);
            Assert.Equal(after.PressurePsia, states[^1].PressurePsia, Tolerance);
            Assert.Equal(after.ExpandedVolume, states[^1].CellVolume, Tolerance);
            Assert.Equal(after.OilVolume, states[^1].LiquidVolume, Tolerance);
            Assert.Equal(DleStoryModel.StageUnits(scene.Stage), states[^1].FreeUnits, Tolerance);
            for (var index = 1; index < states.Length; index++)
            {
                Assert.True(states[index].PressurePsia < states[index - 1].PressurePsia);
                Assert.True(states[index].CellVolume > states[index - 1].CellVolume);
                Assert.True(states[index].FreeUnits > states[index - 1].FreeUnits);
            }

            Assert.All(states, state =>
            {
                Assert.False(state.ValveOpen);
                Assert.Equal(before.RemovedUnits, state.RemovedUnits);
                Assert.Equal(0, state.GasCapVolume);
            });
        }
    }

    [Fact]
    public void Settling_OnlyMovesTheFreeGasToTheCap()
    {
        foreach (var scene in ScenesOf(DleStoryPhase.Settle))
        {
            var start = DleStoryModel.StateAt(scene.Index, 0);
            var end = DleStoryModel.StateAt(scene.Index, 1);
            Assert.Equal(0, start.GasCapVolume);
            Assert.Equal(end.GasVolume, end.GasCapVolume, Tolerance);
            Assert.Equal(start.PressurePsia, end.PressurePsia);
            Assert.Equal(start.CellVolume, end.CellVolume);
            Assert.Equal(start.FreeUnits, end.FreeUnits);
            Assert.Equal(start.RemovedUnits, end.RemovedUnits);
            Assert.False(end.ValveOpen);
        }
    }

    [Fact]
    public void Withdrawal_KeepsPressureConstant_AndRemovesAllFreeGas()
    {
        foreach (var scene in ScenesOf(DleStoryPhase.Withdraw))
        {
            var after = DleStoryModel.Stages[scene.Stage];
            var states = Samples.Select(progress => DleStoryModel.StateAt(scene.Index, progress)).ToArray();
            Assert.All(states, state =>
            {
                Assert.Equal(after.PressurePsia, state.PressurePsia);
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
    public void ConsecutiveScenes_JoinWithoutJumps()
    {
        var scenes = DleStoryModel.Scenes;
        for (var index = 1; index < scenes.Count; index++)
        {
            var end = DleStoryModel.StateAt(index - 1, 1);
            var start = DleStoryModel.StateAt(index, 0);
            Assert.Equal(end.PressurePsia, start.PressurePsia, Tolerance);
            Assert.Equal(end.TemperatureC, start.TemperatureC, Tolerance);
            Assert.Equal(end.CellVolume, start.CellVolume, Tolerance);
            Assert.Equal(end.LiquidVolume, start.LiquidVolume, Tolerance);
            Assert.Equal(end.GasCapVolume, start.GasCapVolume, Tolerance);
            Assert.Equal(end.FreeUnits, start.FreeUnits, Tolerance);
            Assert.Equal(end.RemovedUnits, start.RemovedUnits, Tolerance);
            Assert.Equal(end.RemovedDots, start.RemovedDots);
            Assert.Equal(end.FreeDots, start.FreeDots);
            // Writing the reading down is the one deliberate jump: a Record scene opens with its new graph point.
            var newPoints = start.Scene.Phase == DleStoryPhase.Record ? 1 : 0;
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
            Assert.True(states[index].RecordedPoints.Count >= states[index - 1].RecordedPoints.Count);
        }

        var final = states[^1];
        Assert.Equal(DleStoryModel.InitialGasUnits, final.RemovedUnits);
        Assert.Equal(0, final.DissolvedDots);
        Assert.Equal(DleStoryModel.ResidualOilVolume, final.LiquidVolume);
        Assert.True(final.ResidualMeasured);
    }

    [Fact]
    public void LastStepAndCooling_EndWithGasFreeResidualOilAt60F()
    {
        var lastStep = ScenesOf(DleStoryPhase.LastStep).Single();
        var start = DleStoryModel.StateAt(lastStep.Index, 0);
        var end = DleStoryModel.StateAt(lastStep.Index, 1);
        Assert.Equal(DleStoryModel.Stages[^1].PressurePsia, start.PressurePsia);
        Assert.True(DleStoryModel.StateAt(lastStep.Index, .5).ValveOpen);
        Assert.False(end.ValveOpen);
        Assert.Equal(DleStoryModel.AtmosphericPsia, end.PressurePsia, Tolerance);
        Assert.Equal(DleStoryModel.OilAtAtmospheric, end.LiquidVolume, Tolerance);
        Assert.Equal(0, end.DissolvedUnits, Tolerance);
        Assert.Equal(DleStoryModel.StageCount + 2, end.RecordedPoints.Count);
        Assert.All(Samples, progress =>
        {
            var state = DleStoryModel.StateAt(lastStep.Index, progress);
            Assert.Equal(state.LiquidVolume, state.CellVolume);
            Assert.Equal(0, state.FreeUnits);
        });

        var cool = ScenesOf(DleStoryPhase.Cool).Single();
        Assert.False(DleStoryModel.StateAt(cool.Index, .99).ResidualMeasured);
        var cooled = DleStoryModel.StateAt(cool.Index, 1);
        Assert.True(cooled.ResidualMeasured);
        Assert.Equal(DleStoryModel.StandardTemperatureC, cooled.TemperatureC, Tolerance);
        Assert.Equal(DleStoryModel.ResidualOilVolume, cooled.LiquidVolume, Tolerance);

        // Thermal contraction of a light oil is of order 5e-4 to 1e-3 per °C.
        var perDegree = (DleStoryModel.OilAtAtmospheric - DleStoryModel.ResidualOilVolume) /
            DleStoryModel.OilAtAtmospheric / (DleStoryModel.TemperatureC - DleStoryModel.StandardTemperatureC);
        Assert.InRange(perDegree, 5e-4, 1e-3);
    }

    [Fact]
    public void RecordedPoints_GrowOnePerRecord_AndTheOilShrinksEveryStep()
    {
        foreach (var scene in ScenesOf(DleStoryPhase.Record))
            Assert.Equal(scene.Stage + 1, DleStoryModel.StateAt(scene.Index, 0).RecordedPoints.Count);

        var points = DleStoryModel.AllRecordedPoints;
        Assert.Equal(DleStoryModel.StageCount + 2, points.Count);
        Assert.Equal(1, points[0].OilVolume);
        Assert.Equal(DleStoryModel.AtmosphericPsia, points[^1].PressurePsia);
        for (var index = 1; index < points.Count; index++)
        {
            Assert.True(points[index].PressurePsia < points[index - 1].PressurePsia);
            Assert.True(points[index].OilVolume < points[index - 1].OilVolume);
        }

        Assert.True(DleStoryModel.ResidualPoint.OilVolume < points[^1].OilVolume);
    }

    [Fact]
    public void Bod_IsOilVolumePerResidualOilVolume()
    {
        Assert.Equal(1, DleStoryModel.ResidualPoint.Bod, Tolerance);
        Assert.Equal(
            new[] { 1.64, 1.54, 1.41, 1.26, 1.13, 1.05 },
            DleStoryModel.AllRecordedPoints.Select(point => Math.Round(point.Bod, 2)));

        var cool = ScenesOf(DleStoryPhase.Cool).Single();
        var coolStart = DleStoryModel.FirstStepOf(cool.Index);
        var coolKey = coolStart + cool.Cues.Count - 1;
        Assert.True(cool.Cues[^1].IsKeyIdea);
        Assert.False(DleStoryModel.BodVisibleAt(0));
        Assert.False(DleStoryModel.BodVisibleAt(coolKey - 1));
        Assert.True(DleStoryModel.BodVisibleAt(coolKey));
        Assert.True(DleStoryModel.BodVisibleAt(DleStoryModel.Steps.Count - 1));
    }

    [Fact]
    public void Narration_NamesTheSameNumberOfDotsTheCellShows()
    {
        foreach (var scene in ScenesOf(DleStoryPhase.Expand))
        {
            var units = DleStoryModel.StageUnits(scene.Stage);
            Assert.Equal(units, DleStoryModel.StateAt(scene.Index, 1).FreeDots);
            Assert.Contains(scene.Cues, cue => cue.Text.Contains($"{units} ", StringComparison.Ordinal) &&
                cue.Text.Contains("units", StringComparison.Ordinal));
        }

        foreach (var scene in ScenesOf(DleStoryPhase.Withdraw))
        {
            var units = DleStoryModel.StageUnits(scene.Stage);
            var moved = DleStoryModel.StateAt(scene.Index, 1).RemovedDots - DleStoryModel.StateAt(scene.Index, 0).RemovedDots;
            Assert.Equal(units, moved);
            Assert.Contains(scene.Cues, cue => cue.Text.Contains($"{units} units", StringComparison.Ordinal));
        }

        var lastRecord = ScenesOf(DleStoryPhase.Record).Last();
        var removed = DleStoryModel.StateAt(lastRecord.Index, 1).RemovedDots;
        var material = Assert.Single(lastRecord.Cues, cue => cue.Focus == DleFocus.Material);
        Assert.Contains($"{removed} of the {DleStoryModel.GasDots}", material.Text);
        Assert.Contains($"{DleStoryModel.GasDots - removed} are still dissolved", material.Text);

        var lastStep = ScenesOf(DleStoryPhase.LastStep).Single();
        var lastMoved = DleStoryModel.StateAt(lastStep.Index, 1).RemovedDots - DleStoryModel.StateAt(lastStep.Index, 0).RemovedDots;
        Assert.Equal(DleStoryModel.LastStepUnits, lastMoved);
        Assert.Contains(lastStep.Cues, cue => cue.Text.Contains($"last {lastMoved} units", StringComparison.Ordinal));
    }
}
