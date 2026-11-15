using AgenticLab.Web.Pvt;
using Xunit;

namespace AgenticLab.Web.Tests;

public sealed class CceStoryModelTests
{
    private const double Tolerance = 1e-9;
    private static readonly double[] Samples = [0, .25, .5, .75, 1];

    private static IEnumerable<CceStoryState> Timeline() =>
        CceStoryModel.Scenes.SelectMany(scene => Samples.Select(progress => CceStoryModel.StateAt(scene.Index, progress)));

    [Fact]
    public void Scenes_ExpandRecordEveryStep_AndSettleOnlyBelowTheBubblePoint()
    {
        var scenes = CceStoryModel.Scenes;
        Assert.Equal(4, CceStoryModel.StepCount);
        Assert.Equal(
            [
                CceStoryPhase.Intro, CceStoryPhase.Start,
                CceStoryPhase.Expand, CceStoryPhase.Record,
                CceStoryPhase.Expand, CceStoryPhase.Record,
                CceStoryPhase.Expand, CceStoryPhase.Settle, CceStoryPhase.Record,
                CceStoryPhase.Expand, CceStoryPhase.Settle, CceStoryPhase.Record,
                CceStoryPhase.FindBubblePoint, CceStoryPhase.Summary,
            ],
            scenes.Select(scene => scene.Phase));
        Assert.Equal(Enumerable.Range(0, scenes.Count), scenes.Select(scene => scene.Index));
        Assert.All(scenes.Where(scene => scene.Phase == CceStoryPhase.Settle), scene =>
            Assert.True(CceStoryModel.StagePressures[scene.Step] < CceStoryModel.BubblePointPsia));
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
    public void Steps_MoveOnlyOnTheAnnouncedCueOfExpandAndSettleScenes()
    {
        var steps = CceStoryModel.Steps;
        Assert.Equal(CceStoryModel.Scenes.Sum(scene => scene.Cues.Count), steps.Count);
        Assert.Equal(Enumerable.Range(0, steps.Count), steps.Select(step => step.Index));
        foreach (var scene in CceStoryModel.Scenes)
        {
            var moving = steps.Where(step => step.SceneIndex == scene.Index && step.Moves).ToArray();
            if (scene.Phase is CceStoryPhase.Expand or CceStoryPhase.Settle)
            {
                var step = Assert.Single(moving);
                Assert.Equal(1, step.CueIndex);
                Assert.Equal(1, scene.MotionCue);
                Assert.NotEqual(CceFocus.None, step.Cue.Focus);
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
        var expand = CceStoryModel.Scenes.First(scene => scene.Phase == CceStoryPhase.Expand);
        var first = CceStoryModel.FirstStepOf(expand.Index);
        Assert.Equal(0, CceStoryModel.ProgressAt(first, .7));
        Assert.Equal(.4, CceStoryModel.ProgressAt(first + 1, .4), Tolerance);
        Assert.Equal(1, CceStoryModel.ProgressAt(first + 1, 3));
        Assert.Equal(0, CceStoryModel.ProgressAt(first + 1, double.NaN));
        Assert.Equal(1, CceStoryModel.ProgressAt(first + 2, 0));
        Assert.Equal(1, CceStoryModel.ProgressAt(0, 0));
    }

    [Fact]
    public void Temperature_IsFixed_AndMaterialIsConserved()
    {
        Assert.Equal(CceStoryModel.TotalUnits, CceStoryModel.OilDots + CceStoryModel.GasDots);
        Assert.Equal(CceStoryModel.InitialGasUnits, CceStoryModel.GasDots);
        Assert.All(Timeline(), state =>
        {
            Assert.Equal(CceStoryModel.TemperatureC, state.TemperatureC);
            Assert.InRange(state.ReleasedUnits, 0, CceStoryModel.InitialGasUnits);
            Assert.Equal(CceStoryModel.InitialGasUnits, state.DissolvedUnits + state.ReleasedUnits, Tolerance);
            Assert.InRange(state.ReleasedDots, 0, CceStoryModel.GasDots);
            Assert.InRange(state.Settle, 0, 1);
        });
    }

    [Fact]
    public void Pressure_FollowsTheCceModelThroughEveryExpansion()
    {
        foreach (var scene in CceStoryModel.Scenes.Where(scene => scene.Phase == CceStoryPhase.Expand))
        {
            var before = CceStoryModel.StagePressures[scene.Step - 1];
            var after = CceStoryModel.StagePressures[scene.Step];
            Assert.Equal(before, CceStoryModel.StateAt(scene.Index, 0).PressurePsia, Tolerance);
            Assert.Equal(after, CceStoryModel.StateAt(scene.Index, 1).PressurePsia, Tolerance);
            foreach (var progress in new[] { .25, .5, .75 })
            {
                var state = CceStoryModel.StateAt(scene.Index, progress);
                Assert.InRange(state.PressurePsia, after - 1e-6, before + 1e-6);
                Assert.Equal(CceExperimentModel.RelativeVolumeAtPressure(state.PressurePsia), state.CellVolume, 1e-9);
            }
        }
    }

    [Fact]
    public void Volumes_AreConsistent_AndOilFillsTheCellAboveTheBubblePoint()
    {
        Assert.All(Timeline(), state =>
        {
            Assert.True(state.LiquidVolume <= state.CellVolume + Tolerance);
            Assert.InRange(state.GasCapVolume, 0, state.GasVolume + Tolerance);
            Assert.Equal(state.GasVolume, state.GasCapVolume + state.DispersedGasVolume, Tolerance);
            if (state.PressurePsia >= CceStoryModel.BubblePointPsia)
            {
                Assert.Equal(state.CellVolume, state.LiquidVolume, Tolerance);
                Assert.Equal(0, state.ReleasedUnits);
                Assert.Equal(0, state.GasCapVolume);
            }
            else
            {
                Assert.Equal(CceExperimentModel.LiquidRelativeVolumeAtPressure(state.PressurePsia), state.LiquidVolume, Tolerance);
            }
        });
    }

    [Fact]
    public void Timeline_NeverRaisesPressure_AndNeverShrinksTheCellOrTheFreeGas()
    {
        var states = Timeline().ToArray();
        for (var index = 1; index < states.Length; index++)
        {
            Assert.True(states[index].PressurePsia <= states[index - 1].PressurePsia + 1e-6);
            Assert.True(states[index].CellVolume >= states[index - 1].CellVolume - Tolerance);
            Assert.True(states[index].GasVolume >= states[index - 1].GasVolume - Tolerance);
            Assert.True(states[index].ReleasedUnits >= states[index - 1].ReleasedUnits - Tolerance);
            Assert.True(states[index].RecordedPoints.Count >= states[index - 1].RecordedPoints.Count);
        }
    }

    [Fact]
    public void ConsecutiveScenes_JoinWithoutJumps()
    {
        var scenes = CceStoryModel.Scenes;
        for (var index = 1; index < scenes.Count; index++)
        {
            var end = CceStoryModel.StateAt(index - 1, 1);
            var start = CceStoryModel.StateAt(index, 0);
            Assert.Equal(end.PressurePsia, start.PressurePsia, Tolerance);
            Assert.Equal(end.CellVolume, start.CellVolume, Tolerance);
            Assert.Equal(end.LiquidVolume, start.LiquidVolume, Tolerance);
            Assert.Equal(end.GasCapVolume, start.GasCapVolume, Tolerance);
            Assert.Equal(end.ReleasedDots, start.ReleasedDots);
        }
    }

    [Fact]
    public void Settling_MovesReleasedGasFromBubblesToTheCap()
    {
        foreach (var scene in CceStoryModel.Scenes.Where(scene => scene.Phase == CceStoryPhase.Settle))
        {
            var start = CceStoryModel.StateAt(scene.Index, 0);
            var end = CceStoryModel.StateAt(scene.Index, 1);
            Assert.True(start.DispersedGasVolume > 0.01);
            Assert.Equal(end.GasVolume, end.GasCapVolume, Tolerance);
            Assert.Equal(start.GasVolume, end.GasVolume, Tolerance);
        }

        var firstSettle = CceStoryModel.Scenes.First(scene => scene.Phase == CceStoryPhase.Settle);
        Assert.Equal(0, CceStoryModel.StateAt(firstSettle.Index, 0).GasCapVolume);
        Assert.All(CceStoryModel.Scenes.Where(scene => scene.Phase == CceStoryPhase.Record),
            scene => Assert.Equal(0, CceStoryModel.StateAt(scene.Index, 0).DispersedGasVolume, Tolerance));
    }

    [Fact]
    public void ReleasedGas_IsZeroDownToTheBubblePoint_AndMatchesTheDotsNamedInTheText()
    {
        Assert.Equal(0, CceStoryModel.ReleasedUnitsAt(CceStoryModel.BubblePointPsia));
        Assert.Equal(0, CceStoryModel.ReleasedUnitsAt(4000));
        Assert.Equal(13, CceStoryModel.RoundUnits(CceStoryModel.ReleasedUnitsAt(2000)));
        Assert.Equal(27, CceStoryModel.RoundUnits(CceStoryModel.ReleasedUnitsAt(1000)));

        foreach (var scene in CceStoryModel.Scenes.Where(scene => scene.Phase == CceStoryPhase.Settle))
        {
            var dots = CceStoryModel.StateAt(scene.Index, 1).ReleasedDots;
            var material = Assert.Single(scene.Cues, cue => cue.Focus == CceFocus.Material);
            Assert.Contains($"{dots} units", material.Text);
        }
    }

    [Fact]
    public void RecordedPoints_GrowOnePerRecord_AndMatchTheCceModel()
    {
        var record = CceStoryModel.Scenes.Where(scene => scene.Phase == CceStoryPhase.Record).ToArray();
        Assert.Equal(CceStoryModel.StepCount, record.Length);
        foreach (var scene in record)
            Assert.Equal(scene.Step + 1, CceStoryModel.StateAt(scene.Index, 0).RecordedPoints.Count);

        Assert.Equal(CceStoryModel.StagePressures, CceStoryModel.AllRecordedPoints.Select(point => point.PressurePsia));
        Assert.All(CceStoryModel.AllRecordedPoints, point =>
            Assert.Equal(CceExperimentModel.RelativeVolumeAtPressure(point.PressurePsia), point.RelativeVolume, Tolerance));
        Assert.Equal(1, CceStoryModel.AllRecordedPoints.Single(point => point.PressurePsia == CceStoryModel.BubblePointPsia).RelativeVolume, Tolerance);
    }

    [Fact]
    public void BendConstruction_CrossesJustBelowTheTrueBubblePoint()
    {
        Assert.Equal(17, CceStoryModel.DensePoints.Count);
        var crossing = CceStoryModel.BendCrossing;
        Assert.InRange(crossing.PressurePsia, CceStoryModel.BubblePointPsia - 100, CceStoryModel.BubblePointPsia);
        Assert.InRange(crossing.RelativeVolume, .99, 1.02);
        Assert.True(Math.Abs(CceStoryModel.AboveBendLine.SlopePsiaPerVb) > 10 * Math.Abs(CceStoryModel.BelowBendLine.SlopePsiaPerVb));
    }

    [Fact]
    public void BendReveal_BuildsUpOneLayerPerStepOfTheBubblePointScene()
    {
        var find = CceStoryModel.Scenes.Single(scene => scene.Phase == CceStoryPhase.FindBubblePoint);
        var first = CceStoryModel.FirstStepOf(find.Index);
        Assert.Equal(0, CceStoryModel.BendRevealAt(first - 1));
        Assert.Equal([1, 2, 3, 4, 4], Enumerable.Range(first, find.Cues.Count).Select(CceStoryModel.BendRevealAt));
        Assert.Equal(4, CceStoryModel.BendRevealAt(CceStoryModel.Steps.Count - 1));
    }
}
