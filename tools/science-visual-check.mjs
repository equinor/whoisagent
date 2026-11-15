// Scientific-animation check for the PVT teaching pages. It needs no model calls or AiService.
// Asserts the CCE drawing is volume-proportional and physically ordered, steps every PVT sequence,
// checks the meniscus stays on the liquid surface once transitions settle, and saves screenshots.
import assert from "node:assert/strict";
import { mkdirSync } from "node:fs";
import { createRequire } from "node:module";
import { tmpdir } from "node:os";
import path from "node:path";

const { chromium } = createRequire(import.meta.url)("playwright");
const baseUrl = process.env.AGENTICLAB_URL ?? "http://127.0.0.1:5186";
const screenshots = process.env.AGENTICLAB_SCREENSHOTS ?? path.join(tmpdir(), "agentic-lab-science-check");
mkdirSync(screenshots, { recursive: true });

// Mirrors CceDemo.razor.cs geometry: cell floor y = 304, 110 SVG px per unit V/Vb, 16 px piston.
const cellBottom = 304;
const pxPerVolume = 110;
const pistonThickness = 16;

const browser = await chromium.launch({ headless: true });
const errors = [];

try {
    await checkCce2d({ width: 1440, height: 1000 });
    await checkCce2d({ width: 390, height: 844 });
    await checkCce3d();
    for (const id of ["cvd", "dle", "separator", "swelling"]) {
        await checkPvtSequence(id);
    }
    assert.deepEqual(errors, [], `Page errors: ${errors.join("; ")}`);
    console.log(`Science visual check passed. Screenshots: ${screenshots}`);
} finally {
    await browser.close();
}

async function newPage(viewport, options = {}) {
    const context = await browser.newContext({ viewport, reducedMotion: options.reducedMotion ?? "no-preference" });
    const page = await context.newPage();
    page.setDefaultTimeout(15000);
    page.on("pageerror", error => errors.push(error.message));
    if (options.block3d) {
        // Force the 2D fallback so the SVG schematic is visible and measurable.
        await page.route("**/js/cce-cell.js", route => route.abort());
    }
    return page;
}

async function setCceStep(page, step) {
    const expected = (5000 - step * 10).toLocaleString("en-US");
    const reading = page.locator(".pressure-reading strong").filter({ hasText: expected });
    // Retries until the Interactive Server circuit has attached and re-rendered the reading.
    for (let attempt = 0; attempt < 30; attempt++) {
        await page.locator("#volume-control").fill(String(step));
        if (await reading.waitFor({ timeout: 500 }).then(() => true, () => false)) return;
    }
    throw new Error(`The CCE page did not reach ${expected} psi`);
}

async function readCce(page) {
    return page.evaluate(() => {
        const svg = document.querySelector("svg.cell-visual");
        const y = selector => {
            const element = svg.querySelector(selector);
            return element ? Number(element.getAttribute("y")) : null;
        };
        const label = document.querySelector(".volume-label strong").textContent;
        return {
            volume: Number.parseFloat(label),
            pistonY: y("rect.piston"),
            liquidY: y("rect.liquid"),
            gasY: y("rect.gas-cap"),
            vbY: Number(svg.querySelector("line.vb-line").getAttribute("y1")),
            bubbles: svg.querySelectorAll("circle.gas-bubble").length,
            phase: document.querySelector(".live-state").textContent.trim(),
        };
    });
}

async function checkCce2d(viewport) {
    const page = await newPage(viewport, { block3d: true });
    await page.goto(`${baseUrl}/cce-demo`, { waitUntil: "networkidle" });
    await page.locator("svg.cell-visual").waitFor({ state: "visible" });

    let previousVolume = 0;
    for (const step of [0, 100, 200, 201, 300, 400]) {
        await setCceStep(page, step);
        const state = await readCce(page);
        const pressure = 5000 - step * 10;
        const fluidTop = state.gasY ?? state.liquidY;

        assert.ok(Math.abs(state.pistonY + pistonThickness - fluidTop) < 0.2,
            `${pressure} psi: the piston must rest on the fluid surface`);
        assert.ok(Math.abs((cellBottom - fluidTop) / pxPerVolume - state.volume) < 0.002,
            `${pressure} psi: column height must be proportional to V/Vb`);
        assert.ok(state.volume > previousVolume, `${pressure} psi: volume must grow as pressure falls`);
        previousVolume = state.volume;

        if (pressure < 3000) {
            assert.notEqual(state.gasY, null, `${pressure} psi: free gas must appear below Pb`);
            assert.ok(state.liquidY > state.vbY, `${pressure} psi: oil must shrink below the Vb mark`);
            assert.ok(state.bubbles > 0, `${pressure} psi: evolving gas bubbles expected`);
        } else {
            assert.equal(state.gasY, null, `${pressure} psi: no free gas at or above Pb`);
            assert.equal(state.bubbles, 0, `${pressure} psi: no bubbles at or above Pb`);
        }
        await page.locator(".instrument-grid").screenshot({ path: path.join(screenshots, `cce-2d-${viewport.width}-${pressure}psi.png`) });
    }

    // Single-phase expansion is small; the two-phase region carries almost all the volume change.
    await setCceStep(page, 0);
    const compressed = (await readCce(page)).volume;
    await setCceStep(page, 200);
    const bubble = (await readCce(page)).volume;
    assert.ok(Math.abs(bubble - 1) < 0.001 && bubble - compressed < 0.03, "Single-phase expansion must be ≈2.5 %");

    const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
    assert.ok(overflow <= 1, `/cce-demo overflows horizontally by ${overflow}px at ${viewport.width}px`);
    await page.context().close();
}

async function checkCce3d() {
    const page = await newPage({ width: 1440, height: 1000 });
    await page.goto(`${baseUrl}/cce-demo`, { waitUntil: "networkidle" });
    const ready = await page.locator(".cell-three canvas").waitFor({ timeout: 8000 }).then(() => true, () => false);
    if (!ready) {
        console.warn("3D view unavailable (no WebGL or Three.js assets); 3D screenshots skipped.");
        await page.context().close();
        return;
    }

    for (const step of [0, 200, 300, 400]) {
        await setCceStep(page, step);
        await page.waitForTimeout(150);
        await page.locator(".cell-panel").screenshot({ path: path.join(screenshots, `cce-3d-${5000 - step * 10}psi.png`) });
    }
    await page.context().close();
}

async function checkPvtSequence(id) {
    for (const reducedMotion of ["no-preference", "reduce"]) {
        const page = await newPage({ width: 1440, height: 1000 }, { reducedMotion });
        await page.goto(`${baseUrl}/pvt/${id}`, { waitUntil: "networkidle" });
        const next = page.locator(".step-buttons button").last();
        const count = Number((await page.locator(".step-count").textContent()).split("/")[1]);

        for (let step = 1; step <= count; step++) {
            const svg = page.locator("svg.cell");
            if (await svg.isVisible()) {
                // Liquid, gas and meniscus share one .35 s transition; after it they must coincide.
                await page.waitForTimeout(reducedMotion === "reduce" ? 50 : 500);
                const gap = await svg.evaluate(element => {
                    const liquid = element.querySelector(".sample-liquid").getBoundingClientRect();
                    const meniscus = element.querySelector(".meniscus").getBoundingClientRect();
                    return Math.abs(meniscus.top + meniscus.height / 2 - liquid.top);
                });
                assert.ok(gap < 1, `${id} step ${step}: meniscus is ${gap.toFixed(2)}px from the liquid surface`);
            }
            if (reducedMotion === "no-preference") {
                await page.locator(".workbench").screenshot({ path: path.join(screenshots, `pvt-${id}-step-${String(step).padStart(2, "0")}.png`) });
            }
            if (step < count) {
                const advanced = page.locator(".step-count").filter({ hasText: `Step ${step + 1} /` });
                for (let attempt = 0; ; attempt++) {
                    await next.click();
                    if (await advanced.waitFor({ timeout: 500 }).then(() => true, () => false)) break;
                    assert.ok(attempt < 30, `${id}: could not advance to step ${step + 1}`);
                }
            }
        }
        await page.context().close();
    }
}
