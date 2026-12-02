const lifetime = 4;
const colors = ["", "#18303d", "#214651", "#2e5e69", "#367983"];
const fireColors = ["#eb4331", "#ec8626", "#f1cb55"];
export const emberDuration = 750;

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

    const elapsed = Math.min(lifetime, frame - previous.frame);
    const newTrailAge = elapsed > 0 ? lifetime : 0;
    const { lastCells, ages, lastOutside, outsideAges } = previous;

    for (let index = 0; index < cells.length; index++) {
        ages[index] = cells[index] ? 0 : lastCells[index] ? newTrailAge : Math.max(0, ages[index] - elapsed);
    }

    lastCells.set(cells);
    const currentOutside = readOutside(outside);

    for (const [key, point] of outsideAges) {
        point.age -= elapsed;
        if (point.age <= 0 || currentOutside.has(key)) {
            outsideAges.delete(key);
        }
    }

    if (elapsed > 0) {
        for (const [key, point] of lastOutside) {
            if (!currentOutside.has(key)) {
                outsideAges.set(key, point);
            }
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

export function updateFire(fire, sparks, { cells, columns, rows, outside, trails, frame, advanced, showTrails, now }) {
    let outsideCells = trails?.lastOutside;

    function isAlive(key, index) {
        if (index >= 0) {
            return cells[index] === 1;
        }

        outsideCells ??= readOutside(outside);
        return outsideCells.has(key);
    }

    for (const [key, particle] of fire) {
        const alive = isAlive(key, particle.index);
        if (particle.alive && alive) {
            const remaining = lifetime - (frame - particle.frame);
            if (remaining > 0) {
                particle.opacity = remaining / lifetime;
            } else {
                fire.delete(key);
            }
        } else if (alive || !showTrails || (particle.alive && !advanced)) {
            fire.delete(key);
        } else if (particle.alive) {
            particle.alive = false;
            particle.expiresAt = now + emberDuration;
        }
    }

    for (let offset = 0; offset < sparks.byteLength; offset += 8) {
        const column = sparks.getInt32(offset, true);
        const row = sparks.getInt32(offset + 4, true);
        const key = `${column},${row}`;
        const inside = column >= 0 && column < columns && row >= 0 && row < rows;
        const index = inside ? row * columns + column : -1;
        const alive = isAlive(key, index);
        if (alive || showTrails) {
            const shade = (Math.imul(column, 73856093) ^ Math.imul(row, 19349663)) >>> 0;
            fire.set(key, { column, row, index, alive, frame, color: fireColors[shade % fireColors.length], opacity: 1, expiresAt: now + emberDuration });
        }
    }

    if (trails) {
        for (const [key, particle] of fire) {
            if (!particle.alive) {
                if (particle.index >= 0) {
                    trails.ages[particle.index] = 0;
                } else {
                    trails.outsideAges.delete(key);
                }
            }
        }
    }
}
