import { paintTrail, updateTrails } from "./board-trails.js";

export async function copyText(content) {
    await navigator.clipboard.writeText(content);
}

export async function toggleFullscreen(element) {
    if (document.fullscreenElement === element) {
        await document.exitFullscreen();
    } else {
        await element.requestFullscreen();
    }
}

export function downloadRle(filename, content) {
    const url = URL.createObjectURL(new Blob([content], { type: "text/plain;charset=utf-8" }));
    const link = document.createElement("a");
    link.href = url;
    link.download = filename;
    document.body.append(link);
    link.click();
    link.remove();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
}

export function createBoard(canvas, callbacks) {
    const context = canvas.getContext("2d", { alpha: false });
    const events = new AbortController();
    const panel = canvas.closest(".simulation");
    const viewSizeOutput = panel.querySelector("[data-view-size]");
    const visiblePopulationOutput = panel.querySelector("#visible-population");
    let cells = new Uint8Array();
    let columns = 0;
    let rows = 0;
    let showGrid = true;
    let roundedCorners = false;
    let outside = new DataView(new ArrayBuffer(0));
    let wrapEdges = false;
    let fit;
    let camera;
    let reportedCameraBounds;
    let renderedView;
    let viewRevision = -1;
    let activePointer;
    let panPosition;
    let drawingAlive = true;
    let previousCell;
    let pendingPoints = [];
    let paintFrame = 0;
    let drawFrame = 0;
    let disposed = false;
    let pendingPaint = Promise.resolve();
    let trails;
    let trailRevision = -1;
    let placement;
    let placementPointer;

    function getView() {
        if (!camera) {
            return fit;
        }

        const { width, centerX, centerY } = camera;
        const height = width * fit.height / fit.width;
        const left = wrapEdges ? boundedOrigin(centerX, width, columns) : centerX - width / 2;
        const top = wrapEdges ? boundedOrigin(centerY, height, rows) : centerY - height / 2;
        return { left, top, width, height };
    }

    function boundedOrigin(center, span, limit) {
        return span >= limit ? (limit - span) / 2 : Math.max(0, Math.min(limit - span, center - span / 2));
    }

    function indexOutsideCells(firstColumn, firstRow, lastColumn, lastRow) {
        const cellsByRow = new Map();

        for (let index = 0; index < outside.byteLength; index += 8) {
            const column = outside.getInt32(index, true);
            const row = outside.getInt32(index + 4, true);

            if (column < firstColumn - 1 || column > lastColumn || row < firstRow - 1 || row > lastRow) {
                continue;
            }

            let liveColumns = cellsByRow.get(row);

            if (!liveColumns) {
                liveColumns = new Set();
                cellsByRow.set(row, liveColumns);
            }

            liveColumns.add(column);
        }

        return cellsByRow;
    }

    function isNeighborAlive(column, row, cellsByRow) {
        if (column >= 0 && column < columns && row >= 0 && row < rows) {
            return cells[row * columns + column] === 1;
        }

        if (wrapEdges) {
            const wrappedColumn = (column + columns) % columns;
            const wrappedRow = (row + rows) % rows;
            return cells[wrappedRow * columns + wrappedColumn] === 1;
        }

        return cellsByRow?.get(row)?.has(column) === true;
    }

    function getCornerMask(column, row, cellsByRow) {
        const openTop = !isNeighborAlive(column, row - 1, cellsByRow);
        const openRight = !isNeighborAlive(column + 1, row, cellsByRow);
        const openBottom = !isNeighborAlive(column, row + 1, cellsByRow);
        const openLeft = !isNeighborAlive(column - 1, row, cellsByRow);

        return (openTop && openLeft && !isNeighborAlive(column - 1, row - 1, cellsByRow) ? 1 : 0)
            | (openTop && openRight && !isNeighborAlive(column + 1, row - 1, cellsByRow) ? 2 : 0)
            | (openBottom && openRight && !isNeighborAlive(column + 1, row + 1, cellsByRow) ? 4 : 0)
            | (openBottom && openLeft && !isNeighborAlive(column - 1, row + 1, cellsByRow) ? 8 : 0);
    }

    function draw() {
        drawFrame = 0;
        const view = getView();
        renderedView = view;
        const viewSize = `View: ${Math.max(1, Math.round(view.width))} × ${Math.max(1, Math.round(view.height))}`;
        if (viewSizeOutput.textContent !== viewSize) {
            viewSizeOutput.textContent = viewSize;
        }

        canvas.style.width = `min(100cqw, calc(100cqh * ${fit.width} / ${fit.height}))`;
        canvas.style.aspectRatio = `${fit.width} / ${fit.height}`;
        const scale = window.devicePixelRatio || 1;
        const bounds = canvas.getBoundingClientRect();
        const width = Math.max(1, Math.round(bounds.width * scale));
        const height = Math.max(1, Math.round(bounds.height * scale));

        if (canvas.width !== width || canvas.height !== height) {
            canvas.width = width;
            canvas.height = height;
        }

        const cellWidth = width / view.width;
        const cellHeight = height / view.height;
        const cellSize = Math.min(cellWidth, cellHeight);
        const drawGrid = showGrid && cellSize >= 3 * scale;
        const gap = drawGrid ? Math.min(scale, cellSize * 0.2) : 0;
        const pixelX = column => (column - view.left) * cellWidth;
        const pixelY = row => (row - view.top) * cellHeight;
        const firstColumn = Math.floor(view.left);
        const firstRow = Math.floor(view.top);
        const lastColumn = Math.ceil(view.left + view.width);
        const lastRow = Math.ceil(view.top + view.height);

        if (camera) {
            const nextCameraBounds = [firstColumn, firstRow, lastColumn - 1, lastRow - 1];

            if (!reportedCameraBounds || nextCameraBounds.some((coordinate, index) => coordinate !== reportedCameraBounds[index])) {
                reportedCameraBounds = nextCameraBounds;
                callbacks.invokeMethodAsync("SetCameraBounds", viewRevision, ...nextCameraBounds).catch(error => {
                    if (!disposed) {
                        console.error(error);
                    }
                });
            }
        }

        context.fillStyle = wrapEdges ? "#080d17" : "#0c1625";
        context.fillRect(0, 0, width, height);

        if (wrapEdges) {
            context.fillStyle = "#0c1625";
            context.fillRect(pixelX(0), pixelY(0), columns * cellWidth, rows * cellHeight);
        }

        context.fillStyle = "#66d9c9";
        const roundCells = roundedCorners && cellSize >= 4 * scale;
        const fillWidth = cellWidth - gap;
        const fillHeight = cellHeight - gap;
        const cellsByRow = roundCells && outside.byteLength > 0 ? indexOutsideCells(firstColumn, firstRow, lastColumn, lastRow) : undefined;
        const radius = Math.min(fillWidth, fillHeight) / 3;
        const cornerRadii = roundCells
            ? Array.from({ length: 16 }, (_, mask) => [mask & 1 ? radius : 0, mask & 2 ? radius : 0, mask & 4 ? radius : 0, mask & 8 ? radius : 0])
            : undefined;

        function paintCell(column, row) {
            const x = pixelX(column) + gap / 2;
            const y = pixelY(row) + gap / 2;
            const mask = roundCells ? getCornerMask(column, row, cellsByRow) : 0;

            if (mask) {
                context.roundRect(x, y, fillWidth, fillHeight, cornerRadii[mask]);
            } else {
                context.fillRect(x, y, fillWidth, fillHeight);
            }
        }

        if (roundCells) {
            context.beginPath();
        }

        let visiblePopulation = 0;

        for (let row = Math.max(0, firstRow); row < Math.min(rows, lastRow); row++) {
            const rowStart = row * columns;

            for (let column = Math.max(0, firstColumn); column < Math.min(columns, lastColumn); column++) {
                const index = rowStart + column;
                if (cells[index] === 1) {
                    paintCell(column, row);
                    visiblePopulation++;
                } else if (trails?.ages[index]) {
                    paintTrail(context, trails.ages[index], pixelX(column) + gap / 2, pixelY(row) + gap / 2, fillWidth, fillHeight);
                }
            }
        }

        for (let index = 0; index < outside.byteLength; index += 8) {
            const column = outside.getInt32(index, true);
            const row = outside.getInt32(index + 4, true);

            if (column >= firstColumn && column < lastColumn && row >= firstRow && row < lastRow) {
                paintCell(column, row);
                visiblePopulation++;
            }
        }

        if (roundCells) {
            context.fill();
        }

        if (trails) {
            for (const { column, row, age } of trails.outsideAges.values()) {
                if (column >= firstColumn && column < lastColumn && row >= firstRow && row < lastRow) {
                    paintTrail(context, age, pixelX(column) + gap / 2, pixelY(row) + gap / 2, fillWidth, fillHeight);
                }
            }
        }

        if (placement && placementPointer) {
            paintPlacement(cellAt(placementPointer), pixelX, pixelY, fillWidth, fillHeight, gap);
        }

        const populationText = String(visiblePopulation);
        if (visiblePopulationOutput.textContent !== populationText) {
            visiblePopulationOutput.textContent = populationText;
        }

        if (drawGrid) {
            context.beginPath();
            context.strokeStyle = "#1f3249";
            context.lineWidth = gap;
            const gridLeft = wrapEdges ? Math.max(0, pixelX(0)) : 0;
            const gridTop = wrapEdges ? Math.max(0, pixelY(0)) : 0;
            const gridRight = wrapEdges ? Math.min(width, pixelX(columns)) : width;
            const gridBottom = wrapEdges ? Math.min(height, pixelY(rows)) : height;
            const startColumn = wrapEdges ? Math.max(1, firstColumn + 1) : firstColumn + 1;
            const endColumn = wrapEdges ? Math.min(columns, lastColumn) : lastColumn;
            const startRow = wrapEdges ? Math.max(1, firstRow + 1) : firstRow + 1;
            const endRow = wrapEdges ? Math.min(rows, lastRow) : lastRow;

            for (let column = startColumn; column < endColumn; column++) {
                context.moveTo(pixelX(column), gridTop);
                context.lineTo(pixelX(column), gridBottom);
            }

            for (let row = startRow; row < endRow; row++) {
                context.moveTo(gridLeft, pixelY(row));
                context.lineTo(gridRight, pixelY(row));
            }

            context.stroke();
        }
    }

    function scheduleDraw() {
        if (drawFrame === 0 && columns > 0) {
            drawFrame = requestAnimationFrame(draw);
        }
    }

    function pointerPosition(event) {
        const bounds = canvas.getBoundingClientRect();
        return {
            x: Math.max(0, Math.min(1, (event.clientX - bounds.left) / bounds.width)),
            y: Math.max(0, Math.min(1, (event.clientY - bounds.top) / bounds.height))
        };
    }

    function cellAt(event) {
        const { x, y } = pointerPosition(event);
        const { left, top, width, height } = renderedView;
        const column = Math.min(Math.ceil(left + width) - 1, Math.floor(left + x * width));
        const row = Math.min(Math.ceil(top + height) - 1, Math.floor(top + y * height));
        return [column, row];
    }

    function paintPlacement([column, row], pixelX, pixelY, width, height, gap) {
        const left = column - Math.floor(placement.columns / 2);
        const top = row - Math.floor(placement.rows / 2);
        const coordinates = placement.coordinates;
        context.fillStyle = "#5ad4e68f";

        for (let index = 0; index < coordinates.byteLength; index += 8) {
            let targetColumn = left + coordinates.getInt32(index, true);
            let targetRow = top + coordinates.getInt32(index + 4, true);

            if (wrapEdges) {
                targetColumn = (targetColumn % columns + columns) % columns;
                targetRow = (targetRow % rows + rows) % rows;
            }

            const x = pixelX(targetColumn) + gap / 2;
            const y = pixelY(targetRow) + gap / 2;

            if (x + width > 0 && x < canvas.width && y + height > 0 && y < canvas.height) {
                context.fillRect(x, y, width, height);
            }
        }
    }

    function isAlive(column, row) {
        if (column >= 0 && column < columns && row >= 0 && row < rows) {
            return cells[row * columns + column] === 1;
        }

        for (let index = 0; index < outside.byteLength; index += 8) {
            if (outside.getInt32(index, true) === column && outside.getInt32(index + 4, true) === row) {
                return true;
            }
        }

        return false;
    }

    function flushPaint() {
        cancelAnimationFrame(paintFrame);
        paintFrame = 0;

        if (pendingPoints.length === 0) {
            return;
        }

        const points = pendingPoints;
        const alive = drawingAlive;
        const revision = trailRevision;
        pendingPoints = [];
        pendingPaint = pendingPaint.then(() => disposed ? undefined : callbacks.invokeMethodAsync("PaintStroke", points, alive, revision));
    }

    function queuePaint(cell) {
        pendingPoints.push(...previousCell, ...cell);
        previousCell = cell;

        if (paintFrame === 0) {
            paintFrame = requestAnimationFrame(flushPaint);
        }
    }

    canvas.addEventListener("wheel", event => {
        if (!renderedView) {
            return;
        }

        event.preventDefault();

        if (activePointer !== undefined || event.deltaY === 0) {
            return;
        }

        const view = getView();
        const { x, y } = pointerPosition(event);
        const delta = event.deltaY * (event.deltaMode === 1 ? 16 : event.deltaMode === 2 ? canvas.clientHeight : 1);
        const minWidth = Math.min(fit.width / 2, 4, 4 * fit.width / fit.height);
        const width = Math.max(minWidth, Math.min(fit.width * 4, view.width * Math.exp(delta * 0.002)));

        if (width === view.width) {
            return;
        }

        const height = width * fit.height / fit.width;
        camera = {
            width,
            centerX: view.left + x * (view.width - width) + width / 2,
            centerY: view.top + y * (view.height - height) + height / 2
        };
        scheduleDraw();
    }, { passive: false, signal: events.signal });

    canvas.addEventListener("contextmenu", event => event.preventDefault(), { signal: events.signal });

    canvas.addEventListener("pointerdown", event => {
        const startsPan = event.pointerType === "mouse" && event.button === 2;
        if (activePointer !== undefined || !renderedView || (event.button !== 0 && !startsPan)) {
            return;
        }

        if (startsPan) {
            event.preventDefault();
            activePointer = event.pointerId;
            panPosition = { x: event.clientX, y: event.clientY };
            canvas.classList.add("panning");
            canvas.setPointerCapture(event.pointerId);
            return;
        }

        const cell = cellAt(event);
        const [column, row] = cell;
        if (wrapEdges && (column < 0 || column >= columns || row < 0 || row >= rows)) {
            return;
        }

        event.preventDefault();
        flushPaint();

        if (placement) {
            if (!placement.pending) {
                placement.pending = true;
                const version = placement.version;
                pendingPaint = pendingPaint.then(() => disposed ? undefined : callbacks.invokeMethodAsync("PlacePattern", version, column, row));
            }
            return;
        }

        canvas.setPointerCapture(event.pointerId);
        activePointer = event.pointerId;
        previousCell = cell;
        drawingAlive = !isAlive(column, row);
        queuePaint(cell);
    }, { signal: events.signal });

    canvas.addEventListener("pointermove", event => {
        if (placement && !panPosition) {
            placementPointer = { clientX: event.clientX, clientY: event.clientY };
            scheduleDraw();
        }

        if (event.pointerId !== activePointer) {
            return;
        }

        const heldButton = panPosition ? 2 : 1;
        if ((event.buttons & heldButton) === 0) {
            endInteraction(event.pointerId);
            return;
        }

        if (panPosition) {
            const view = getView();
            const bounds = canvas.getBoundingClientRect();
            const offsetX = (event.clientX - panPosition.x) / bounds.width * view.width;
            const offsetY = (event.clientY - panPosition.y) / bounds.height * view.height;
            camera = {
                width: view.width,
                centerX: view.left + view.width / 2 - offsetX,
                centerY: view.top + view.height / 2 - offsetY
            };
            panPosition = { x: event.clientX, y: event.clientY };
            scheduleDraw();
        } else {
            queuePaint(cellAt(event));
        }
    }, { signal: events.signal });

    function endInteraction(pointerId) {
        if (pointerId !== activePointer) {
            return;
        }

        activePointer = undefined;
        panPosition = undefined;
        canvas.classList.remove("panning");

        if (canvas.hasPointerCapture(pointerId)) {
            canvas.releasePointerCapture(pointerId);
        }

        flushPaint();
    }

    for (const eventName of ["pointerup", "pointercancel", "lostpointercapture"]) {
        canvas.addEventListener(eventName, event => endInteraction(event.pointerId), { signal: events.signal });
    }

    canvas.addEventListener("pointerleave", () => {
        if (placementPointer) {
            placementPointer = undefined;
            scheduleDraw();
        }
    }, { signal: events.signal });

    window.addEventListener("keydown", event => {
        if (placement && event.key === "Escape" && !document.querySelector("dialog[open]")) {
            callbacks.invokeMethodAsync("CancelPatternPlacement", placement.version);
        }
    }, { signal: events.signal });
    window.addEventListener("resize", scheduleDraw, { signal: events.signal });
    window.addEventListener("hashchange", () => {
        callbacks.invokeMethodAsync("OpenSharedPattern", window.location.hash);
    }, { signal: events.signal });
    const observer = new ResizeObserver(scheduleDraw);
    observer.observe(canvas);
    document.addEventListener("fullscreenchange", () => {
        panel.querySelector("[data-fullscreen-toggle]").textContent = document.fullscreenElement === panel ? "Exit fullscreen" : "Fullscreen";
        scheduleDraw();
    }, { signal: events.signal });

    return {
        render(nextCells, nextColumns, nextRows, nextShowGrid, nextRoundedCorners, nextOutside, nextFit, nextWrapEdges, nextViewRevision, showTrails, frame, nextTrailRevision) {
            if (columns !== nextColumns || rows !== nextRows || viewRevision !== nextViewRevision) {
                pendingPoints = [];
                if (activePointer !== undefined) {
                    endInteraction(activePointer);
                }

                camera = undefined;
                reportedCameraBounds = undefined;
                renderedView = undefined;
            }

            viewRevision = nextViewRevision;
            cells = nextCells;
            columns = nextColumns;
            rows = nextRows;
            showGrid = nextShowGrid;
            roundedCorners = nextRoundedCorners;
            outside = new DataView(nextOutside.buffer, nextOutside.byteOffset, nextOutside.byteLength);
            trails = showTrails ? updateTrails(trailRevision === nextTrailRevision ? trails : undefined, cells, outside, frame) : undefined;
            trailRevision = nextTrailRevision;
            fit = nextFit;
            wrapEdges = nextWrapEdges;
            scheduleDraw();
        },
        setPlacement(coordinates, columns, rows, version) {
            placement = coordinates ? { coordinates: new DataView(coordinates.buffer, coordinates.byteOffset, coordinates.byteLength), columns, rows, version, pending: false } : undefined;

            if (!placement) {
                placementPointer = undefined;
            }

            scheduleDraw();
        },
        dispose() {
            disposed = true;
            events.abort();
            observer.disconnect();
            cancelAnimationFrame(drawFrame);
            cancelAnimationFrame(paintFrame);
        }
    };
}

