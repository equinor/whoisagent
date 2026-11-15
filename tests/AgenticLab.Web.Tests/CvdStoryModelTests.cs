using AgenticLab.Web.Pvt;
using Xunit;

namespace AgenticLab.Web.Tests;

public sealed class CvdStoryModelTests
{
    private const double Tolerance = 1e-9;
    private static readonly double[] Samples = [0, .25, .5, .75, 1];
    private static readonly PvtExperiment Cvd = PvtExperiments.Find("cvd")!;

    [Fact]
    public void Scenes_RepeatExpandWithdrawRecordForEveryStage()
    {
        var scenes = CvdStoryModel.Scenes;
        Assert.Equal(4, CvdStoryModel.StageCount);
        Assert.Equal(3 + 3 * CvdStoryModel.StageCount, scenes.Count);
        Assert.Equal(CvdStoryPhase.Intro, scenes[0].Phase);
        Assert.Equal(CvdStoryPhase.Start, scenes[1].Phase);
        Assert.Equal(CvdStoryPhase.Summary, scenes[^1].Phase);
        for (var stage = 1; stage <= CvdStoryModel.StageCount; stage++)
        {
            var first = 2 + (stage - 1) * 3;
            Assert.Equal(
                [CvdStoryPhase.Expand, CvdStoryPhase.Withdraw, CvdStoryPhase.Record],
                scenes.Skip(first).Take(3).Select(s => s.Phase));
            Assert.All(scenes.Skip(first).Take(3), s => Assert.Equal(stage, s.Stage));
        }

        Assert.Equal(Enumerable.Range(0, scenes.Count), scenes.Select(s => s.Index));
        Assert.All(scenes, scene =>
        {
            Assert.NotEmpty(scene.Cues);
            Assert.False(string.IsNullOrWhiteSpace(scene.Narration));
            Assert.False(string.IsNullOrWhiteSpace(scene.ScienceNote));
            Assert.True(scene.Cues.Count(c => c.IsKeyIdea) <= 1);
            if (scene.Callout is not null)
            {
                Assert.True(scene.Cues[^1].IsKeyIdea);
            }
        });
    }

    [Fact]
    public void Tour_HasOneStepPerLineAndHighlightsSomethingEveryTime()
    {
        var steps = CvdStoryModel.Steps;
        Assert.Equal(CvdStoryModel.Scenes.Sum(s => s.Cues.Count), steps.Count);
        Assert.Equal(Enumerable.Range(0, steps.Count), steps.Select(s => s.Index));
        Assert.All(steps, step =>
        {
            Assert.NotEqual(CvdFocus.None, step.Cue.Focus);
            Assert.False(string.IsNullOrWhiteSpace(step.Cue.Text));
            Assert.Same(step.Scene.Cues[step.CueIndex], step.Cue);
        });

        foreach (var scene in CvdStoryModel.Scenes)
        {
            var first = CvdStoryModel.FirstStepOf(scene.Index);
            Assert.Equal(scene.Index, steps[first].SceneIndex);
            Assert.Equal(0, steps[first].CueIndex);
        }
    }

    [Fact]
    public void Tour_MovesOnlyOnOneStepOfEachExpandAndWithdrawScene()
    {
        foreach (var scene in CvdStoryModel.Scenes)
        {
            var moving = CvdStoryModel.Steps.Where(s => s.SceneIndex == scene.Index && s.Moves).ToArray();
            if (scene.Phase is CvdStoryPhase.Expand or CvdStoryPhase.Withdraw)
            {
                var step = Assert.Single(moving);
                Assert.Equal(1, step.CueIndex);
                Assert.Equal(scene.MotionCue, step.CueIndex);
            }
            else
            {
                Assert.Empty(moving);
                Assert.Null(scene.MotionCue);
            }
        }
    }

    [Fact]
    public void ProgressAt_HoldsStartBeforeTheMotionFollowsItAndHoldsEndAfter()
    {
        foreach (var step in CvdStoryModel.Steps)
        {
            var motion = step.Scene.MotionCue;
            if (step.Moves)
            {
                foreach (var fraction in Samples)
                {
                    Assert.Equal(fraction, CvdStoryModel.ProgressAt(step.Index, fraction));
                }

                Assert.Equal(0, CvdStoryModel.ProgressAt(step.Index, double.NaN));
                Assert.Equal(0, CvdStoryModel.ProgressAt(step.Index, -1));
                Assert.Equal(1, CvdStoryModel.ProgressAt(step.Index, 4));
            }
            else
            {
                var expected = motion is { } m && step.CueIndex < m ? 0 : 1;
                Assert.Equal(expected, CvdStoryModel.ProgressAt(step.Index, 0));
                Assert.Equal(expected, CvdStoryModel.ProgressAt(step.Index, .5));
            }
        }
    }

    [Fact]
    public void Tour_ProgressNeverJumpsBackwardsWithinAScene()
    {
        // Walking the tour with each moving step played to its end must show a monotonic scene progress.
        foreach (var scene in CvdStoryModel.Scenes)
        {
            var last = 0d;
            foreach (var step in CvdStoryModel.Steps.Where(s => s.SceneIndex == scene.Index))
            {
                var start = CvdStoryModel.ProgressAt(step.Index, 0);
                var end = CvdStoryModel.ProgressAt(step.Index, 1);
                Assert.True(start >= last);
                Assert.True(end >= start);
                last = end;
            }
        }
    }

    [Fact]
    public void TemperatureNeverChanges()
    {
        foreach (var (scene, progress) in AllSamples())
        {
            Assert.Equal(90, CvdStoryModel.StateAt(scene, progress).TemperatureC);
        }
    }

    [Fact]
    public void Expansion_IsClosedAndLowersPressureAsVolumeGrows()
    {
        foreach (var scene in ScenesOf(CvdStoryPhase.Expand))
        {
            var states = Samples.Select(p => CvdStoryModel.StateAt(scene.Index, p)).ToArray();
            Assert.All(states, s => Assert.False(s.ValveOpen));
            Assert.All(states, s => Assert.Equal(states[0].MolesInCell, s.MolesInCell));
            Assert.All(states, s => Assert.Equal(CvdStoryModel.InitialDots - CollectedDots(states[0]), s.Dots.InCell));
            Assert.All(states, s => Assert.Equal(
                states[0].Dots.LiquidHeavy + states[0].Dots.GasHeavy, s.Dots.LiquidHeavy + s.Dots.GasHeavy));
            for (var i = 1; i < states.Length; i++)
            {
                Assert.True(states[i].CellVolume > states[i - 1].CellVolume);
                Assert.True(states[i].PressurePsia < states[i - 1].PressurePsia);
                Assert.InRange(states[i].LiquidVolume, 0, states[i].CellVolume);
            }

            var expanded = Cvd.Steps[2 * scene.Stage - 1];
            Assert.Equal(expanded.PressurePsia, states[^1].PressurePsia);
            Assert.Equal(expanded.CellVolume, states[^1].CellVolume, Tolerance);
            Assert.Equal(expanded.LiquidVolume, states[^1].LiquidVolume, Tolerance);
        }
    }

    [Fact]
    public void Withdrawal_HoldsPressureAndLiquidAndConservesMaterial()
    {
        foreach (var scene in ScenesOf(CvdStoryPhase.Withdraw))
        {
            var states = Samples.Select(p => CvdStoryModel.StateAt(scene.Index, p)).ToArray();
            var withdrawn = Cvd.Steps[2 * scene.Stage];
            for (var i = 0; i < states.Length; i++)
            {
                var state = states[i];
                Assert.Equal(withdrawn.PressurePsia, state.PressurePsia);
                Assert.Equal(withdrawn.LiquidVolume, state.LiquidVolume);
                Assert.Equal(states[0].Dots.LiquidHeavy, state.Dots.LiquidHeavy);
                Assert.Equal(CvdStoryModel.InitialMoles, state.MolesInCell + state.MolesCollected, Tolerance);
                Assert.Equal(Samples[i] < 1, state.ValveOpen);
                if (i > 0)
                {
                    Assert.True(state.MolesInCell < states[i - 1].MolesInCell);
                    Assert.True(state.CellVolume < states[i - 1].CellVolume);
                    Assert.True(state.Dots.InCell <= states[i - 1].Dots.InCell);
                }
            }

            Assert.Equal(1, states[^1].CellVolume, Tolerance);
            Assert.Equal(withdrawn.MolesRemaining, states[^1].MolesInCell, Tolerance);
        }
    }

    [Fact]
    public void ConsecutiveScenes_JoinWithoutJumps()
    {
        for (var index = 0; index + 1 < CvdStoryModel.Scenes.Count; index++)
        {
            var end = CvdStoryModel.StateAt(index, 1);
            var next = CvdStoryModel.StateAt(index + 1, 0);
            Assert.Equal(end.PressurePsia, next.PressurePsia, Tolerance);
            Assert.Equal(end.CellVolume, next.CellVolume, Tolerance);
            Assert.Equal(end.LiquidVolume, next.LiquidVolume, Tolerance);
            Assert.Equal(end.MolesInCell, next.MolesInCell, Tolerance);
            Assert.Equal(end.Dots, next.Dots);
        }
    }

    [Fact]
    public void DotLedger_NeverCreatesOrLosesMolecules()
    {
        foreach (var (scene, progress) in AllSamples())
        {
            var state = CvdStoryModel.StateAt(scene, progress);
            var dots = state.Dots;
            Assert.True(dots.LiquidHeavy >= 0 && dots.GasHeavy >= 0 && dots.GasLight >= 0);
            Assert.True(dots.CollectedHeavy >= 0 && dots.CollectedLight >= 0);
            Assert.Equal(CvdStoryModel.InitialDots, dots.InCell + CollectedDots(state));
        }
    }

    [Fact]
    public void Dots_MatchTheMaterialUnitsAtEveryStageEnd()
    {
        // "16 units went to the flask" must show exactly 16 dots in the flask.
        foreach (var scene in CvdStoryModel.Scenes)
        {
            foreach (var progress in new[] { 0d, 1d })
            {
                var state = CvdStoryModel.StateAt(scene.Index, progress);
                Assert.Equal((int)Math.Round(state.MolesInCell), state.Dots.InCell);
                Assert.Equal((int)Math.Round(state.MolesCollected), CollectedDots(state));
            }
        }

        foreach (var scene in ScenesOf(CvdStoryPhase.Withdraw))
        {
            var removed = Cvd.Steps[2 * scene.Stage].MolesRemoved;
            Assert.Equal((int)Math.Round(removed), CollectedDots(CvdStoryModel.StateAt(scene.Index, 1)));
        }
    }

    [Fact]
    public void FirstWithdrawal_NarratesTheUnitsTakenOut()
    {
        var withdraw = ScenesOf(CvdStoryPhase.Withdraw).First();
        var taken = (int)Math.Round(Cvd.Steps[2].MolesRemoved - Cvd.Steps[1].MolesRemoved);
        Assert.Contains($"{taken} units", withdraw.Narration);
        Assert.Equal(taken, CollectedDots(CvdStoryModel.StateAt(withdraw.Index, 1)));
    }

    [Fact]
    public void Graph_GainsAPointOnlyWhenAStageIsRecorded()
    {
        var previous = 0;
        foreach (var scene in CvdStoryModel.Scenes)
        {
            var count = CvdStoryModel.StateAt(scene.Index, 0).RecordedPoints.Count;
            Assert.Equal(count, CvdStoryModel.StateAt(scene.Index, 1).RecordedPoints.Count);
            if (scene.Phase is CvdStoryPhase.Record or CvdStoryPhase.Start)
            {
                Assert.Equal(previous + 1, count);
            }
            else
            {
                Assert.Equal(previous, count);
            }

            previous = count;
        }

        var final = CvdStoryModel.StateAt(CvdStoryModel.Scenes.Count - 1, 1).RecordedPoints;
        Assert.Equal(
            Cvd.Measurements.Select(m => (m.PressurePsia, m.LiquidVolume * 100)),
            final.Select(p => (p.PressurePsia, p.DropoutPercent)));
    }

    [Fact]
    public void RecordScenes_NarrateTheMeasuredDropout()
    {
        foreach (var scene in ScenesOf(CvdStoryPhase.Record))
        {
            var dropout = Cvd.Steps[2 * scene.Stage].LiquidVolume * 100;
            Assert.Contains(scene.Cues, cue => cue.Text.Contains($"{dropout:0}%"));
            Assert.Equal(dropout, CvdStoryModel.StateAt(scene.Index, .5).DropoutPercent, Tolerance);
        }
    }

    [Fact]
    public void ReVaporizationIsNarratedWhereTheCurvePassesItsPeak()
    {
        var expansions = ScenesOf(CvdStoryPhase.Expand).ToArray();
        Assert.Contains("liquid appear", expansions[0].Callout!);
        Assert.Contains("retrograde condensation", expansions[0].Callout!);
        Assert.Null(expansions[1].Callout);
        Assert.Contains("re-vaporization", expansions[2].Callout!);
        Assert.Contains("shrank again", expansions[3].Narration);
        Assert.Null(expansions[3].Callout);
    }

    [Fact]
    public void StateAt_ClampsInvalidInput()
    {
        var expand = ScenesOf(CvdStoryPhase.Expand).First().Index;
        AssertSameState(CvdStoryModel.StateAt(expand, 0), CvdStoryModel.StateAt(expand, -2));
        AssertSameState(CvdStoryModel.StateAt(expand, 0), CvdStoryModel.StateAt(expand, double.NaN));
        AssertSameState(CvdStoryModel.StateAt(expand, 1), CvdStoryModel.StateAt(expand, 7));
        Assert.Equal(CvdStoryPhase.Intro, CvdStoryModel.StateAt(-5, 0).Scene.Phase);
        Assert.Equal(CvdStoryPhase.Summary, CvdStoryModel.StateAt(999, 0).Scene.Phase);
    }

    private static void AssertSameState(CvdStoryState expected, CvdStoryState actual)
    {
        Assert.Equal(expected.Progress, actual.Progress);
        Assert.Equal(expected.PressurePsia, actual.PressurePsia);
        Assert.Equal(expected.CellVolume, actual.CellVolume);
        Assert.Equal(expected.LiquidVolume, actual.LiquidVolume);
        Assert.Equal(expected.MolesInCell, actual.MolesInCell);
        Assert.Equal(expected.ValveOpen, actual.ValveOpen);
        Assert.Equal(expected.Dots, actual.Dots);
        Assert.Equal(expected.RecordedPoints, actual.RecordedPoints);
    }

    private static int CollectedDots(CvdStoryState state) => state.Dots.CollectedHeavy + state.Dots.CollectedLight;

    private static IEnumerable<CvdStoryScene> ScenesOf(CvdStoryPhase phase) =>
        CvdStoryModel.Scenes.Where(s => s.Phase == phase);

    private static IEnumerable<(int Scene, double Progress)> AllSamples() =>
        CvdStoryModel.Scenes.SelectMany(s => Samples.Select(p => (s.Index, p)));
}
