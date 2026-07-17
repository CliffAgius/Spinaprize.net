window.spinaprize = window.spinaprize || {};

(function (sp) {
    const debugLog = [];

    function track(message, details) {
        const entry = {
            at: new Date().toISOString(),
            message: message,
            details: details || null
        };

        debugLog.push(entry);
        if (debugLog.length > 50) {
            debugLog.shift();
        }

        if (details) {
            console.debug("[spinaprize-prize-drag]", message, details);
        } else {
            console.debug("[spinaprize-prize-drag]", message);
        }
    }

    function primePrizeDrag(event) {
        if (!event) {
            track("dragstart ignored because event was missing");
            return;
        }

        if (!event.dataTransfer) {
            track("dragstart missing dataTransfer");
            return;
        }

        const targetElement = event.target instanceof Element ? event.target : null;
        if (!targetElement) {
            track("dragstart target was not an Element", { targetType: typeof event.target });
            return;
        }

        const dragSource = targetElement.closest(".prize-drag-handle-button[data-prize-id]");
        if (!dragSource) {
            track("dragstart ignored because source was not a prize drag handle");
            return;
        }

        const prizeId = dragSource && dragSource.getAttribute("data-prize-id");
        event.dataTransfer.effectAllowed = "move";
        event.dataTransfer.dropEffect = "move";
        event.dataTransfer.setData("text/plain", prizeId || "prize");
        event.dataTransfer.setData("application/x-spinaprize-prize-id", prizeId || "prize");
        track("dragstart primed", { prizeId: prizeId || null });
    }

    sp.primePrizeDrag = primePrizeDrag;
    sp.getPrizeDragDebugLog = function () {
        return debugLog.slice();
    };

    document.addEventListener("dragstart", primePrizeDrag, true);
    document.addEventListener(
        "drop",
        function () {
            track("drop event observed");
        },
        true
    );
})(window.spinaprize);
