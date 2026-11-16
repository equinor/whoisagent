using AgenticLab.Web.Pvt;
using Xunit;

namespace AgenticLab.Web.Tests;

public sealed class PvtExperimentsTests
{
    [Fact]
    public void Collection_HasFourDistinctSequencesAlongsideTheExistingCce()
    {
        Assert.Equal(["cvd", "dle", "separator", "swelling"], PvtExperiments.All.Select(e => e.Id));
        Assert.Null(PvtExperiments.Find("unknown"));
        Assert.All(PvtExperiments.All, experiment =>
        {
            Assert.Same(experiment, PvtExperiments.Find(experiment.Id));
            Assert.True(experiment.Steps.Count > 1);
            Assert.Equal(PvtOperation.Initial, experiment.Steps[0].Operation);
            Assert.True(experiment.Steps[0].IsMeasurement);
            Assert.True(experiment.Steps[^1].IsMeasurement);
            Assert.StartsWith("https://wiki.whitson.com/", experiment.SourceUrl);
        });
    }

    [Fact]
    public void AllStates_HaveBoundedVolumesAndPlotCoordinates()
    {
        foreach (var experiment in PvtExperiments.All)
        {
            foreach (var state in experiment.Steps)
            {
                Assert.InRange(state.CellVolume, .1, 2);
                Assert.InRange(state.LiquidVolume, 0, state.CellVolume);
                Assert.InRange(state.GasVolume, 0, state.CellVolume);
                Assert.InRange(state.PressurePsia, 14.7, 6000);
                Assert.InRange(state.TemperatureC, 15, 110);
                Assert.InRange(state.MolesRemaining, 0, 150);
                Assert.InRange(state.PlotX, 0, experiment.XMaximum);
                Assert.InRange(state.PlotY, 0, experiment.YMaximum);
                Assert.False(string.IsNullOrWhiteSpace(state.Explanation));
            }
        }
    }

    [Fact]
    public void Transfers_ChangeTheLedgerOnlyWhenMaterialEntersOrLeaves()
    {
        foreach (var experiment in PvtExperiments.All)
        {
            for (var index = 1; index < experiment.Steps.Count; index++)
            {
                var previous = experiment.Steps[index - 1];
                var current = experiment.Steps[index];
                if (current.Operation == PvtOperation.Withdraw)
                {
                    Assert.True(current.MolesRemoved > previous.MolesRemoved);
                    Assert.Equal(previous.MolesAdded, current.MolesAdded);
                    Assert.Equal(previous.PressurePsia, current.PressurePsia);
                    Assert.Equal(previous.TemperatureC, current.TemperatureC);
                    Assert.True(current.CellVolume < previous.CellVolume);
                }
                else if (current.Operation == PvtOperation.Inject)
                {
                    Assert.True(current.MolesAdded > previous.MolesAdded);
                    Assert.Equal(previous.MolesRemoved, current.MolesRemoved);
                }
                else
                {
                    Assert.Equal(previous.MolesAdded, current.MolesAdded);
                    Assert.Equal(previous.MolesRemoved, current.MolesRemoved);
                }
            }
        }
    }

    [Fact]
    public void Cvd_ExpandsThenWithdrawsToTheReferenceVolumeWithoutRemovingAllGas()
    {
        var experiment = PvtExperiments.Find("cvd")!;
        Assert.All(experiment.Steps, step => Assert.Equal(90, step.TemperatureC));
        for (var index = 1; index < experiment.Steps.Count; index += 2)
        {
            var expanded = experiment.Steps[index];
            var withdrawn = experiment.Steps[index + 1];
            Assert.Equal(PvtOperation.Expand, expanded.Operation);
            Assert.False(expanded.IsMeasurement);
            Assert.True(expanded.CellVolume > 1);
            Assert.Equal(PvtOperation.Withdraw, withdrawn.Operation);
            Assert.True(withdrawn.IsMeasurement);
            Assert.Equal(1, withdrawn.CellVolume);
            Assert.True(withdrawn.GasVolume > 0);
            Assert.Equal(expanded.LiquidVolume, withdrawn.LiquidVolume);
            Assert.Equal(withdrawn.LiquidVolume * 100, withdrawn.PlotY);
            Assert.Equal(withdrawn.PressurePsia, withdrawn.PlotX);
        }
        var dropout = experiment.Measurements.Select(m => m.PlotY).ToArray();
        Assert.Equal(0, dropout[0]);
        Assert.True(dropout.Max() > dropout[^1]);
    }

    [Theory]
    [InlineData("dle")]
    [InlineData("separator")]
    public void FullGasRemoval_LeavesOnlyLiquidAndRecordsItsRelativeVolume(string id)
    {
        var experiment = PvtExperiments.Find(id)!;
        var volumes = experiment.Measurements.Select(m => m.LiquidVolume).ToArray();
        for (var index = 1; index < experiment.Steps.Count; index += 2)
        {
            Assert.Equal(PvtOperation.Expand, experiment.Steps[index].Operation);
            var withdrawn = experiment.Steps[index + 1];
            Assert.Equal(PvtOperation.Withdraw, withdrawn.Operation);
            Assert.True(withdrawn.IsMeasurement);
            Assert.Equal(0, withdrawn.GasVolume);
            Assert.Equal(withdrawn.LiquidVolume, withdrawn.CellVolume);
            Assert.Equal(withdrawn.LiquidVolume, withdrawn.PlotY);
        }
        for (var index = 1; index < volumes.Length; index++)
            Assert.True(volumes[index] < volumes[index - 1]);
    }

    [Fact]
    public void Dle_HoldsTemperatureButSeparatorChangesItAndReachesStockTank()
    {
        var dle = PvtExperiments.Find("dle")!;
        Assert.All(dle.Steps, step => Assert.Equal(90, step.TemperatureC));

        var separator = PvtExperiments.Find("separator")!;
        Assert.Equal("MSST", separator.ShortName);
        Assert.Equal("Multi-stage separator test", separator.Name);
        Assert.Equal(4, separator.Measurements.Select(m => m.TemperatureC).Distinct().Count());
        Assert.Equal(14.7, separator.Steps[^1].PressurePsia);
        Assert.Equal(15.6, separator.Steps[^1].TemperatureC);
        Assert.Equal("Stock-tank oil", separator.Steps[^1].Phase);
        Assert.Equal([0d, 1d, 2d, 3d], separator.Measurements.Select(m => m.PlotX));
    }

    [Fact]
    public void Swelling_AddsGasThenCompressesThenMeasuresWithoutWithdrawingMaterial()
    {
        var experiment = PvtExperiments.Find("swelling")!;
        Assert.All(experiment.Steps, step =>
        {
            Assert.Equal(0, step.MolesRemoved);
            Assert.Equal(90, step.TemperatureC);
        });
        for (var index = 1; index < experiment.Steps.Count; index += 3)
        {
            var added = experiment.Steps[index];
            var compressed = experiment.Steps[index + 1];
            var measured = experiment.Steps[index + 2];
            Assert.Equal(PvtOperation.Inject, added.Operation);
            Assert.Equal(PvtOperation.Compress, compressed.Operation);
            Assert.Equal(PvtOperation.Measure, measured.Operation);
            Assert.False(added.IsMeasurement);
            Assert.False(compressed.IsMeasurement);
            Assert.True(measured.IsMeasurement);
            Assert.True(compressed.PressurePsia > measured.PressurePsia);
            Assert.Equal(added.MolesAdded, measured.MolesAdded);
            Assert.Equal(measured.MolesAdded, measured.PlotX);
            Assert.Equal(measured.PressurePsia, measured.PlotY);
        }
        Assert.Equal(150, experiment.Steps[^1].MolesRemaining);
    }

    [Theory]
    [InlineData("cvd", .15)]
    [InlineData("separator", .15)]
    public void Withdrawals_RemoveMolesInProportionToPressureTimesGasVolumeOverTemperature(string id, double tolerance)
    {
        // Real-gas law: Δn = P·ΔV / (Z·R·T). Z varies modestly between stages, so the ratio below must
        // stay nearly constant within one experiment; a large spread means the ledger breaks the gas law.
        var experiment = PvtExperiments.Find(id)!;
        var ratios = new List<double>();
        for (var index = 1; index < experiment.Steps.Count; index++)
        {
            var previous = experiment.Steps[index - 1];
            var current = experiment.Steps[index];
            if (current.Operation != PvtOperation.Withdraw)
                continue;

            var removedMoles = current.MolesRemoved - previous.MolesRemoved;
            var removedGasVolume = previous.CellVolume - current.CellVolume;
            var kelvin = current.TemperatureC + 273.15;
            ratios.Add(removedMoles / (current.PressurePsia * removedGasVolume / kelvin));
        }

        Assert.True(ratios.Count >= 3);
        Assert.InRange(ratios.Max() / ratios.Min(), 1, 1 + tolerance);
    }

    [Fact]
    public void Swelling_InjectedGasVolumeScalesWithMolesAddedOverPressure()
    {
        var experiment = PvtExperiments.Find("swelling")!;
        for (var index = 1; index < experiment.Steps.Count; index += 3)
        {
            var before = experiment.Steps[index - 1];
            var injected = experiment.Steps[index];
            var expected = (injected.MolesAdded - before.MolesAdded) /
                (PvtExperiments.InjectionGasMolesPerPsiVref * injected.PressurePsia);

            Assert.Equal(before.PressurePsia, injected.PressurePsia);
            Assert.Equal(before.CellVolume, injected.LiquidVolume, 12);
            Assert.Equal(expected, injected.GasVolume, 9);
        }
    }

    [Fact]
    public void Cvd_RemainingMolesMatchTheGasLawCalibratedAtTheDewPoint()
    {
        // 100 mol fills Vref at the dew point; remaining gas moles ≈ 100·(P/Pd)·Vgas·(Zd/Z).
        // Condensate adds a few moles. Allow a broad band for the assumed Z trend.
        var experiment = PvtExperiments.Find("cvd")!;
        var dewPoint = experiment.Steps[0].PressurePsia;
        foreach (var step in experiment.Measurements.Skip(1))
        {
            var idealGasMoles = 100 * step.PressurePsia / dewPoint * step.GasVolume;
            Assert.InRange(step.MolesRemaining / idealGasMoles, .95, 1.4);
        }
    }
}
