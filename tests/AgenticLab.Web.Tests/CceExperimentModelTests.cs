using AgenticLab.Web.Pvt;
using Xunit;

namespace AgenticLab.Web.Tests;

public sealed class CceExperimentModelTests
{
    [Fact]
    public void PressureAtRelativeVolume_ExposesTheBubblePoint()
    {
        Assert.Equal(5000, CceExperimentModel.PressureAtRelativeVolume(CceExperimentModel.MinimumRelativeVolume), 6);
        Assert.Equal(CceExperimentModel.BubblePointPsi, CceExperimentModel.PressureAtRelativeVolume(1), 6);
        Assert.Equal(1000, CceExperimentModel.PressureAtRelativeVolume(CceExperimentModel.MaximumRelativeVolume), 6);
    }

    [Fact]
    public void PressureAtRelativeVolume_DecreasesAsTheCellExpands()
    {
        var previousPressure = CceExperimentModel.PressureAtRelativeVolume(CceExperimentModel.MinimumRelativeVolume);

        for (var volume = CceExperimentModel.MinimumRelativeVolume + 0.005;
             volume <= CceExperimentModel.MaximumRelativeVolume;
             volume += 0.005)
        {
            var pressure = CceExperimentModel.PressureAtRelativeVolume(volume);
            Assert.True(pressure < previousPressure);
            previousPressure = pressure;
        }
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(0.5)]
    [InlineData(0.97)]
    [InlineData(2.5)]
    public void PressureAtRelativeVolume_RejectsValuesOutsideTheIllustrativeRange(double volume) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => CceExperimentModel.PressureAtRelativeVolume(volume));

    [Theory]
    [InlineData(5000)]
    [InlineData(4100)]
    [InlineData(3000)]
    [InlineData(2350)]
    [InlineData(1000)]
    public void RelativeVolumeAtPressure_InvertsPressureAtRelativeVolume(double pressure)
    {
        var volume = Math.Clamp(
            CceExperimentModel.RelativeVolumeAtPressure(pressure),
            CceExperimentModel.MinimumRelativeVolume,
            CceExperimentModel.MaximumRelativeVolume);

        Assert.Equal(pressure, CceExperimentModel.PressureAtRelativeVolume(volume), 6);
    }

    [Fact]
    public void Curve_IsContinuousAndStiffensSharplyAtTheBubblePoint()
    {
        const double delta = 1;
        var bubble = CceExperimentModel.BubblePointPsi;
        var above = CceExperimentModel.RelativeVolumeAtPressure(bubble + delta);
        var atBubble = CceExperimentModel.RelativeVolumeAtPressure(bubble);
        var below = CceExperimentModel.RelativeVolumeAtPressure(bubble - delta);

        Assert.Equal(1, atBubble, 12);
        var singlePhaseSlope = (atBubble - above) / delta;
        var twoPhaseSlope = (below - atBubble) / delta;

        // Undersaturated oil compressibility ~1e-5 1/psi; free gas makes the system several times softer.
        Assert.InRange(singlePhaseSlope, 0.5e-5, 2.5e-5);
        Assert.True(twoPhaseSlope > 5 * singlePhaseSlope);
    }

    [Fact]
    public void LiquidVolume_FillsTheCellAbovePbAndShrinksBelowIt()
    {
        Assert.Equal(1, CceExperimentModel.LiquidRelativeVolumeAtPressure(CceExperimentModel.BubblePointPsi), 12);
        Assert.Equal(
            CceExperimentModel.RelativeVolumeAtPressure(4000),
            CceExperimentModel.LiquidRelativeVolumeAtPressure(4000),
            12);

        var previousLiquid = 1.0;
        for (var pressure = CceExperimentModel.BubblePointPsi - 50;
             pressure >= CceExperimentModel.MinimumPressurePsi;
             pressure -= 50)
        {
            var total = CceExperimentModel.RelativeVolumeAtPressure(pressure);
            var liquid = CceExperimentModel.LiquidRelativeVolumeAtPressure(pressure);
            Assert.True(liquid < previousLiquid);
            Assert.True(liquid > 0 && liquid < total);
            previousLiquid = liquid;
        }
    }
}
