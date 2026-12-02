const lifetime = 4;
const colors = ["", "#18303d", "#214651", "#2e5e69", "#367983"];

function readOutside(view) {
    const points = new Map();

    for (let offset = 0; offset < view.byteLength; offset += 8) {
        const column = view.getInt32(offset, true);
        const row = view.getInt32(offset + 4, true);
        points.set(`${column},${row}`, { column, row, age: lifetime });
    }

    return points;
}

export function updateTrails(previous, cells, outside, frame) {
    if (!previous) {
        return { lastCells: cells.slice(), ages: new Uint8Array(cells.length), lastOutside: readOutside(outside), outsideAges: new Map(), frame };
    }

    if (frame === previous.frame) {
        return previous;
    }

    const elapsed = Math.min(lifetime, frame - previous.frame);
    const { lastCells, ages, lastOutside, outsideAges } = previous;

    for (let index = 0; index < cells.length; index++) {
        ages[index] = cells[index] ? 0 : lastCells[index] ? lifetime : Math.max(0, ages[index] - elapsed);
    }

    lastCells.set(cells);
    const currentOutside = readOutside(outside);

    for (const [key, point] of outsideAges) {
        point.age -= elapsed;
        if (point.age <= 0 || currentOutside.has(key)) {
            outsideAges.delete(key);
        }
    }

    for (const [key, point] of lastOutside) {
        if (!currentOutside.has(key)) {
            outsideAges.set(key, point);
        }
    }

    previous.lastOutside = currentOutside;
    previous.frame = frame;
    return previous;
}

export function paintTrail(context, age, x, y, width, height) {
    const activeColor = context.fillStyle;
    context.fillStyle = colors[age];
    context.fillRect(x, y, width, height);
    context.fillStyle = activeColor;
}
