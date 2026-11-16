import * as THREE from "../vendor/three/three.module.min.js";

const cells = new WeakMap();
const bottom = -1.02;
const tubeHeight = 1.85;
const tubeRadius = 0.49;

export function createCell(host, volume, liquidVolume) {
    createScene(host, { mode: "cce", volume, liquidVolume });
}

export function createExperimentCell(host, state) {
    createScene(host, { mode: "experiment", ...normalizeState(state) });
}

function createScene(host, initialState) {
    if (cells.has(host)) {
        throw new Error("The CCE cell is already initialized.");
    }

    const scene = new THREE.Scene();
    const camera = new THREE.PerspectiveCamera(33, 1, 0.1, 50);
    const renderer = new THREE.WebGLRenderer({ antialias: true, alpha: true });
    renderer.setPixelRatio(Math.min(window.devicePixelRatio || 1, 2));
    renderer.setClearColor(0x000000, 0);
    renderer.outputColorSpace = THREE.SRGBColorSpace;
    renderer.domElement.setAttribute("aria-hidden", "true");
    host.appendChild(renderer.domElement);

    scene.add(new THREE.HemisphereLight(0xf4fffb, 0x798c86, 2.2));
    const light = new THREE.DirectionalLight(0xffffff, 2.2);
    light.position.set(3, 5, 6);
    scene.add(light);

    const metal = new THREE.MeshStandardMaterial({ color: 0x59716d, metalness: 0.65, roughness: 0.32 });
    const rim = new THREE.MeshStandardMaterial({ color: 0x91aaa2, metalness: 0.55, roughness: 0.38 });
    const fluid = new THREE.MeshStandardMaterial({
        color: 0x438e81, roughness: 0.34, transparent: true, opacity: 0.74, depthWrite: false,
    });
    const glass = new THREE.MeshPhysicalMaterial({
        color: 0xcce8e1, metalness: 0, roughness: 0.15,
        transparent: true, opacity: 0.15, side: THREE.DoubleSide, depthWrite: false,
    });
    const gas = new THREE.MeshStandardMaterial({
        color: 0xf2bc68, roughness: 0.25, metalness: 0.05, transparent: true, opacity: 0.9,
    });
    const gasVolume = new THREE.MeshStandardMaterial({
        color: 0xf2bc68, roughness: 0.5, transparent: true, opacity: 0.26, depthWrite: false,
    });

    function cylinder(radius, height, material, y) {
        const mesh = new THREE.Mesh(new THREE.CylinderGeometry(radius, radius, height, 48), material);
        mesh.position.y = y;
        scene.add(mesh);
        return mesh;
    }

    cylinder(0.61, 0.13, metal, bottom - 0.11);
    cylinder(0.55, 0.07, rim, bottom - 0.015);
    const shell = new THREE.Mesh(
        new THREE.CylinderGeometry(tubeRadius, tubeRadius, tubeHeight, 48, 1, true),
        glass,
    );
    shell.position.y = bottom + tubeHeight / 2;
    shell.renderOrder = 2;
    scene.add(shell);
    cylinder(0.54, 0.055, rim, bottom + tubeHeight);

    const liquid = cylinder(0.445, 1, fluid, 0);
    liquid.renderOrder = 1;
    const gasLayer = cylinder(0.445, 1, gasVolume, 0);
    gasLayer.renderOrder = 1;
    const piston = cylinder(0.47, 0.09, metal, 0);
    const pistonTop = cylinder(0.51, 0.035, rim, 0);
    const rod = cylinder(0.055, 0.55, rim, 0);
    const bubbles = [];
    for (let index = 0; index < 12; index++) {
        const bubble = new THREE.Mesh(new THREE.SphereGeometry(0.025 + index % 3 * 0.009, 16, 12), gas);
        bubble.position.x = Math.sin(index * 2.4) * 0.25;
        bubble.position.z = 0.16 + Math.cos(index * 2.4) * 0.10;
        bubble.renderOrder = 3;
        scene.add(bubble);
        bubbles.push(bubble);
    }

    const referencePoints = [];
    for (let index = 0; index < 32; index += 2) {
        for (const point of [index, index + 1]) {
            const angle = point / 32 * Math.PI * 2;
            referencePoints.push(new THREE.Vector3(Math.cos(angle) * 0.525, bottom + 0.78, Math.sin(angle) * 0.525));
        }
    }
    const reference = new THREE.LineSegments(
        new THREE.BufferGeometry().setFromPoints(referencePoints),
        new THREE.LineBasicMaterial({ color: 0x536e68 }),
    );
    scene.add(reference);
    const pipe = new THREE.Mesh(new THREE.CylinderGeometry(0.025, 0.025, 0.65, 12), rim);
    pipe.rotation.z = Math.PI / 2;
    scene.add(pipe);
    const arrow = new THREE.ArrowHelper(new THREE.Vector3(1, 0, 0), new THREE.Vector3(), 0.45, 0xb47c2b, 0.13, 0.09);
    scene.add(arrow);

    let azimuth = 0.38;
    let elevation = 0.14;
    let drag = null;
    function render() {
        const distance = 6.4;
        camera.position.set(
            distance * Math.sin(azimuth) * Math.cos(elevation),
            distance * Math.sin(elevation),
            distance * Math.cos(azimuth) * Math.cos(elevation),
        );
        camera.lookAt(0, -0.02, 0);
        renderer.render(scene, camera);
    }
    function resize() {
        const width = Math.max(host.clientWidth, 1);
        const height = Math.max(host.clientHeight, 1);
        renderer.setSize(width, height, false);
        camera.aspect = width / height;
        camera.updateProjectionMatrix();
        render();
    }
    function rotate(delta) {
        azimuth += delta;
        render();
    }
    function setVolume(value, liquidValue = value) {
        // Heights are proportional to volume (constant bore), so V/Vb = 2 doubles the column.
        if (!Number.isFinite(value) || value < 0.97 || value > 2.001 ||
            !Number.isFinite(liquidValue) || liquidValue <= 0 || liquidValue > value + 1e-9) {
            throw new RangeError("CCE volumes must satisfy 0 < liquid <= total and 0.97 <= total <= 2.");
        }
        const scale = 0.84;
        const height = value * scale;
        const liquidHeight = liquidValue * scale;
        const gasHeight = height - liquidHeight;
        reference.visible = false;
        pipe.visible = false;
        arrow.visible = false;
        liquid.visible = true;
        liquid.scale.y = liquidHeight;
        liquid.position.y = bottom + liquidHeight / 2;
        gasLayer.visible = gasHeight > 0.0001;
        gasLayer.scale.y = Math.max(gasHeight, 0.0001);
        gasLayer.position.y = bottom + liquidHeight + gasHeight / 2;
        piston.position.y = bottom + height + 0.045;
        pistonTop.position.y = bottom + height + 0.105;
        rod.position.y = bottom + height + 0.4;
        // A few schematic bubbles rising just below the interface cue gas still leaving solution.
        const evolving = value > 1 + 1e-6;
        bubbles.forEach((bubble, index) => {
            bubble.visible = evolving && index < 4;
            bubble.position.y = bottom + liquidHeight - 0.06 - index * 0.07;
        });
        render();
    }
    function setExperimentState(state) {
        const { cellVolume, liquidVolume, operation } = normalizeState(state);
        if (!Number.isFinite(cellVolume) || !Number.isFinite(liquidVolume) ||
            cellVolume <= 0 || cellVolume > 2 || liquidVolume < 0 || liquidVolume > cellVolume ||
            !["Initial", "Expand", "Withdraw", "Inject", "Compress", "Measure"].includes(operation)) {
            throw new RangeError("Invalid PVT experiment state.");
        }
        const scale = 0.78;
        const cellHeight = cellVolume * scale;
        const liquidHeight = liquidVolume * scale;
        const gasHeight = cellHeight - liquidHeight;
        liquid.visible = liquidHeight > 0;
        liquid.scale.y = liquidHeight;
        liquid.position.y = bottom + liquidHeight / 2;
        gasLayer.visible = gasHeight > 0.0001;
        gasLayer.scale.y = gasHeight;
        gasLayer.position.y = bottom + liquidHeight + gasHeight / 2;
        piston.position.y = bottom + cellHeight + 0.045;
        pistonTop.position.y = bottom + cellHeight + 0.105;
        rod.position.y = bottom + cellHeight + 0.4;
        bubbles.forEach(bubble => { bubble.visible = false; });
        reference.visible = true;
        const transferring = operation === "Withdraw" || operation === "Inject";
        pipe.visible = transferring;
        arrow.visible = transferring;
        if (transferring) {
            const y = bottom + cellHeight - 0.08;
            pipe.position.set(0.72, y, 0);
            const incoming = operation === "Inject";
            arrow.position.set(incoming ? 1.15 : 0.7, y + 0.1, 0);
            arrow.setDirection(new THREE.Vector3(incoming ? -1 : 1, 0, 0));
            arrow.setColor(incoming ? 0x267c78 : 0xb47c2b);
        }
        render();
    }

    function pointerDown(event) {
        if (event.button !== 0 || event.pointerType === "touch") return;
        drag = { id: event.pointerId, x: event.clientX, y: event.clientY };
        renderer.domElement.setPointerCapture(event.pointerId);
    }
    function pointerMove(event) {
        if (!drag || drag.id !== event.pointerId) return;
        azimuth += (event.clientX - drag.x) * 0.01;
        elevation = Math.max(-0.3, Math.min(0.5, elevation + (event.clientY - drag.y) * 0.008));
        drag.x = event.clientX;
        drag.y = event.clientY;
        render();
    }
    function pointerEnd(event) {
        if (drag?.id === event.pointerId) drag = null;
    }
    renderer.domElement.addEventListener("pointerdown", pointerDown);
    renderer.domElement.addEventListener("pointermove", pointerMove);
    renderer.domElement.addEventListener("pointerup", pointerEnd);
    renderer.domElement.addEventListener("pointercancel", pointerEnd);
    const observer = new ResizeObserver(resize);
    observer.observe(host);
    if (initialState.mode === "cce") setVolume(initialState.volume, initialState.liquidVolume ?? initialState.volume);
    else setExperimentState(initialState);
    resize();

    cells.set(host, {
        setVolume,
        setExperimentState,
        rotate,
        resetView() { azimuth = 0.38; elevation = 0.14; render(); },
        dispose() {
            observer.disconnect();
            renderer.domElement.removeEventListener("pointerdown", pointerDown);
            renderer.domElement.removeEventListener("pointermove", pointerMove);
            renderer.domElement.removeEventListener("pointerup", pointerEnd);
            renderer.domElement.removeEventListener("pointercancel", pointerEnd);
            scene.traverse(object => {
                if (object.isMesh) object.geometry.dispose();
            });
            reference.geometry.dispose();
            reference.material.dispose();
            arrow.dispose();
            [metal, rim, fluid, glass, gas, gasVolume].forEach(material => material.dispose());
            renderer.dispose();
            renderer.domElement.remove();
        },
    });
}

function cellFor(host) {
    const cell = cells.get(host);
    if (!cell) throw new Error("The CCE cell is not initialized.");
    return cell;
}

function normalizeState(state) {
    return {
        cellVolume: state.cellVolume ?? state.CellVolume,
        liquidVolume: state.liquidVolume ?? state.LiquidVolume,
        operation: state.operation ?? state.Operation,
    };
}

export function setVolume(host, volume, liquidVolume) { cellFor(host).setVolume(volume, liquidVolume ?? volume); }
export function setExperimentState(host, state) { cellFor(host).setExperimentState(state); }
export function rotateCell(host, direction) { cellFor(host).rotate(direction * Math.PI / 8); }
export function resetView(host) { cellFor(host).resetView(); }
export function disposeCell(host) {
    const cell = cells.get(host);
    if (cell) {
        cell.dispose();
        cells.delete(host);
    }
}
