export function open(dialog) {
    dialog.showModal();
    requestAnimationFrame(() => {
        if (dialog.open) {
            dialog.querySelector('.pattern-list button[aria-pressed="true"]')?.scrollIntoView({ block: "nearest" });
        }
    });
}

export function close(dialog) {
    dialog.close();
}

export function drawPreview(canvas, cells, left, top, columns, rows) {
    const context = canvas.getContext("2d");
    const { width, height } = canvas;
    context.clearRect(0, 0, width, height);

    if (cells.byteLength === 0) {
        return;
    }

    const padding = 28;
    const cellSize = Math.min((width - padding * 2) / columns, (height - padding * 2) / rows, 48);
    const originX = (width - columns * cellSize) / 2;
    const originY = (height - rows * cellSize) / 2;
    const drawSize = Math.max(1, cellSize - (cellSize >= 8 ? 1 : 0));
    const coordinates = new DataView(cells.buffer, cells.byteOffset, cells.byteLength);
    context.fillStyle = "#66d9c9";

    for (let index = 0; index < coordinates.byteLength; index += 8) {
        const x = originX + (coordinates.getInt32(index, true) - left) * cellSize;
        const y = originY + (coordinates.getInt32(index + 4, true) - top) * cellSize;
        context.fillRect(x, y, drawSize, drawSize);
    }
}
