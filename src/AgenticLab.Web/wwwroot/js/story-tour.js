// Reports the user's reduced-motion preference so guided stories can step between end states instead of animating.
export function prefersReducedMotion() {
    return typeof window.matchMedia === "function" && window.matchMedia("(prefers-reduced-motion: reduce)").matches;
}
