import { copyFile, mkdir, rm } from "node:fs/promises";
import { dirname, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const here = dirname(fileURLToPath(import.meta.url));
const source = resolve(here, "node_modules/three");
const target = resolve(here, "../../src/AgenticLab.Web/wwwroot/vendor/three");

// Ship the upstream minified builds: smaller downloads, and code scanners treat them as third-party library code.
await mkdir(target, { recursive: true });
for (const name of ["three.module.min.js", "three.core.min.js"]) {
    await copyFile(resolve(source, "build", name), resolve(target, name));
}
// Remove the unminified copies written by earlier versions of this script.
for (const name of ["three.module.js", "three.core.js"]) {
    await rm(resolve(target, name), { force: true });
}
await copyFile(resolve(source, "LICENSE"), resolve(target, "LICENSE.txt"));
console.log(`Three.js 0.180.0 assets and license copied to ${target}`);
