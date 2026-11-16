# PVT experiment collection

The Web-only collection opens at `/pvt` (CVD) and links five teaching experiments:

| Experiment | URL | Procedure shown |
| --- | --- | --- |
| Constant composition expansion (CCE) | `/cce-demo` | Expand a closed oil sample at fixed temperature; track pressure through the bubble point. |
| Guided CCE story | `/pvt/cce/story` | Click-through Next/Back beginner tour of a CCE, from oil with dissolved gas to the bubble point read from the graph (see [Guided CCE story](#guided-cce-story)). |
| Constant volume depletion (CVD) | `/pvt/cvd` | Expand a gas-condensate sample, then withdraw enough gas at constant pressure to restore the reference cell volume. |
| Guided CVD story | `/pvt/cvd/story` | Click-through Next/Back beginner tour of the CVD sequence, with highlights (see [Guided CVD story](#guided-cvd-story)). |
| Differential liberation (DLE) | `/pvt/dle` | Reduce pressure at fixed temperature and remove all free gas at each stage. |
| Guided DLE story | `/pvt/dle/story` | Click-through Next/Back beginner tour of a DLE, from gas-saturated black oil to residual oil and Bod (see [Guided DLE story](#guided-dle-story)). |
| Multi-stage separator test (MSST) | `/pvt/separator` | Change pressure and temperature between stages, separating all free gas before carrying the liquid forward. |
| Guided MSST story | `/pvt/separator/story` | Click-through Next/Back beginner tour of a separator test, from reservoir oil through two separators to stock-tank oil and Bo (see [Guided MSST story](#guided-msst-story)). |
| Swelling | `/pvt/swelling` | Add injection gas, pressurize and mix, then perform a closed-cell CCE to locate the new mixture's saturation pressure. |
| Guided swelling story | `/pvt/swelling/story` | Click-through Next/Back beginner tour of a swelling test, from the original oil through three gas portions to the rising bubble point and swelling factor (see [Guided swelling story](#guided-swelling-story)). |

This is the selected five-experiment collection, not every experiment in the Whitson wiki; slim-tube
and additional QC procedures are not included.

## Controls and observations

CCE has a pressure slider (see below). The other four demos use **Next step** (named
for the next operation), **Previous step**, and **Reset experiment**. The gas inlet/outlet, piston,
pressure, temperature and relative volumes update together. Manual stepping is intentional:
there is no autoplay, and reduced motion disables transitions without disabling the controls.

The graph previews the complete synthetic series as a dashed line. Solid points and the observations
table include only completed measurement steps. During expansion, injection or compression, the
last completed measurement remains highlighted; an intermediate state is not a new measurement.
Going backwards removes later observations from the replay; reset returns to the initial state.
Changing experiment or reloading starts at the initial state. URLs can be bookmarked; unknown
experiment identifiers show an explicit not-found notice.

All four stepwise demos also offer an original transparent 3D cell. The piston, liquid and gas
regions follow the selected synthetic state. A dashed ring marks Vref; the pipe and arrow appear
only during gas injection or withdrawal and point in the transfer direction. The cell is a common
conceptual view, not a reconstruction of actual separator equipment. Rotation buttons and mouse
drag change the view, not the experiment. With no WebGL or local Three.js assets, an explanatory
notice and the existing 2D schematic remain available.

The mole ledger uses an initial charge of 100 illustrative mole units. CVD, DLE and MSST remove
material only on withdrawal steps. Swelling adds gas without withdrawing sample. Volumes are relative
to the experiment's original cell volume, **Vref**, not stock-tank or standard-condition gas volumes.
For swelling, added gas is reported relative to the original oil moles, not as the gas mole fraction
of the final mixture.

## Guided CVD story

`/pvt/cvd/story` is a narrated introduction for people new to the field. It is written so a
10-year-old can follow it without changing the science. The CVD workbench links to it. The story
has 15 scenes:

1. Rock to lab.
2. Start at the dew point.
3. Four stages, each with three scenes: **Expand** (valve closed), **Withdraw** (valve open,
   pressure held) and **Record** (dropout written on the graph).
4. Summary.

Every scene is split into short lines, with an optional closing **key idea** and an optional precise
**Science note**. A rock-pore analogy strip appears in the intro and the summary only, to show liquid
that forms in the reservoir and stays behind.

**Guided tour.** The story is a click-through tour, not a video:

- **Next** and **Back** move one line at a time. The step counter and progress bar show where you are.
- Each step draws a dashed orange highlight around the one part being discussed: the rock, sample,
  cell, gauge, thermometer, Vd line, valve, piston, liquid, material count, flask, ruler or graph.
  A "Look at …" chip names that part.
- Large chapter buttons (Rock to lab, Start, Stage 1–4, Summary) and the sub-step buttons
  (1. More room, 2. Let gas out, 3. Measure) jump straight to a chapter or sub-step.
- Motion plays only on the one step in each Expand and Withdraw scene that announces it. That step
  runs for 6 s. Earlier steps show the start state and later steps show the end state, so the line
  explaining a change always comes before the change. **Replay the movement** repeats it.
- With `prefers-reduced-motion`, a moving step shows its end state at once, and the highlight
  animation and decorative flows are disabled.

**One dot is one unit.** The cell and flask draw 100 dots for the 100 units of material, so
"16 units went to the flask" shows exactly 16 flask dots. Liquid dots sit in centred rows, and gas
dots are spread evenly with a low-discrepancy sequence. This keeps both sides of the cell
symmetric instead of piling up on one side.

**What the story shows exactly.** `Pvt/CvdStoryModel.cs` is a pure scene/progress → state
function. It reads its stage endpoints from the same `PvtExperiments` CVD sequence as the
workbench, so the two pages cannot disagree. The following match that sequence exactly:

- the constant 90 °C temperature;
- the stage pressures, expanded volumes and liquid volumes;
- the return to Vd;
- the mole ledger (cell plus flask always equals 100);
- the recorded dropout points.

Within a scene:

- **Expansion** is closed. Material is constant, and pressure falls monotonically along a smooth
  P ∝ V^-γ path fitted to both endpoints.
- **Withdrawal** holds pressure, temperature and liquid volume fixed. Removed moles are linear in
  the displaced gas volume, which is exact while the equilibrium gas density is constant.
- **Recording** adds a graph point only in a Record scene. The live marker during Expand and
  Withdraw is labelled "not written yet".

**Approximations (labelled on the page):**

- The fluid and numbers are illustrative.
- A real test uses more stages and takes days; equilibration is not animated.
- The expansion pressure path and the liquid volume between endpoints are interpolations, not
  flash calculations. Stages 3–4 show re-vaporization because the synthetic curve peaks at
  2,400 psia; the peak pressure is fluid-specific.
- Molecule dots are a conserved but schematic ledger: one dot per unit of material (100 in total),
  30 heavy dots, and gas leaving at the gas's start-of-step heavy share. Their positions are a
  drawing, not a composition model or real molecular arrangement.
- Falling drops, rising droplets, hose dashes and rock pores are drawings. Pore liquid follows the
  cell's dropout only as an analogy for liquid left behind in a reservoir. It does not model
  critical condensate saturation or relative permeability.

`CvdStoryModelTests` checks the following at progress 0/25/50/75/100 % of every scene:

- scene order;
- constant temperature;
- closed, monotonic expansion with exact endpoints;
- constant-pressure withdrawal with material balance;
- continuity between scenes;
- conservation of dots, and dot counts that match the material units in the cell and the flask;
- graph points appearing only in Record scenes;
- the narrated dropout values and the "16 units" withdrawal line;
- one tour step per line, each with a highlight target;
- exactly one moving step per Expand/Withdraw scene, holding start before it and end after it;
- input clamping, including a NaN motion fraction.

**Shared tour pieces.** All guided stories use the same building blocks under
`Components/Shared`:

- `StoryTourPage` is the base class. It holds the step index, the 6 s motion clock (a
  `PeriodicTimer`), reduced-motion detection through `wwwroot/js/story-tour.js`, and the molecule and
  science toggles.
- `StoryChapters` draws the chapter and sub-step buttons and the progress bar.
- `StoryTourCard` draws the narration card with Back/Next, Replay, the "Look at …" chip and the
  science note.

A story page supplies its own model, its drawing and its highlight boxes. It also sets the `--story-*`
colour variables on `.story-page`, which the shared components inherit.

## Guided CCE story

`/pvt/cce/story` explains a constant composition expansion to newcomers, using the same Next/Back
tour as the CVD story. `/cce-demo` links to it. The question it answers is *at what pressure does the
gas start to come out of the oil?* It has 14 scenes:

1. Rock to lab, with a soda-with-the-cap-on analogy for dissolved gas.
2. Start: only oil, at 5,000 psia and 90 °C, in a sealed cell.
3. Four steps. Each step has **Expand** (more room, sealed piston) and **Record**. Steps below the
   bubble point also have **Shake and settle**, where bubbles rise into a gas cap.
4. **Finding the bubble point**: two straight lines through denser readings, and where they cross.
5. Summary.

**What it shows.** Above the bubble point, a ×12 magnifier at the dashed Vb line shows that the stiff
oil grows only about 1 % for a 1,000 psia drop. Step 2 lands on the bubble point, where a single
oversized "first tiny bubble" appears. Below it, bubbles form throughout the oil, then settle into a
cap; the oil itself shrinks. A material bar and 100 dots (60 oil, 40 dissolved gas) show that nothing
leaves the cell. The 13 and 27 freed gas dots match the units named in the text.

**Model.** `Pvt/CceStoryModel.cs` is a pure scene/progress → state function over the existing
`CceExperimentModel`, so the story and `/cce-demo` agree:

- Pressure and total volume come from that model at every instant. During an expansion the cell
  volume changes linearly and the gauge shows the equilibrium pressure for that volume.
- Oil volume uses the model's liquid shrinkage below the bubble point.
- Freed gas units are an illustrative straight-line rule: 40 · (Pb − P)/Pb below Pb, zero above it.
- Free gas splits between bubbles and the cap in proportion to units, which is exact for gas at a
  single pressure and temperature.

The bubble-point construction uses readings every 250 psia. A least-squares line through the
3,000–5,000 psia points and a line through the 2,750 and 2,500 psia points cross at about 2,940 psia,
just below the true 3,000 psia, because the two-phase curve bends.

**Approximations (labelled on the page):** the fluid is illustrative; four coarse steps with one of
them landing exactly on Pb; dissolved gas is drawn as a single dot type with a linear release rule;
the first bubble is drawn far larger than it is; equilibration and supersaturation are not
animated; and the magnifier, dots and bubbles are drawings.

`CceStoryModelTests` checks, at 0/25/50/75/100 % of every scene:

- scene order, with Settle only below Pb;
- one moving step per Expand/Settle scene;
- fixed temperature and conserved material;
- pressure on the CCE model curve through each expansion;
- volume consistency (oil plus gas, cap plus bubbles);
- monotonic pressure, cell size and free gas;
- continuity between scenes;
- settling from bubbles to the cap;
- freed gas dots that match the narrated counts;
- recorded points;
- the bend construction and its staged reveal.

## Guided DLE story

`/pvt/dle/story` explains differential liberation to newcomers with the same Next/Back tour. The DLE
workbench (`/pvt/dle`) and the CCE story link to it. The question it answers is *how much does a
black oil shrink when every bit of gas that comes out is taken away?* It has 21 scenes:

1. Rock to lab, with an analogy of a soda opened a little, let out, and closed again.
2. Start: gas-saturated oil at its 3,000 psia bubble point and 90 °C, with a closed valve on the
   piston leading to a flask.
3. Four stages, each with four scenes: **Expand** (valve closed, bubbles form, oil shrinks),
   **Settle** (bubbles rise to a gas cap), **Withdraw** (valve open, pressure held, piston pushed down
   until it touches the oil) and **Record** (oil measured with a ruler and plotted). Stage 1 is
   narrated in detail; stages 2–4 are shorter.
4. **Down to air pressure** and **Cool to room temperature**: the oil is taken to 14.7 psia, then
   cooled to 60 °F to give the residual oil.
5. Summary, where the graph gains a Bod axis (oil volume ÷ residual-oil volume).

**What it shows.** Unlike CCE, removed gas never comes back, and unlike CVD the piston follows the oil
rather than returning to a fixed volume. A material bar and 100 dots (53 that stay liquid, 47 of
dissolved gas) show gas leaving the oil (8, 10, 12 and 10 units per stage, then the last 7) and
ending in the flask. The flask dots always equal the removed units named in the text. A thermometer
lock shows that the temperature is fixed until the cooling scene.

**Model.** `Pvt/DleStoryModel.cs` is a pure scene/progress → state function. It reads its four stages
from the same `PvtExperiments` DLE sequence as the workbench, so the stage pressures, expanded
volumes, oil volumes and removed units agree:

- **Expansion** is closed. The cell volume is linear in time, and the pressure follows P ∝ V^-γ,
  with γ fitted to both equilibrium endpoints. Oil shrinkage and freed gas follow the share of the
  pressure drop completed.
- **Settling** only moves free gas into the cap; pressure, volume and amounts are unchanged.
- **Withdrawal** holds pressure, temperature and oil volume fixed. Removed units are linear in the
  gas volume pushed out, which is exact at constant pressure and temperature. The piston stops at the
  oil surface, leaving no free gas.
- The stage data removes gas roughly in proportion to P·ΔV (within ±15 %, allowing for Z).

**Approximations (labelled on the page):**

- The fluid and numbers are illustrative, with only four stages.
- The atmospheric step and cooling are story-only (the workbench stops at 600 psia). The last step
  is drawn as one slow, continuous vent, where a lab might do another expand-and-remove step.
- Cooling contracts the oil by about 0.06 % per °C (0.64 → 0.61), a typical order of magnitude.
- The expansion pressure path is a fit, and gas release between endpoints is drawn linearly.
  Supersaturation and equilibration time are not shown.
- Gas gravity, Z-factor and Rsd are named, not computed.
- The dots are a ledger, not molecules, and the soda analogy has limits.

`DleStoryModelTests` checks, at 0/25/50/75/100 % of every scene:

- scene order and stage numbers;
- one moving step per Expand, Settle, Withdraw, LastStep and Cool scene;
- progress and input clamping, including NaN;
- stages that match the workbench sequence, and the P·ΔV consistency check;
- temperature fixed at 90 °C until cooling;
- conserved material and dots (removed + free + dissolved = 47);
- volume consistency;
- closed, monotonic expansion;
- settling;
- constant-pressure withdrawal that removes all free gas;
- continuity between scenes;
- monotonic pressure, temperature, oil volume and removed gas;
- the gas-free residual oil;
- the recorded points and Bod values (1.64 at the bubble point, 1.00 for residual oil);
- dot counts that match the narration.

## Guided MSST story

`/pvt/separator/story` explains the multi-stage separator test to newcomers with the same Next/Back
tour. The MSST workbench (`/pvt/separator`) and the CCE and DLE stories link to it. The question it
answers is *how much oil is still left when reservoir oil has passed the separators and reached the
stock tank?* It has 16 scenes:

1. Well to tank: a field strip (well → Sep 1 → Sep 2 → Tank) and a soda analogy of opening a bottle
   in a few small steps. It states that one laboratory cell plays every stop in turn.
2. Start: oil at 5,000 psia and 110 °C, three empty gas bottles, and the first graph point (size 1).
3. Three stops (Sep 1 at 700 psia and 60 °C, Sep 2 at 150 psia and 35 °C, and the stock tank at 14.7 psia
   and 15.6 °C), each with four scenes: **Expand** (pressure and temperature fall together, gas
   bubbles out and the oil shrinks), **Settle** (bubbles rise to a cap), **Withdraw** (the valve opens
   and this stop's gas goes to its own bottle) and **Record** (oil size plotted). The field strip
   marks the current stop with **NOW**.
4. Results: the stock-tank oil is 0.79 of the start, so Bo = 1 ÷ 0.79 ≈ 1.27 (a bracket on the graph).
   The gas split (38, 8 and 1 units) is shown in the bottles.
5. Summary.

**What it shows.** Unlike DLE, both pressure and temperature change at every stop, and the last stop
is the stock tank. A material bar and 100 dots (53 that stay liquid and 47 of dissolved gas) show most gas
leaving at the first separator. Each bottle's count always equals that stop's narrated units.

**Model.** `Pvt/MsstStoryModel.cs` is a pure scene/progress → state function. It reads the stage
pressures, temperatures, expanded volumes, oil volumes and removed units from the same
`PvtExperiments` separator sequence as the workbench:

- **Expansion** is closed. Volume and temperature are linear in time. Pressure follows
  P = Pprev·(V/Vprev)^-γ, with γ fitted to both endpoints (about 3.1, 2.1 and 2.6), and lands
  exactly on the stop pressure. Freed gas and oil shrinkage follow the share of the pressure drop
  completed.
- **Settling** only moves free gas into the cap.
- **Withdrawal** holds pressure, temperature and oil volume fixed and moves the stage's gas linearly
  into its own bottle. The piston stops at the oil surface.

**Approximations (labelled on the page):**

- The fluid is illustrative, with two separators and a stock tank, and one separator schedule. A real
  study repeats the test at several first-stage pressures to find the best one.
- The start is treated as saturated (the workbench calls it single-phase oil). An undersaturated oil
  would first expand as a liquid, as the Start scene explains.
- Expansion and cooling happen together along a fitted path, and gas release is drawn linearly.
- The stock tank is shown at standard conditions (14.7 psia, 60 °F).
- GOR is counted in illustrative units, not scf/STB. Gas gravity and oil density are named, not
  computed.
- The pressure dial is stretched near zero (√P scale) so the low-pressure stops are visible.
- Time is compressed, and the dots are a ledger, not molecules.

`MsstStoryModelTests` checks, at 0/25/50/75/100 % of every scene:

- scene order, groups and stages that match the workbench;
- one moving step per moving scene, and progress clamping;
- Bo ≈ 1.27, revealed only from Results;
- conserved material, with bottle sums and cell size within bounds;
- withdrawal into the stage's own bottle at constant pressure and temperature;
- expansion on the fitted path with linear temperature;
- the saturated start;
- continuity between scenes and a monotonic timeline ending with bottles of 38, 8 and 1;
- recorded points and singular/plural narration.

## Guided swelling story

`/pvt/swelling/story` explains the swelling test to newcomers with the same Next/Back tour. The
swelling workbench (`/pvt/swelling`) links to it. The question it answers is *what does injection
gas do to the oil when it dissolves?* It has 16 scenes:

1. Why add gas? A field strip shows an injection well, the rock and a production well, and the
   gas meeting the oil underground.
2. Start: the original oil at its 3,000 psia bubble point and 90 °C (size 1), a pump holding 50 units
   of green injection gas, and the first graph point.
3. Three gas portions (10, 15 and 25 units), each with four scenes: **Inject** (valve open, the
   piston makes room so the pressure holds, gas sits on top), **Mix** (valve closed, the piston
   squeezes, the cell rocks and the gas dissolves, then the single liquid is pressed on to
   6,000 psia), **Measure** (a closed CCE: the piston rises slowly until the first bubble appears)
   and **Record** (saturation pressure and swollen size plotted). Portion 1 is narrated in detail;
   portions 2–3 are shorter.
4. Results: the bubble point rises 3,000 → 3,400 → 3,900 → 4,400 psia, and the oil swells
   1.00 → 1.08 → 1.19 → 1.31. The curve's possible maximum and its link to MMP are explained,
   but not shown.
5. Summary.

**What it shows.** Unlike CVD, DLE and MSST, material only enters the cell. A material bar and 150
dots (100 brown oil dots and 50 green gas dots) show that the pump's dots move to the cell and
never leave it. Each gas dot travels from the pump, through the hose and valve, into the gas layer,
then dissolves into the oil during mixing, so the dots added always equal the narrated units. A
thermometer lock shows the fixed reservoir temperature.

**Model.** `Pvt/SwellStoryModel.cs` is a pure scene/progress → state function. It reads every
portion from the same `PvtExperiments` swelling sequence as the workbench: injection pressure and
cell volume, mixing pressure and volume, saturation pressure, swollen volume and cumulative gas:

- **Injection** holds pressure and temperature. The cell volume is linear in time; the gas leaves
  the pump during the first 70 % of the motion, and the rest lets the last dots reach the cell.
- **Mixing** has two parts. For the first 60 %, the volume is linear in time, the pressure follows
  P = Pinj·(Vinj/V)^γ (with γ fitted to land exactly on the new saturation pressure) and the gas
  dissolves in proportion to the pressure rise. For the rest, the single liquid compresses with the
  workbench's constant compressibility up to 6,000 psia.
- **Measuring** retraces that single-phase path back down to the saturation pressure, where the
  first bubble appears.

**Approximations (labelled on the page):**

- The oil and numbers are illustrative, with a generic injection gas and only three portions.
  Real tests use a specific gas (for example CO₂ or a hydrocarbon gas), often more portions, and
  also measure densities.
- The injected gas is drawn sitting on top and does not dissolve until the cell is mixed.
- The pressure path while the gas dissolves is a fit, and dissolution is drawn linearly in the
  pressure rise. Above saturation the liquid uses one constant compressibility.
- A single oversized bubble stands in for the slope change the lab actually reads (see the CCE
  story).
- The rocking is schematic and time is compressed. Gas is counted in illustrative units per 100
  units of original oil, not moles, and the dots are a ledger, not molecules.
- This example stays on the bubble-point branch. It reaches no maximum, so it shows no dew points
  and no MMP.

`SwellStoryModelTests` checks, at 0/25/50/75/100 % of every scene:

- scene order, portions and groups;
- one moving step per moving scene, and progress and input clamping;
- portions that match the workbench, including the injected gas volume;
- a fixed temperature, and material that never leaves the cell;
- constant-pressure injection that delivers the whole portion by 70 % of the motion;
- monotonic mixing that reaches a single liquid exactly at the saturation pressure, then 6,000 psia;
- a monotonic CCE down to the saturation pressure, with the first bubble only at its end;
- a bubble point and swollen size that rise with every portion;
- continuity between scenes, narrated unit counts and singular/plural narration.

## Original CCE demo

The standalone `/cce-demo` page is an interactive teaching illustration of a constant composition
expansion (CCE) experiment. The control lowers the cell pressure in equal 10 psi steps from 5,000 to
1,000 psi. Pressure steps are used instead of volume steps: the single-phase region is only about
2.5 % of the volume range, so an evenly spaced volume control would skip it. The schematic, pressure
readout and pressure/volume curve update together. The example fluid reaches its illustrative bubble
point at 3,000 psi. A dashed **Vb** line marks the bubble-point volume.

The synthetic model (`Pvt/CceExperimentModel.cs`) uses two standard relations:

- **Above the bubble point**, the oil has constant compressibility *c*o ≈ 1.2 × 10⁻⁵ psi⁻¹:
  V/Vb = exp(−*c*o·(P − Pb)).
- **Below the bubble point**, it uses a linear Standing Y-function, Y = A + B·P:
  V/Vb = 1 + (Pb − P)/(P·Y).

Both relations meet at V = Vb. The slope steepens by about 10× there, which produces the knee in
the curve. Below Pb, the oil part shrinks linearly as gas leaves solution. The rest of the total
volume is drawn as a separate free-gas cap above a gas/oil interface. The cap is shown separated, as
it would be after the cell is rocked to equilibrium. Bubbles just below the interface stand for gas
leaving solution.

The schematic and the 3D cell draw fluid heights in proportion to the computed volumes. The piston
always rests on the fluid surface.

The optional transparent 3D cell is an original Three.js scene. Its piston rises with the cell
volume. Below the bubble point it shows the same oil/gas-cap split, with stylized bubbles under the
interface. Bubble count, size and placement are conceptual. Drag with a mouse to orbit, or use the
rotation buttons and **Reset view**. The ordinary slider and readouts work with a keyboard and screen
reader. The scene renders only after interaction or resizing; there is no animation loop.

To install the pinned Three.js runtime and copy its browser modules and MIT license into Web's
local static assets, run once from the repository root before starting or publishing Web:

```sh
npm install --prefix tools/cce-3d
```

This writes the upstream minified builds `src/AgenticLab.Web/wwwroot/vendor/three/three.module.min.js` and
`three.core.min.js`, plus `LICENSE.txt`, and removes unminified copies left by older versions of the script.
Only the minified builds are vendored, so code scanning treats them as third-party library code. Include those
files and the generated npm lockfile when distributing this feature; normal .NET build and startup do
not invoke npm or fetch dependencies. If the assets or WebGL are unavailable, each page reports that
the 3D view could not load and retains the original 2D illustration and controls. It does not silently
switch to a remote CDN. Three.js 0.180.0 is MIT-licensed; see the copied `LICENSE.txt`.

Run only the Web app to use it:

```sh
dotnet run --project src/AgenticLab.Web
```

Open `/pvt` or `/cce-demo` at the printed Web URL. No experiment calls AiService, an external
provider, or a lab instrument. The 2D demo requires no npm setup or extra service.

## Scope and implementation

The pressure curve is synthetic and deliberately simplified to make the experiment's sequence
visible: pressure falls as volume increases, the fluid is single phase above the bubble point, and
free gas is shown below it. It is not a thermodynamic equation of state, a measured PVT result, or a
substitute for laboratory interpretation. Real results depend on the sample and test conditions.

The four new sequences are authored synthetic states, not equilibrium calculations. Their volumes
and mole amounts are illustrative, not EOS predictions. They are roughly consistent with the gas
law: each removed or injected gas amount is close to P·ΔV/T at the stage conditions. Their implied
Z-factor trends are assumed, not calculated. Swelling converts injected gas moles to cell volume
with one illustrative factor. It then compresses the swollen oil to 6,000 psi with a constant
oil compressibility. DLE/MSST plot relative liquid volume, not FVF or standard-condition yield.
Swelling demonstrates an oil-side bubble-point branch only; it does not determine MMP or establish
miscibility. No component compositions, GOR, FVF or viscosities are calculated. Every fluid
parameter in the CCE model and in these sequences is illustrative, not fitted to a real sample.

`Pvt/PvtExperiments.cs` owns the four typed teaching sequences, separate from the page's rendering
and local step position. `PvtDemo` owns their common workbench; `PvtNavigation` connects it to the
unchanged CCE route. These standalone teaching pages have no dependency on Flow state or any
agent runtime.

Procedure references (checked 12 November 2026):
[CCE](https://wiki.whitson.com/phase_behavior/pvt_exp/CCE/),
[CVD](https://wiki.whitson.com/phase_behavior/pvt_exp/CVD/),
[DLE](https://wiki.whitson.com/phase_behavior/pvt_exp/DLE/),
[laboratory MSST](https://wiki.whitson.com/phase_behavior/pvt_exp/lab_MSS/) and
[swelling](https://wiki.whitson.com/phase_behavior/pvt_exp/swell_test/).
The illustrations and example data are original; no source GIFs or laboratory data are reused.
The procedures and descriptions were informed by these references; originality of the illustrations
alone is not a legal clearance of the complete content.

Tests in `PvtExperimentsTests` cover the distinct operation orders, material transfers, fixed
temperature constraints, CVD's return to Vref, full gas removal in DLE/MSST, swelling's CCE
measurements, gas-law consistency of the transferred amounts, and bounded display values.
`CceExperimentModelTests` cover the pressure/volume round trip, continuity at the bubble point,
the slope change across it, and the oil volume below it. Run these together with the five guided-story
model test sets:

```sh
dotnet test tests/AgenticLab.Web.Tests/AgenticLab.Web.Tests.csproj --filter "FullyQualifiedName~PvtExperimentsTests|FullyQualifiedName~CceExperimentModelTests|FullyQualifiedName~CvdStoryModelTests|FullyQualifiedName~CceStoryModelTests|FullyQualifiedName~DleStoryModelTests|FullyQualifiedName~MsstStoryModelTests|FullyQualifiedName~SwellStoryModelTests"
```
