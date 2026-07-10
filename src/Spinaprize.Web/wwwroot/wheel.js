window.spinaprize = window.spinaprize || {};

(function (sp) {
    let rafId = null;
    let lastAngle = null;
    let lastCrossing = -Infinity;

    // Extract the current rotation (degrees, 0-360) from the element's computed transform matrix.
    function getLiveRotation(el) {
        const style = window.getComputedStyle(el);
        const transform = style.transform;
        if (!transform || transform === 'none') return 0;
        // matrix(a, b, c, d, tx, ty)
        const parts = transform.match(/matrix\(([^)]+)\)/);
        if (!parts) return 0;
        const [a, b] = parts[1].split(',').map(parseFloat);
        let angle = Math.round(Math.atan2(b, a) * (180 / Math.PI));
        if (angle < 0) angle += 360;
        return angle;
    }

    // Fire one deflection cycle on the pointer. We toggle the animation class off/on
    // so it replays from the start each time.
    function deflectPointer(pointer) {
        pointer.classList.remove('pointer-deflecting');
        // Force reflow so removing + re-adding the class restarts the animation.
        void pointer.offsetWidth;
        pointer.classList.add('pointer-deflecting');
    }

    sp.startPointerTick = function (wheelEl, pointerEl, segmentCount) {
        if (rafId !== null) sp.stopPointerTick();
        lastAngle = null;
        lastCrossing = -Infinity;

        const segmentSize = 360 / segmentCount;

        function tick() {
            rafId = requestAnimationFrame(tick);

            const angle = getLiveRotation(wheelEl);

            if (lastAngle === null) {
                lastAngle = angle;
                return;
            }

            // Compute the delta this frame (handle wrap-around at 0/360).
            let delta = angle - lastAngle;
            if (delta > 180) delta -= 360;
            if (delta < -180) delta += 360;

            // Check if a segment boundary (multiple of segmentSize) was crossed.
            // We walk from lastAngle toward angle in small steps if delta is large,
            // but in practice rAF runs at 60 fps so delta is small.
            const prev = lastAngle;
            const curr = angle;

            // Normalise both into [0, 360).
            const pMod = ((prev % 360) + 360) % 360;
            const cMod = ((curr % 360) + 360) % 360;

            // Count how many segment boundaries lie between pMod and cMod.
            const minA = Math.min(pMod, cMod);
            const maxA = Math.max(pMod, cMod);
            const now = performance.now();

            for (let b = 0; b < segmentCount; b++) {
                const boundary = b * segmentSize;
                const crossed = (maxA - minA < 180)
                    ? boundary > minA && boundary <= maxA
                    : boundary <= minA || boundary > maxA; // wrap-around case

                if (crossed && now - lastCrossing > 40) {
                    lastCrossing = now;
                    deflectPointer(pointerEl);
                    break; // at most one tick per frame
                }
            }

            lastAngle = curr;
        }

        rafId = requestAnimationFrame(tick);
    };

    sp.stopPointerTick = function () {
        if (rafId !== null) {
            cancelAnimationFrame(rafId);
            rafId = null;
        }
        lastAngle = null;
    };
})(window.spinaprize);
