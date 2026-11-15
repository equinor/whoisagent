import { copyFile, mkdir } from "node:fs/promises";
import { dirname, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const here = dirname(fileURLToPath(import.meta.url));
const source = resolve(here, "node_modules/three");
const target = resolve(here, "../../src/AgenticLab.Web/wwwroot/vendor/three");

await mkdir(target, { recursive: true });
for (const name of ["three.module.js", "three.core.js"]) {
    await copyFile(resolve(source, "build", name), resolve(target, name));
}
await copyFile(resolve(source, "LICENSE"), resolve(target, "LICENSE.txt"));
console.log(`Three.js 0.180.0 assets and license copied to ${target}`);
