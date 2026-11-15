using System.Diagnostics;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace AgenticLab.Web.Components.Shared;

/// <summary>
/// Base for guided Next/Back story pages. Owns the current tour step, the reader's display toggles and the one clock
/// that plays a moving step; the derived page maps the step and <see cref="MotionFraction"/> to its own model state.
/// Arriving at a moving step always plays it from the start, and reduced motion shows its end state at once.
/// </summary>
public abstract class StoryTourPage : ComponentBase, IAsyncDisposable
{
    private const int TickMilliseconds = 100;
    private CancellationTokenSource? _playback;
    private IJSObjectReference? _module;

    [Inject] private IJSRuntime JS { get; set; } = default!;
    [Inject] private ILogger<StoryTourPage> Logger { get; set; } = default!;

    /// <summary>The zero-based tour step on screen.</summary>
    protected int StepIndex { get; private set; }

    /// <summary>How far the current moving step has played, from 0 to 1. Stays 0 on static steps.</summary>
    protected double MotionFraction { get; private set; }

    /// <summary>True only while a moving step is actually playing; motion cues are drawn only then.</summary>
    protected bool Moving { get; private set; }

    /// <summary>The browser's reduced-motion preference.</summary>
    protected bool ReducedMotion { get; private set; }

    /// <summary>Whether the schematic molecule dots are drawn.</summary>
    protected bool ShowMolecules { get; set; } = true;

    /// <summary>Whether the precise science note is open.</summary>
    protected bool ShowScience { get; set; }

    /// <summary>Number of steps in the tour.</summary>
    protected abstract int StepCount { get; }

    /// <summary>Wall-clock duration of a moving step.</summary>
    protected abstract double MotionSeconds { get; }

    /// <summary>Whether the given step plays its scene's motion.</summary>
    protected abstract bool StepMoves(int stepIndex);

    /// <summary>The motion fraction the model should render: the end state under reduced motion.</summary>
    protected double EffectiveMotionFraction => ReducedMotion ? 1 : MotionFraction;

    protected bool IsFirstStep => StepIndex == 0;
    protected bool IsLastStep => StepIndex == StepCount - 1;

    /// <inheritdoc />
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender)
            return;
        try
        {
            _module = await JS.InvokeAsync<IJSObjectReference>("import", "./js/story-tour.js");
            ReducedMotion = await _module.InvokeAsync<bool>("prefersReducedMotion");
        }
        catch (JSException exception)
        {
            Logger.LogWarning(exception, "Could not read the reduced-motion preference for a guided story");
        }
        if (ReducedMotion)
        {
            StopTimer();
            Moving = false;
            StateHasChanged();
        }
    }

    protected void Next() => GoToStep(IsLastStep ? 0 : StepIndex + 1);
    protected void Back() => GoToStep(Math.Max(0, StepIndex - 1));
    protected void ToggleMolecules() => ShowMolecules = !ShowMolecules;
    protected void ToggleScience() => ShowScience = !ShowScience;

    /// <summary>Shows a step; a moving step starts playing from its beginning.</summary>
    protected void GoToStep(int index)
    {
        StopTimer();
        StepIndex = Math.Clamp(index, 0, StepCount - 1);
        MotionFraction = 0;
        Moving = false;
        if (!StepMoves(StepIndex) || ReducedMotion)
            return;
        Moving = true;
        _playback = new CancellationTokenSource();
        _ = RunAsync(_playback.Token);
    }

    private void StopTimer()
    {
        _playback?.Cancel();
        _playback?.Dispose();
        _playback = null;
    }

    private async Task RunAsync(CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(TickMilliseconds));
        var clock = Stopwatch.StartNew();
        try
        {
            while (await timer.WaitForNextTickAsync(token))
            {
                // Wall-clock based, so the pace does not depend on the tick rate or render latency.
                var fraction = clock.Elapsed.TotalSeconds / MotionSeconds;
                await InvokeAsync(() =>
                {
                    if (token.IsCancellationRequested)
                        return;
                    MotionFraction = Math.Min(1, fraction);
                    Moving = fraction < 1;
                    StateHasChanged();
                });
                if (fraction >= 1)
                    return;
            }
        }
        catch (OperationCanceledException)
        {
            // Navigated or disposed.
        }
        catch (ObjectDisposedException)
        {
            // The circuit closed while moving.
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        Moving = false;
        StopTimer();
        GC.SuppressFinalize(this);
        if (_module is null)
            return;
        try
        {
            await _module.DisposeAsync();
        }
        catch (JSDisconnectedException)
        {
            // The browser has already disconnected.
        }
    }
}
