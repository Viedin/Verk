(() => {
    const desk = document.querySelector(".desk");
    const actions = document.querySelector(".desk-actions");
    const openMenu = () => actions.querySelector("details[open]");
    const dialog = desk.querySelector(".desk-dialog");
    if (dialog) {
        dialog.close();
        dialog.showModal();
        dialog.addEventListener("cancel", () => dialog.querySelector("a.button-secondary").click());
    }

    document.addEventListener("pointerdown", event => {
        const menu = openMenu();
        if (menu && !menu.contains(event.target)) menu.open = false;
    });
    document.addEventListener("keydown", event => {
        if (event.key !== "Escape") return;
        const menu = openMenu();
        if (menu) {
            menu.open = false;
            menu.querySelector("summary").focus();
        } else if (desk.classList.contains("editing")) {
            cancel();
        }
    });

    const search = actions.querySelector(".desk-search input");
    if (search) {
        search.parentElement.hidden = false;
        const choices = [...actions.querySelectorAll(".desk-choices form")];
        search.addEventListener("input", () => {
            const query = search.value.trim().toLowerCase();
            for (const choice of choices) choice.hidden = !choice.textContent.toLowerCase().includes(query);
            actions.querySelector(".desk-no-results").hidden = choices.some(choice => !choice.hidden);
        });
    }

    const form = desk.querySelector(".desk-save");
    if (!form) return;

    const field = form.elements.namedItem("Changes.Layout");
    const grid = desk.querySelector(".dashboard-grid");
    const arrange = actions.querySelector(".desk-arrange");
    const status = desk.querySelector(":scope > [role=status]");
    const cleared = desk.querySelector(".desk-cleared");
    const tiles = [...grid.querySelectorAll(".desk-tile")];
    const title = tile => tile.getAttribute("aria-label");
    const maxRow = Number(grid.dataset.maxRow);
    const elements = new Map(tiles.map(tile => [tile.dataset.job, tile]));
    const allWidths = [3, 4, 6, 8, 9, 12];
    const visibleWidths = () => {
        switch (getComputedStyle(grid).getPropertyValue("--columns").trim()) {
            case "4": return allWidths;
            case "3": return [4, 6, 8, 12];
            case "2": return [6, 12];
            default: return [12];
        }
    };
    const nearest = (values, n) => values.reduce((a, b) => Math.abs(n - a) <= Math.abs(n - b) ? a : b);
    const rows = tile => [...tile.querySelector(".tile-height").options].map(option => Number(option.value));
    const clamp = (n, max) => Math.max(1, Math.min(n, max));
    const item = (tile, entries = layout) => entries.find(entry => entry.JobId === tile.dataset.job);
    const element = entry => elements.get(entry.JobId);
    const stacked = () => widths.length === 1;
    const byCell = (a, b) => (a.Row || maxRow + 1) - (b.Row || maxRow + 1) || a.Column - b.Column;
    const original = JSON.parse(field.defaultValue);
    let layout = original;
    let widths = visibleWidths();
    let selected, drag;

    function heightOf(entry) {
        const tile = element(entry);
        if (!tile) return entry.Height || 1;
        return entry.Height ? Math.max(entry.Height, Number(tile.querySelector(".tile-height").options[0].value))
            : Number(tile.dataset.defaultRows);
    }

    function metrics() {
        const style = getComputedStyle(grid);
        return {
            column: (grid.clientWidth + parseFloat(style.columnGap)) / 12,
            row: parseFloat(style.gridAutoRows) + parseFloat(style.rowGap)
        };
    }

    // Keep the requested cell. Move conflicting widgets down only as far as necessary.
    // Recalculate from the original positions on each drag step, so moving back undoes a push.
    function settle(entries, options, priority) {
        const occupied = [];
        const result = entries.map(entry => ({...entry}));
        const fixed = result.filter(entry => entry.Row && !entry.Removed).sort(byCell);
        if (priority) {
            const index = fixed.indexOf(item(priority, fixed));
            if (index >= 0) fixed.unshift(...fixed.splice(index, 1));
        }
        for (const entry of fixed) {
            const w = nearest(options, entry.Width || 6);
            const h = heightOf(entry);
            const x = clamp(entry.Column, 13 - w);
            entry.Column = x;
            let y = entry.Row;
            for (;;) {
                const hit = occupied.find(box => x < box.right && box.x < x + w && y < box.bottom && box.y < y + h);
                if (!hit) break;
                y = hit.bottom;
            }
            entry.Row = y;
            occupied.push({x, y, right: x + w, bottom: y + h});
        }
        return result;
    }

    // Native grid flow handles new pins. Capture their cells when manual positioning starts.
    function cells() {
        const {column, row} = metrics();
        return layout.map(entry => {
            const tile = element(entry);
            if (!tile || tile.hidden) return entry;
            return {...entry, Column: Math.round(tile.offsetLeft / column) + 1, Row: Math.round(tile.offsetTop / row) + 1};
        });
    }

    function render(entries) {
        // Narrow screens may have to widen a tile. Never save those temporary adjustments.
        const view = stacked() ? entries : settle(entries, widths);
        grid.classList.add("positioned");
        for (const [index, entry] of view.entries()) {
            const tile = element(entry);
            if (!tile) continue;
            tile.hidden = entry.Removed;
            tile.style.order = index;
            tile.dataset.width = entry.Width;
            tile.style.setProperty("--column", entry.Column || "auto");
            tile.style.setProperty("--row", entry.Row || "auto");
            const height = heightOf(entry);
            tile.style.setProperty("--rows", height);
            tile.querySelector(".tile-height").value = height;
            tile.querySelector(".tile-width").value = nearest(widths, entry.Width || 6);
        }
        cleared.hidden = tiles.some(tile => !tile.hidden);
    }

    function apply(entries) {
        if (entries.some(entry => entry.Row > maxRow)) {
            status.textContent = "The grid is full at this position.";
            render(layout);
            return false;
        }
        layout = entries;
        render(layout);
        return true;
    }

    render(layout);
    new ResizeObserver(() => {
        const next = visibleWidths();
        if (next.length === widths.length) return;
        if (drag) finishDrag(false);
        widths = next;
        render(layout);
    }).observe(grid);

    function resized(entries, tile, width, height) {
        const next = entries.map(entry => element(entry) === tile ? {...entry, Width: width, Height: height} : entry);
        return settle(next, allWidths, tile).sort(byCell);
    }

    function size(tile, width, height) {
        apply(resized(layout, tile, width, height));
    }

    function positioned(entries, tile, column, row) {
        const source = item(tile, entries);
        const x = clamp(column, 13 - Math.max(source.Width || 6, nearest(widths, source.Width || 6)));
        const y = clamp(row, maxRow);
        const target = entries.find(entry => !entry.Removed && entry.Column === x && entry.Row === y);
        const next = entries.map(entry => {
            if (entry === source) return {...entry, Column: x, Row: y};
            if (entry === target) return {...entry, Column: source.Column, Row: source.Row};
            return entry;
        });
        return settle(next, allWidths, tile).sort(byCell);
    }

    function place(tile, column, row) {
        if (!apply(positioned(cells(), tile, column, row))) return;
        const entry = item(tile);
        status.textContent = title(tile) + ", column " + entry.Column + ", row " + entry.Row + ".";
        select(null);
    }

    function select(tile) {
        selected = tile;
        for (const current of tiles) {
            const active = current === tile;
            current.classList.toggle("is-selected", active);
            current.querySelector(".tile-move").setAttribute("aria-pressed", active);
            current.querySelector(".move-label").textContent = active ? "Selected" : tile ? "Swap here" : "Move";
        }
    }

    function swapped(a, b) {
        const next = layout.slice();
        const first = item(a);
        const second = item(b);
        const atFirst = {...second, Column: first.Column, Row: first.Row};
        const atSecond = {...first, Column: second.Column, Row: second.Row};
        // Preserve the outer edges of a pair of different widths in the same row.
        if (first.Row && first.Row === second.Row) {
            const right = first.Column > second.Column ? atFirst : atSecond;
            const previous = first.Column > second.Column ? first : second;
            right.Column += (previous.Width || 6) - (right.Width || 6);
        }
        next[layout.indexOf(first)] = atFirst;
        next[layout.indexOf(second)] = atSecond;
        return settle(next, allWidths);
    }

    function swap(a, b) {
        apply(swapped(a, b));
        status.textContent = "Swapped " + title(a) + " and " + title(b) + ".";
        select(null);
    }

    grid.addEventListener("click", event => {
        if (!selected || stacked() || event.target !== grid) return;
        const {column, row} = metrics();
        place(selected, Math.floor(event.offsetX / column) + 1, Math.floor(event.offsetY / row) + 1);
    });

    function moveWithKeys(event, tile) {
        const dx = {ArrowLeft: -1, ArrowRight: 1}[event.key] || 0;
        const dy = {ArrowUp: -1, ArrowDown: 1}[event.key] || 0;
        if (!dx && !dy) return;
        event.preventDefault();
        if (stacked()) {
            const shown = layout.filter(entry => !entry.Removed && element(entry));
            const other = shown[shown.indexOf(item(tile)) + dy];
            if (dy && other) swap(tile, element(other));
        } else {
            const entry = item(tile, cells());
            place(tile, entry.Column + dx, entry.Row + dy);
        }
        tile.scrollIntoView({block: "nearest"});
    }

    function setEditing(editing) {
        desk.classList.toggle("editing", editing);
        for (const tile of tiles) {
            tile.querySelector(".desk-content").inert = editing;
            tile.querySelector(".desk-caption").hidden = !editing;
        }
    }

    arrange.addEventListener("click", event => {
        if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
        event.preventDefault();
        setEditing(true);
        status.textContent = "";
        tiles[0].querySelector(".tile-move").focus({preventScroll: true});
    });

    function cancel() {
        if (drag) finishDrag(false);
        select(null);
        apply(original);
        setEditing(false);
        arrange.focus();
    }

    form.querySelector(".desk-fit").addEventListener("click", () => {
        select(null);
        apply(layout.map(entry => ({...entry, Column: 0, Row: 0})));
        status.textContent = "Widgets arranged automatically.";
    });
    form.querySelector(".desk-cancel").addEventListener("click", cancel);
    form.addEventListener("submit", () => {
        // Store the actual height of placed widgets so their whole footprint is reserved.
        field.value = JSON.stringify(layout.map(entry => entry.Row ? {...entry, Height: heightOf(entry)} : entry));
    });

    for (const tile of tiles) {
        const move = tile.querySelector(".tile-move");
        const resize = tile.querySelector(".tile-resize");
        const height = tile.querySelector(".tile-height");
        const width = tile.querySelector(".tile-width");

        move.addEventListener("keydown", event => moveWithKeys(event, tile));
        move.addEventListener("click", () => {
            if (selected && selected !== tile) swap(selected, tile);
            else select(selected === tile ? null : tile);
        });
        tile.querySelector(".tile-remove").addEventListener("click", () => {
            select(null);
            apply(layout.map(entry => element(entry) === tile ? {...entry, Removed: true} : entry));
            const next = tiles.find(other => !other.hidden);
            status.textContent = title(tile) + " will be unpinned when you save.";
            (next?.querySelector(".tile-move") ?? form.querySelector("button")).focus();
        });
        tile.querySelector(".tile-reset").addEventListener("click", () => size(tile, 0, 0));
        width.addEventListener("change", () => size(tile, Number(width.value), item(tile).Height));
        height.addEventListener("change", () => size(tile, item(tile).Width, Number(height.value)));
        resize.addEventListener("click", () => height.focus());
        resize.addEventListener("keydown", event => {
            const step = {ArrowUp: -1, ArrowDown: 1, ArrowLeft: -1, ArrowRight: 1}[event.key];
            if (!step) return;
            event.preventDefault();
            const vertical = event.key === "ArrowUp" || event.key === "ArrowDown";
            const values = vertical ? rows(tile) : widths;
            const index = values.indexOf(Number(vertical ? height.value : width.value));
            const next = values[index + step];
            if (!next) return;
            if (vertical) size(tile, item(tile).Width, next);
            else size(tile, next, item(tile).Height);
            status.textContent = title(tile) + ", " + width.selectedOptions[0].text + ", " + height.selectedOptions[0].text;
        });
        move.addEventListener("pointerdown", event => startDrag(event, tile, false));
        resize.addEventListener("pointerdown", event => startDrag(event, tile, true));
    }

    function startDrag(event, tile, resizing) {
        if (drag || !event.isPrimary || event.button !== 0) return;
        const handle = event.currentTarget;
        handle.setPointerCapture(event.pointerId);
        const base = resizing || stacked() ? layout : cells();
        drag = {
            handle, tile, resizing, id: event.pointerId, base, initial: item(tile, base),
            x: event.clientX, y: event.clientY, startY: event.pageY, ...metrics(),
            rows: rows(tile), width: Number(tile.querySelector(".tile-width").value),
            height: Number(tile.querySelector(".tile-height").value),
            stack: stacked() && tiles.filter(other => !other.hidden).map(other => ({
                other, top: other.offsetTop, bottom: other.offsetTop + other.offsetHeight
            }))
        };
    }

    grid.addEventListener("pointermove", event => {
        if (!drag || drag.id !== event.pointerId) return;
        drag.dx = event.clientX - drag.x;
        drag.clientY = event.clientY;
        if (!drag.active) {
            if (Math.hypot(drag.dx, drag.clientY - drag.y) < 5) return;
            drag.active = true;
            select(null);
            drag.tile.classList.add(drag.resizing ? "is-resizing" : "is-dragging");
        }
        cancelAnimationFrame(drag.frame);
        preview();
    });

    function preview() {
        const {tile, initial, dx, clientY, base} = drag;
        const dy = clientY + window.scrollY - drag.startY;
        const step = clientY < 65 ? -10 : clientY > window.innerHeight - 40 ? 10 : 0;
        if (step) {
            drag.frame = requestAnimationFrame(() => {
                const before = window.scrollY;
                window.scrollBy(0, step);
                if (before !== window.scrollY) preview();
            });
        }

        if (drag.resizing) {
            const columnSpan = nearest(widths, drag.width + dx / drag.column);
            const rowSpan = nearest(drag.rows, drag.height + dy / drag.row);
            const width = columnSpan === drag.width ? initial.Width : columnSpan;
            const height = rowSpan === drag.height ? initial.Height : rowSpan;
            const previous = item(tile, drag.next || base);
            if (previous.Width === width && previous.Height === height) return;
            drag.next = resized(base, tile, width, height);
        } else if (drag.stack) {
            const y = clientY - grid.getBoundingClientRect().top;
            const target = drag.stack.find(box => box.top <= y && y < box.bottom)?.other;
            if (drag.target === target) return;
            drag.target = target;
            drag.next = target && target !== tile ? swapped(tile, target) : layout;
        } else {
            const column = initial.Column + Math.round(dx / drag.column);
            const row = initial.Row + Math.round(dy / drag.row);
            if (drag.lastColumn === column && drag.lastRow === row) return;
            drag.lastColumn = column;
            drag.lastRow = row;
            drag.next = positioned(base, tile, column, row);
            const entry = item(tile, drag.next);
            tile.querySelector(".move-label").textContent = "Column " + entry.Column + " · Row " + entry.Row;
        }
        render(drag.next);
    }

    function finishDrag(commit) {
        const {tile, handle, active, resizing, id, frame, next} = drag;
        drag = null;
        if (handle.hasPointerCapture(id)) handle.releasePointerCapture(id);
        if (!active) return;

        cancelAnimationFrame(frame);
        tile.classList.remove("is-dragging", "is-resizing");
        tile.querySelector(".move-label").textContent = "Move";
        if (!commit || !next) {
            render(layout);
        } else if (apply(next)) {
            status.textContent = title(tile) + (resizing ? " resized." : " moved.");
        }

        // A completed drag also produces a click on the captured button.
        const suppress = event => event.stopImmediatePropagation();
        handle.addEventListener("click", suppress, {capture: true, once: true});
        setTimeout(() => handle.removeEventListener("click", suppress, true), 0);
    }

    for (const type of ["pointerup", "pointercancel", "lostpointercapture"]) {
        grid.addEventListener(type, event => {
            if (drag?.id === event.pointerId) finishDrag(type === "pointerup");
        });
    }
})();
