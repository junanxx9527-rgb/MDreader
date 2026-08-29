(function () {
    const config = window.MDreaderPreviewConfig || {};
    const mdSources = config.mdSources || {};
    const searchTerm = config.searchTerm || "";
    const searchMatchCase = !!config.searchMatchCase;
    const searchWholeWord = !!config.searchWholeWord;
    const searchUseRegex = !!config.searchUseRegex;
    const activeSearchHit = Number.isFinite(Number(config.activeSearchHit)) ? Number(config.activeSearchHit) : -1;
    const autoScrollSearchHit = !!config.autoScrollSearchHit;
    const previewScrollKey = config.previewScrollKey || "";
    const pendingSelectAllKey = "mdreader-select-all:" + (previewScrollKey || "preview");
    const autoPairing = config.autoPairing !== false;
    const pendingEditBlockId = Number.isFinite(Number(config.pendingEditBlockId)) ? Number(config.pendingEditBlockId) : -1;
    const pendingEditStartLine = Number.isFinite(Number(config.pendingEditStartLine)) ? Number(config.pendingEditStartLine) : -1;

    let activeUnit = null;
    let autosyncTimer = null;
    let finishing = false;
    let pendingSwitchUnit = null;
    let pointerIntent = null;
    let editorSelectionIntent = null;
    let crossBlockSelectionIntent = null;
    let restoreScrollUntil = Date.now() + 2200;
    let suppressScrollMark = false;
    let userMovedScroll = false;
    let scrollSaveTimer = null;
    let blockScrollRestore = false;

    function unitSource(unit) {
        const id = unit ? unit.getAttribute("data-block-id") : "";
        return mdSources[id] || "";
    }

    function sourceSignature(unit) {
        const value = unitSource(unit).replace(/\s+/g, " ").trim();
        return value.length ? value.slice(0, 180) : "";
    }

    function getScrollState() {
        const units = Array.prototype.slice.call(document.querySelectorAll(".md-edit-unit"));
        let anchor = null;
        for (const unit of units) {
            const rect = unit.getBoundingClientRect();
            if (rect.bottom >= 0 && rect.top <= window.innerHeight) {
                anchor = unit;
                break;
            }
        }
        if (!anchor && units.length) anchor = units[0];
        const top = anchor ? anchor.getBoundingClientRect().top : 0;
        return {
            x: Math.max(0, window.scrollX || 0),
            y: Math.max(0, window.scrollY || 0),
            id: anchor ? anchor.getAttribute("data-block-id") : "",
            line: anchor ? anchor.getAttribute("data-start-line") : "",
            top: top,
            kind: anchor ? anchor.getAttribute("data-kind") : "",
            source: anchor ? sourceSignature(anchor) : ""
        };
    }

    function writeScrollState(key, state) {
        if (!key || !window.sessionStorage) return;
        try {
            sessionStorage.setItem(key, JSON.stringify(state));
        } catch (e) {
        }
    }

    function saveScrollState(extraKey) {
        const state = getScrollState();
        writeScrollState(previewScrollKey, state);
        if (extraKey && extraKey !== previewScrollKey) writeScrollState(extraKey, state);
        return true;
    }

    window.MDreaderSaveScrollState = saveScrollState;

    function findUnitByAttr(name, value) {
        const units = document.querySelectorAll(".md-edit-unit");
        const expected = String(value);
        for (const unit of units) {
            if (unit.getAttribute(name) === expected) return unit;
        }
        return null;
    }

    function findUnitBySource(state) {
        if (!state || !state.source) return null;
        const units = document.querySelectorAll(".md-edit-unit");
        for (const unit of units) {
            if (state.kind && unit.getAttribute("data-kind") !== state.kind) continue;
            if (sourceSignature(unit) === state.source) return unit;
        }
        return null;
    }

    function findUnitNearLine(value) {
        const line = Number(value);
        if (!Number.isFinite(line)) return null;
        let best = null;
        let bestDistance = Number.MAX_VALUE;
        const units = document.querySelectorAll(".md-edit-unit");
        for (const unit of units) {
            const start = Number(unit.getAttribute("data-start-line"));
            if (!Number.isFinite(start)) continue;
            const distance = Math.abs(start - line);
            if (distance < bestDistance) {
                best = unit;
                bestDistance = distance;
            }
        }
        return best;
    }

    function unitStartLine(unit) {
        return unit ? (unit.getAttribute("data-start-line") || "-1") : "-1";
    }

    function switchCommandFor(unit) {
        return "switch:" + (unit ? (unit.getAttribute("data-block-id") || "-1") : "-1") + ":" + unitStartLine(unit);
    }

    function eventCanOpenEditor(event) {
        const target = event.target;
        if (!target || !target.closest) return false;
        if (target.closest("textarea,.copy-code,.image-lightbox,.md-table-plus,.md-table-resizer,.md-table-move-handle,.md-table-move-indicator,a,iframe,audio,video,button,input,select") || target.closest(".md-kind-table th,.md-kind-table td") || target.tagName === "IMG") return false;
        return true;
    }

    function rememberSwitchTargetFromEvent(event) {
        if (!eventCanOpenEditor(event)) return;
        const unit = event.target.closest(".md-edit-unit");
        if (unit && activeUnit && activeUnit !== unit) {
            pendingSwitchUnit = unit;
            storePendingCaretFromEvent(unit, event);
        }
    }

    function hasTextSelection() {
        const selection = window.getSelection ? window.getSelection() : null;
        return !!(selection && !selection.isCollapsed && String(selection.toString() || "").length > 0);
    }

    function clearPointerIntent() {
        pointerIntent = null;
    }

    function beginPointerIntent(event) {
        rememberSwitchTargetFromEvent(event);
        if (!eventCanOpenEditor(event) || event.button !== 0) {
            clearPointerIntent();
            return;
        }
        const unit = event.target.closest(".md-edit-unit");
        pointerIntent = unit ? { unit: unit, x: event.clientX || 0, y: event.clientY || 0, moved: false } : null;
    }

    function updatePointerIntent(event) {
        if (!pointerIntent) return;
        const dx = Math.abs((event.clientX || 0) - pointerIntent.x);
        const dy = Math.abs((event.clientY || 0) - pointerIntent.y);
        if (dx > 3 || dy > 3) pointerIntent.moved = true;
    }

    function finishPointerIntent(event) {
        if (!pointerIntent) return;
        updatePointerIntent(event);
        const intent = pointerIntent;
        clearPointerIntent();
        if (intent.moved || !intent.unit || !intent.unit.isConnected) return;
        setTimeout(function () {
            if (hasTextSelection()) return;
            openUnit(intent.unit, { x: event.clientX || intent.x, y: event.clientY || intent.y });
        }, 0);
    }

    function caretPointFromViewport(x, y) {
        if (document.caretPositionFromPoint) {
            const position = document.caretPositionFromPoint(x, y);
            if (position) return { node: position.offsetNode, offset: position.offset };
        }
        if (document.caretRangeFromPoint) {
            const range = document.caretRangeFromPoint(x, y);
            if (range) return { node: range.startContainer, offset: range.startOffset };
        }
        return null;
    }

    function setSelectionFromPoints(startX, startY, endX, endY) {
        const start = caretPointFromViewport(startX, startY);
        const end = caretPointFromViewport(endX, endY);
        const selection = window.getSelection ? window.getSelection() : null;
        const page = document.querySelector(".page");
        if (!start || !end || !selection || !page || !page.contains(start.node) || !page.contains(end.node)) return false;
        selection.removeAllRanges();
        if (selection.setBaseAndExtent) {
            selection.setBaseAndExtent(start.node, start.offset, end.node, end.offset);
        } else {
            const range = document.createRange();
            range.setStart(start.node, start.offset);
            range.setEnd(end.node, end.offset);
            selection.addRange(range);
        }
        return !selection.isCollapsed;
    }

    function beginEditorSelectionIntent(event) {
        if (event.button !== 0) return;
        const textarea = event.currentTarget;
        const unit = textarea ? textarea.closest(".md-edit-unit") : null;
        if (!textarea || !unit) return;
        editorSelectionIntent = {
            unit: unit,
            textarea: textarea,
            pointerId: event.pointerId,
            x: event.clientX || 0,
            y: event.clientY || 0,
            renderedHtml: textarea.__renderedHtml || "",
            renderedSource: textarea.__renderedSource || ""
        };
    }

    function restoreEditingUnitForSelection(intent) {
        const unit = intent ? intent.unit : null;
        const textarea = intent ? intent.textarea : null;
        if (!unit || !textarea || !unit.isConnected || !textarea.isConnected) return false;
        const id = textarea.getAttribute("data-block-id") || unit.getAttribute("data-block-id") || "-1";
        const value = textarea.value || "";
        clearTimeout(autosyncTimer);
        mdSources[id] = value;
        send("autosync", id, value);
        activeUnit = null;
        pendingSwitchUnit = null;
        finishing = false;
        unit.classList.remove("editing", "render-pending");
        unit.style.minHeight = "";
        unit.removeAttribute("data-edit-min-height");
        unit.innerHTML = "";
        if (value === intent.renderedSource && intent.renderedHtml) {
            unit.innerHTML = intent.renderedHtml;
        } else {
            const source = document.createElement("div");
            source.className = "md-selection-source";
            source.textContent = value;
            unit.appendChild(source);
        }
        setupInteractiveTables();
        return true;
    }

    function updateEditorSelectionIntent(event) {
        if (crossBlockSelectionIntent) {
            setSelectionFromPoints(crossBlockSelectionIntent.x, crossBlockSelectionIntent.y, event.clientX || 0, event.clientY || 0);
            return;
        }
        const intent = editorSelectionIntent;
        if (!intent || event.pointerId !== intent.pointerId) return;
        const dx = Math.abs((event.clientX || 0) - intent.x);
        const dy = Math.abs((event.clientY || 0) - intent.y);
        if (dx <= 3 && dy <= 3) return;
        const rect = intent.textarea.getBoundingClientRect();
        const outside = event.clientX < rect.left || event.clientX > rect.right || event.clientY < rect.top || event.clientY > rect.bottom;
        if (!outside || !restoreEditingUnitForSelection(intent)) return;
        const page = document.querySelector(".page");
        try { if (page) page.setPointerCapture(event.pointerId); } catch (e) { }
        crossBlockSelectionIntent = { pointerId: event.pointerId, x: intent.x, y: intent.y };
        editorSelectionIntent = null;
        setSelectionFromPoints(crossBlockSelectionIntent.x, crossBlockSelectionIntent.y, event.clientX || 0, event.clientY || 0);
        event.preventDefault();
    }

    function finishEditorSelectionIntent(event) {
        editorSelectionIntent = null;
        if (!crossBlockSelectionIntent || event.pointerId !== crossBlockSelectionIntent.pointerId) return;
        setSelectionFromPoints(crossBlockSelectionIntent.x, crossBlockSelectionIntent.y, event.clientX || 0, event.clientY || 0);
        const page = document.querySelector(".page");
        try { if (page) page.releasePointerCapture(event.pointerId); } catch (e) { }
        crossBlockSelectionIntent = null;
    }

    function programmaticScrollTo(x, y) {
        suppressScrollMark = true;
        window.scrollTo(Math.max(0, Number(x) || 0), Math.max(0, Number(y) || 0));
        setTimeout(function () {
            suppressScrollMark = false;
        }, 0);
    }

    function restoreScrollState() {
        if (blockScrollRestore || autoScrollSearchHit || !previewScrollKey || !window.sessionStorage) return false;
        let state = null;
        try {
            state = JSON.parse(sessionStorage.getItem(previewScrollKey) || "null");
        } catch (e) {
            state = null;
        }
        if (!state) return false;

        let target = null;
        if (state.line !== undefined && state.line !== null && state.line !== "") target = findUnitByAttr("data-start-line", state.line);
        if (target && state.source && sourceSignature(target) !== state.source) target = null;
        if (!target) target = findUnitBySource(state);
        if (!target && state.id !== undefined && state.id !== null && state.id !== "") {
            target = findUnitByAttr("data-block-id", state.id);
            if (target && state.source && sourceSignature(target) !== state.source) target = null;
        }
        if (!target) target = findUnitNearLine(state.line);

        if (target) {
            const currentTop = target.getBoundingClientRect().top;
            const targetTop = Number(state.top) || 0;
            programmaticScrollTo(state.x, Math.max(0, window.scrollY + currentTop - targetTop));
            return true;
        }
        if (Number.isFinite(Number(state.y))) {
            programmaticScrollTo(state.x, Number(state.y));
            return true;
        }
        return false;
    }

    function scheduleScrollStateSave() {
        if (scrollSaveTimer) return;
        scrollSaveTimer = setTimeout(function () {
            scrollSaveTimer = null;
            saveScrollState();
        }, 120);
    }

    function markUserScroll() {
        if (!suppressScrollMark) userMovedScroll = true;
    }

    function scheduleRestoreScroll() {
        if (userMovedScroll || Date.now() > restoreScrollUntil) return;
        requestAnimationFrame(function () {
            restoreScrollState();
        });
    }

    function saveAfterProgrammaticScroll() {
        setTimeout(saveScrollState, 80);
        setTimeout(saveScrollState, 260);
        setTimeout(saveScrollState, 620);
    }

    function send(kind, id, value) {
        saveScrollState();
        if (window.chrome && chrome.webview) {
            chrome.webview.postMessage(kind + "|" + id + "|" + encodeURIComponent(value || ""));
        }
    }

    const tableResizeMinWidth = 72;
    const tableResizeMinHeight = 38;
    const tableControlThreshold = 20;
    let activeTableResize = null;
    let activeTableMove = null;
    let activeTableCell = null;
    let activeTableSelectionUnit = null;
    let activeTablePan = null;
    let tablePanSuppressUntil = 0;
    const pendingTableOperationKey = previewScrollKey + ":pending-table-operation";

    function tableStorageKey(unit) {
        return previewScrollKey + ":table-widths:" + unitStartLine(unit) + ":" + sourceSignature(unit);
    }

    function tableRowStorageKey(unit) {
        return previewScrollKey + ":table-heights:" + unitStartLine(unit) + ":" + sourceSignature(unit);
    }

    function tableColumnCount(table) {
        if (!table || !table.rows || !table.rows.length) return 0;
        return table.rows[0].cells.length;
    }

    function loadTableWidths(unit, count) {
        if (!window.sessionStorage || count <= 0) return null;
        try {
            const raw = sessionStorage.getItem(tableStorageKey(unit));
            if (!raw) return null;
            const parsed = JSON.parse(raw);
            if (!Array.isArray(parsed) || parsed.length !== count) return null;
            return parsed.map(function (value) { return Math.max(tableResizeMinWidth, Number(value) || tableResizeMinWidth); });
        } catch (e) {
            return null;
        }
    }

    function saveTableWidths(unit, widths) {
        if (!window.sessionStorage || !unit || !widths || !widths.length) return;
        try {
            sessionStorage.setItem(tableStorageKey(unit), JSON.stringify(widths.map(function (value) { return Math.round(value); })));
        } catch (e) {
        }
    }

    function loadTableRowHeights(unit, count) {
        if (!window.sessionStorage || count <= 0) return null;
        try {
            const raw = sessionStorage.getItem(tableRowStorageKey(unit));
            if (!raw) return null;
            const parsed = JSON.parse(raw);
            if (!Array.isArray(parsed) || parsed.length !== count) return null;
            return parsed.map(function (value) { return Math.max(tableResizeMinHeight, Number(value) || tableResizeMinHeight); });
        } catch (e) {
            return null;
        }
    }

    function saveTableRowHeights(unit, heights) {
        if (!window.sessionStorage || !unit || !heights || !heights.length) return;
        try {
            sessionStorage.setItem(tableRowStorageKey(unit), JSON.stringify(heights.map(function (value) { return Math.round(value); })));
        } catch (e) {
        }
    }

    function currentTableWidths(table) {
        const count = tableColumnCount(table);
        const widths = [];
        const group = table.querySelector("colgroup");
        if (group && group.children.length === count) {
            for (let i = 0; i < count; i++) {
                const width = parseFloat(group.children[i].style.width);
                widths.push(Math.max(tableResizeMinWidth, width || tableResizeMinWidth));
            }
            return widths;
        }
        const row = table.rows && table.rows.length ? table.rows[0] : null;
        for (let i = 0; i < count; i++) {
            const cell = row && row.cells[i] ? row.cells[i] : null;
            widths.push(Math.max(tableResizeMinWidth, cell ? cell.getBoundingClientRect().width : tableResizeMinWidth));
        }
        return widths;
    }

    function currentTableRowHeights(table) {
        const heights = [];
        if (!table || !table.rows) return heights;
        for (let i = 0; i < table.rows.length; i++) {
            const row = table.rows[i];
            const height = parseFloat(row.style.height) || row.getBoundingClientRect().height;
            heights.push(Math.max(tableResizeMinHeight, height || tableResizeMinHeight));
        }
        return heights;
    }

    function ensureTableColGroup(table, count) {
        let group = table.querySelector("colgroup");
        if (!group || group.children.length !== count) {
            if (group) group.remove();
            group = document.createElement("colgroup");
            for (let i = 0; i < count; i++) group.appendChild(document.createElement("col"));
            table.insertBefore(group, table.firstChild);
        }
        return group;
    }

    function applyTableWidths(unit, table, widths) {
        const count = tableColumnCount(table);
        if (!count || !widths || widths.length !== count) return;
        const group = ensureTableColGroup(table, count);
        let total = 0;
        for (let i = 0; i < count; i++) {
            const width = Math.max(tableResizeMinWidth, Number(widths[i]) || tableResizeMinWidth);
            group.children[i].style.width = Math.round(width) + "px";
            total += width;
        }
        const wrap = table.closest(".table-wrap");
        const minimum = wrap ? wrap.clientWidth : 0;
        table.style.tableLayout = "fixed";
        table.style.width = Math.max(total, minimum) + "px";
        positionTableResizers(unit);
    }

    function applyTableRowHeights(unit, table, heights) {
        if (!table || !heights || heights.length !== table.rows.length) return;
        for (let i = 0; i < table.rows.length; i++) {
            table.rows[i].style.height = Math.max(tableResizeMinHeight, Number(heights[i]) || tableResizeMinHeight) + "px";
        }
        positionTableResizers(unit);
    }

    function savePendingTableOperation(unit, command) {
        if (!unit || !command || !window.sessionStorage) return false;
        try {
            sessionStorage.setItem(pendingTableOperationKey, JSON.stringify({
                command: command,
                blockId: unit.getAttribute("data-block-id") || "",
                startLine: unitStartLine(unit)
            }));
            return true;
        } catch (e) {
            return false;
        }
    }

    function sendTableOperation(unit, command, valueOverride, skipCellCommit) {
        if (!unit) return;
        if (!skipCellCommit && command.indexOf("tablecell:") !== 0 && activeTableCell && activeTableCell.unit === unit) {
            const changed = plainTableCellText(activeTableCell.cell) !== activeTableCell.originalText;
            if (changed && savePendingTableOperation(unit, command)) {
                finishTableCellEdit(true);
                return;
            }
        }
        const id = unit.getAttribute("data-block-id") || "-1";
        send(command, id, valueOverride == null ? unitSource(unit) : valueOverride);
    }

    function resumePendingTableOperation() {
        if (!window.sessionStorage) return;
        let pending = null;
        try {
            const raw = sessionStorage.getItem(pendingTableOperationKey);
            if (raw) pending = JSON.parse(raw);
            sessionStorage.removeItem(pendingTableOperationKey);
        } catch (e) {
            pending = null;
        }
        if (!pending || !pending.command) return;
        let unit = findUnitByAttr("data-start-line", pending.startLine);
        if (!unit || !unit.classList.contains("md-kind-table")) unit = findUnitByAttr("data-block-id", pending.blockId);
        if (!unit || !unit.classList.contains("md-kind-table")) return;
        setTimeout(function () { sendTableOperation(unit, pending.command, null, true); }, 0);
    }

    function makeTablePlus(unit, className, title, commandFactory) {
        const button = document.createElement("button");
        button.type = "button";
        button.className = "md-table-plus " + className;
        button.textContent = "+";
        button.title = title;
        const run = function (event) {
            event.preventDefault();
            event.stopPropagation();
            if (button.__mdreaderAddBusy) return;
            const table = unit.querySelector("table");
            if (!table) return;
            button.__mdreaderAddBusy = true;
            button.classList.add("is-active");
            sendTableOperation(unit, commandFactory(table));
            setTimeout(function () {
                button.__mdreaderAddBusy = false;
                button.classList.remove("is-active");
            }, 450);
        };
        button.addEventListener("pointerdown", function (event) { event.stopPropagation(); }, true);
        button.addEventListener("click", run, true);
        return button;
    }

    function setupTableControls(unit) {
        if (unit.querySelector(":scope > .md-table-controls")) return;
        const controls = document.createElement("div");
        controls.className = "md-table-controls";
        controls.appendChild(makeTablePlus(unit, "md-table-plus-bottom", "在表格底部添加一行", function () { return "tableappendrow"; }));
        controls.appendChild(makeTablePlus(unit, "md-table-plus-right", "在表格右侧添加一列", function () { return "tableappendcolumn"; }));
        unit.appendChild(controls);
    }
    function plainTableCellText(cell) {
        return String(cell ? (cell.innerText || cell.textContent || "") : "").replace(/\r?\n/g, " ").trim();
    }

    function placeCaretInTableCell(cell, event) {
        if (!cell || !window.getSelection) return;
        const selection = window.getSelection();
        let range = null;
        if (document.caretPositionFromPoint) {
            const position = document.caretPositionFromPoint(event.clientX || 0, event.clientY || 0);
            if (position) {
                range = document.createRange();
                range.setStart(position.offsetNode, position.offset);
            }
        } else if (document.caretRangeFromPoint) {
            range = document.caretRangeFromPoint(event.clientX || 0, event.clientY || 0);
        }
        if (!range || !cell.contains(range.startContainer)) {
            range = document.createRange();
            range.selectNodeContents(cell);
            range.collapse(false);
        }
        selection.removeAllRanges();
        selection.addRange(range);
    }

    function finishTableCellEdit(commit) {
        if (!activeTableCell) return false;
        const state = activeTableCell;
        activeTableCell = null;
        const cell = state.cell;
        cell.removeAttribute("contenteditable");
        cell.classList.remove("md-table-cell-editing");
        if (!commit) {
            cell.textContent = state.originalText;
            return false;
        }
        const next = plainTableCellText(cell);
        if (next === state.originalText) return false;
        sendTableOperation(state.unit, "tablecell:" + state.row + ":" + state.column, next);
        return true;
    }

    function beginTableCellEdit(event) {
        if (Date.now() < tablePanSuppressUntil) {
            event.preventDefault();
            event.stopPropagation();
            return;
        }
        const cell = event.currentTarget;
        const unit = cell.closest(".md-kind-table");
        const table = unit ? unit.querySelector("table") : null;
        if (!unit || !table) return;
        event.preventDefault();
        event.stopPropagation();
        clearOtherTableSelections(null);
        clearTableSelection(unit);
        if (activeTableCell && activeTableCell.cell !== cell) finishTableCellEdit(true);
        const row = Number(cell.dataset.tableRow);
        const column = Number(cell.dataset.tableColumn);
        if (!Number.isFinite(row) || !Number.isFinite(column)) return;
        activeTableCell = { unit: unit, cell: cell, row: row, column: column, originalText: plainTableCellText(cell) };
        cell.setAttribute("contenteditable", "true");
        cell.classList.add("md-table-cell-editing");
        cell.focus({ preventScroll: true });
        placeCaretInTableCell(cell, event);
    }

    function setupTableCellEditors(unit, table) {
        if (!table || !table.rows) return;
        for (let r = 0; r < table.rows.length; r++) {
            const row = table.rows[r];
            for (let c = 0; c < row.cells.length; c++) {
                const cell = row.cells[c];
                cell.dataset.tableRow = String(r);
                cell.dataset.tableColumn = String(c);
                if (cell.__mdreaderCellEditorHooked) continue;
                cell.__mdreaderCellEditorHooked = true;
                cell.addEventListener("click", beginTableCellEdit, true);
                cell.addEventListener("keydown", function (event) {
                    if (!activeTableCell || activeTableCell.cell !== event.currentTarget) return;
                    if (event.key === "Enter") {
                        event.preventDefault();
                        finishTableCellEdit(true);
                    } else if (event.key === "Escape") {
                        event.preventDefault();
                        finishTableCellEdit(false);
                    }
                }, true);
                cell.addEventListener("blur", function (event) {
                    if (activeTableCell && activeTableCell.cell === event.currentTarget) finishTableCellEdit(true);
                }, true);
            }
        }
    }
    function makeTableMoveHandle(type, title) {
        const handle = document.createElement("button");
        handle.type = "button";
        handle.className = "md-table-move-handle md-table-" + type + "-mover";
        handle.title = title;
        handle.addEventListener("pointerdown", beginTableMove, true);
        return handle;
    }

    function setupTableMoveHandles(unit, table) {
        let layer = unit.querySelector(":scope > .md-table-movers");
        if (!layer) {
            layer = document.createElement("div");
            layer.className = "md-table-movers";
            unit.appendChild(layer);
        }
        const columnCount = tableColumnCount(table);
        const rowCount = table.rows ? table.rows.length : 0;
        const expected = columnCount + Math.max(0, rowCount - 1);
        while (layer.children.length < expected) layer.appendChild(makeTableMoveHandle("column", "拖动移动列"));
        while (layer.children.length > expected) layer.removeChild(layer.lastChild);
        for (let i = 0; i < layer.children.length; i++) {
            const handle = layer.children[i];
            handle.className = "md-table-move-handle";
            if (i < columnCount) {
                handle.classList.add("md-table-column-mover");
                handle.dataset.moveType = "column";
                handle.dataset.index = String(i);
                handle.title = "拖动移动列";
            } else {
                handle.classList.add("md-table-row-mover");
                handle.dataset.moveType = "row";
                handle.dataset.index = String(i - columnCount + 1);
                handle.title = "拖动移动行";
            }
        }
        positionTableMoveHandles(unit);
    }

    function tableSelectionState(unit) {
        if (!unit.__mdreaderTableSelection) unit.__mdreaderTableSelection = { type: "", rows: new Set(), columns: new Set(), last: null };
        return unit.__mdreaderTableSelection;
    }

    function clearTableSelection(unit) {
        if (!unit || !unit.__mdreaderTableSelection) return;
        unit.__mdreaderTableSelection.type = "";
        unit.__mdreaderTableSelection.rows.clear();
        unit.__mdreaderTableSelection.columns.clear();
        unit.__mdreaderTableSelection.last = null;
        applyTableSelection(unit);
        if (activeTableSelectionUnit === unit) activeTableSelectionUnit = null;
    }

    function clearOtherTableSelections(unit) {
        const units = document.querySelectorAll(".md-kind-table");
        for (const item of units) {
            if (item !== unit) clearTableSelection(item);
        }
    }

    function applyTableSelection(unit) {
        const table = unit ? unit.querySelector("table") : null;
        if (!unit || !table) return;
        const state = tableSelectionState(unit);
        const selectedCells = unit.querySelectorAll("th.md-table-row-selected,td.md-table-row-selected,th.md-table-column-selected,td.md-table-column-selected");
        for (const cell of selectedCells) cell.classList.remove("md-table-row-selected", "md-table-column-selected");
        const selectedHandles = unit.querySelectorAll(".md-table-move-handle.is-selected");
        for (const handle of selectedHandles) handle.classList.remove("is-selected");

        if (state.type === "row") {
            for (const rowIndex of state.rows) {
                const row = table.rows && table.rows[rowIndex];
                if (!row) continue;
                for (let c = 0; c < row.cells.length; c++) row.cells[c].classList.add("md-table-row-selected");
                const handle = unit.querySelector('.md-table-row-mover[data-index="' + rowIndex + '"]');
                if (handle) handle.classList.add("is-selected", "is-visible");
            }
        } else if (state.type === "column") {
            for (const columnIndex of state.columns) {
                for (let r = 0; table.rows && r < table.rows.length; r++) {
                    if (table.rows[r].cells[columnIndex]) table.rows[r].cells[columnIndex].classList.add("md-table-column-selected");
                }
                const handle = unit.querySelector('.md-table-column-mover[data-index="' + columnIndex + '"]');
                if (handle) handle.classList.add("is-selected", "is-visible");
            }
        }
    }

    function selectTableAxis(unit, type, index, event) {
        if (!unit || (type !== "row" && type !== "column") || !Number.isFinite(index)) return;
        clearOtherTableSelections(unit);
        const state = tableSelectionState(unit);
        const set = type === "row" ? state.rows : state.columns;
        const other = type === "row" ? state.columns : state.rows;
        if (!event.ctrlKey && !event.metaKey && state.type !== type) {
            state.rows.clear();
            state.columns.clear();
        }
        if (!event.ctrlKey && !event.metaKey && state.type === type && !event.shiftKey) set.clear();
        if (event.shiftKey && state.last && state.last.type === type) {
            const start = Math.min(state.last.index, index);
            const end = Math.max(state.last.index, index);
            if (!event.ctrlKey && !event.metaKey) set.clear();
            for (let i = start; i <= end; i++) set.add(i);
        } else if ((event.ctrlKey || event.metaKey) && set.has(index)) {
            set.delete(index);
        } else {
            set.add(index);
        }
        other.clear();
        state.type = set.size > 0 ? type : "";
        state.last = { type: type, index: index };
        activeTableSelectionUnit = state.type ? unit : null;
        applyTableSelection(unit);
    }

    function selectedTableIndexes(unit, type) {
        if (!unit || !unit.__mdreaderTableSelection || unit.__mdreaderTableSelection.type !== type) return [];
        const set = type === "row" ? unit.__mdreaderTableSelection.rows : unit.__mdreaderTableSelection.columns;
        return Array.from(set).filter(function (value) { return Number.isFinite(value); }).sort(function (a, b) { return a - b; });
    }

    function deleteSelectedTableAxis(event) {
        const unit = activeTableSelectionUnit;
        if (!unit || !unit.isConnected || !unit.__mdreaderTableSelection) return false;
        const type = unit.__mdreaderTableSelection.type;
        if (type !== "row" && type !== "column") return false;
        const indexes = selectedTableIndexes(unit, type);
        if (!indexes.length) return false;
        event.preventDefault();
        event.stopPropagation();
        sendTableOperation(unit, (type === "row" ? "tabledeleterows:" : "tabledeletecolumns:") + indexes.join(","));
        clearTableSelection(unit);
        return true;
    }

    function tableMoveIndicator(unit) {
        let indicator = unit.querySelector(":scope > .md-table-move-indicator");
        if (!indicator) {
            indicator = document.createElement("div");
            indicator.className = "md-table-move-indicator";
            unit.appendChild(indicator);
        }
        return indicator;
    }

    function hideTableMoveIndicator(unit) {
        const indicator = unit ? unit.querySelector(":scope > .md-table-move-indicator") : null;
        if (indicator) indicator.className = "md-table-move-indicator";
    }

    function positionTableMoveHandles(unit) {
        if (!unit || !unit.isConnected) return;
        const table = unit.querySelector("table");
        const layer = unit.querySelector(":scope > .md-table-movers");
        if (!table || !layer) return;
        const unitRect = unit.getBoundingClientRect();
        const firstRow = table.rows && table.rows.length ? table.rows[0] : null;
        let index = 0;
        if (firstRow) {
            for (let c = 0; c < firstRow.cells.length && index < layer.children.length; c++, index++) {
                const cellRect = firstRow.cells[c].getBoundingClientRect();
                const handle = layer.children[index];
                handle.dataset.index = String(c);
                handle.style.left = (cellRect.left - unitRect.left + cellRect.width / 2 - 20) + "px";
                handle.style.top = (cellRect.top - unitRect.top - 30) + "px";
                handle.style.width = "40px";
                handle.style.height = "24px";
            }
        }
        if (table.rows) {
            for (let r = 1; r < table.rows.length && index < layer.children.length; r++, index++) {
                const rowRect = table.rows[r].getBoundingClientRect();
                const handle = layer.children[index];
                handle.dataset.index = String(r);
                handle.style.left = (rowRect.left - unitRect.left - 30) + "px";
                handle.style.top = (rowRect.top - unitRect.top + rowRect.height / 2 - 20) + "px";
                handle.style.width = "24px";
                handle.style.height = "40px";
            }
        }
    }

    function columnInsertionIndex(table, clientX) {
        const firstRow = table.rows && table.rows.length ? table.rows[0] : null;
        if (!firstRow || !firstRow.cells.length) return 0;
        for (let i = 0; i < firstRow.cells.length; i++) {
            const rect = firstRow.cells[i].getBoundingClientRect();
            if (clientX < rect.left + rect.width / 2) return i;
        }
        return firstRow.cells.length;
    }

    function rowInsertionIndex(table, clientY) {
        if (!table.rows || table.rows.length <= 1) return 1;
        for (let r = 1; r < table.rows.length; r++) {
            const rect = table.rows[r].getBoundingClientRect();
            if (clientY < rect.top + rect.height / 2) return r;
        }
        return table.rows.length;
    }

    function showTableMoveIndicator(unit, table, type, index) {
        const indicator = tableMoveIndicator(unit);
        const unitRect = unit.getBoundingClientRect();
        const tableRect = table.getBoundingClientRect();
        indicator.className = "md-table-move-indicator is-visible md-table-move-" + type;
        if (type === "column") {
            const firstRow = table.rows && table.rows.length ? table.rows[0] : null;
            let x = tableRect.right;
            if (firstRow && firstRow.cells.length) {
                if (index <= 0) x = firstRow.cells[0].getBoundingClientRect().left;
                else if (index >= firstRow.cells.length) x = firstRow.cells[firstRow.cells.length - 1].getBoundingClientRect().right;
                else x = firstRow.cells[index].getBoundingClientRect().left;
            }
            indicator.style.left = (x - unitRect.left - 1) + "px";
            indicator.style.top = (tableRect.top - unitRect.top) + "px";
            indicator.style.width = "2px";
            indicator.style.height = tableRect.height + "px";
        } else {
            let y = tableRect.bottom;
            if (table.rows && table.rows.length > 1) {
                if (index <= 1) y = table.rows[1].getBoundingClientRect().top;
                else if (index >= table.rows.length) y = table.rows[table.rows.length - 1].getBoundingClientRect().bottom;
                else y = table.rows[index].getBoundingClientRect().top;
            }
            indicator.style.left = (tableRect.left - unitRect.left) + "px";
            indicator.style.top = (y - unitRect.top - 1) + "px";
            indicator.style.width = tableRect.width + "px";
            indicator.style.height = "2px";
        }
    }

    function beginTableMove(event) {
        event.preventDefault();
        event.stopPropagation();
        const handle = event.currentTarget;
        const unit = handle.closest(".md-kind-table");
        const table = unit ? unit.querySelector("table") : null;
        if (!unit || !table) return;
        const type = handle.dataset.moveType;
        const index = Number(handle.dataset.index);
        if ((type !== "row" && type !== "column") || !Number.isFinite(index)) return;
        activeTableMove = { type: type, unit: unit, table: table, from: index, to: index, handle: handle, startX: event.clientX || 0, startY: event.clientY || 0, moved: false, selectEvent: { ctrlKey: event.ctrlKey || event.metaKey, metaKey: event.metaKey, shiftKey: event.shiftKey } };
        handle.classList.add("is-visible", "is-active");
        try { handle.setPointerCapture(event.pointerId); } catch (e) { }
    }

    function updateTableMove(event) {
        if (!activeTableMove) return;
        event.preventDefault();
        const state = activeTableMove;
        const dx = Math.abs((event.clientX || 0) - state.startX);
        const dy = Math.abs((event.clientY || 0) - state.startY);
        if (!state.moved && Math.max(dx, dy) < 4) return;
        if (!state.moved) {
            state.moved = true;
            document.body.classList.add("md-table-moving", state.type === "row" ? "md-table-row-moving" : "md-table-column-moving");
        }
        positionTableMoveHandles(state.unit);
        if (state.type === "column") state.to = columnInsertionIndex(state.table, event.clientX || 0);
        else state.to = rowInsertionIndex(state.table, event.clientY || 0);
        showTableMoveIndicator(state.unit, state.table, state.type, state.to);
    }

    function finishTableMove(event) {
        if (!activeTableMove) return;
        event.preventDefault();
        const state = activeTableMove;
        const from = state.from;
        const to = state.to;
        if (state.handle) state.handle.classList.remove("is-active");
        hideTableMoveIndicator(state.unit);
        activeTableMove = null;
        document.body.classList.remove("md-table-moving", "md-table-row-moving", "md-table-column-moving");
        if (!state.moved) {
            selectTableAxis(state.unit, state.type, state.from, state.selectEvent || event);
            return;
        }
        if (Number.isFinite(from) && Number.isFinite(to) && to !== from && to !== from + 1) {
            sendTableOperation(state.unit, (state.type === "column" ? "tablemovecolumn:" : "tablemoverow:") + from + ":" + to);
        }
    }
    function makeTableResizer(className, title) {
        const handle = document.createElement("button");
        handle.type = "button";
        handle.className = "md-table-resizer " + className;
        handle.title = title;
        handle.addEventListener("pointerdown", beginTableResize, true);
        return handle;
    }

    function setupTableResizers(unit, table) {
        let layer = unit.querySelector(":scope > .md-table-resizers");
        if (!layer) {
            layer = document.createElement("div");
            layer.className = "md-table-resizers";
            unit.appendChild(layer);
        }
        const columnCount = tableColumnCount(table);
        const rowCount = table.rows ? table.rows.length : 0;
        const expected = Math.max(0, columnCount - 1) + Math.max(0, rowCount - 1);
        while (layer.children.length < expected) layer.appendChild(makeTableResizer("md-table-col-resizer", "拖动调整列宽"));
        while (layer.children.length > expected) layer.removeChild(layer.lastChild);
        for (let i = 0; i < layer.children.length; i++) {
            const handle = layer.children[i];
            handle.className = "md-table-resizer";
            if (i < columnCount - 1) {
                handle.classList.add("md-table-col-resizer");
                handle.title = "拖动调整列宽";
            } else {
                handle.classList.add("md-table-row-resizer");
                handle.title = "拖动调整行高";
            }
        }
        positionTableResizers(unit);
    }

    function hideTableControls(unit) {
        if (!unit) return;
        const visible = unit.querySelectorAll(".md-table-plus.is-visible,.md-table-resizer.is-visible,.md-table-move-handle.is-visible");
        for (const item of visible) item.classList.remove("is-visible");
    }

    function showOnlyTableControl(unit, target) {
        if (!unit) return;
        const controls = unit.querySelectorAll(".md-table-plus,.md-table-resizer,.md-table-move-handle");
        for (const item of controls) {
            if (item === target) item.classList.add("is-visible");
            else item.classList.remove("is-visible");
        }
    }

    function positionTableControls(unit) {
        const table = unit ? unit.querySelector("table") : null;
        if (!unit || !table) return;
        const unitRect = unit.getBoundingClientRect();
        const wrap = table.closest(".table-wrap");
        const wrapRect = wrap ? wrap.getBoundingClientRect() : table.getBoundingClientRect();
        const bottom = unit.querySelector(".md-table-plus-bottom");
        const right = unit.querySelector(".md-table-plus-right");
        const band = 28;
        if (bottom) {
            bottom.style.left = (wrapRect.left - unitRect.left) + "px";
            bottom.style.top = (wrapRect.bottom - unitRect.top + 8) + "px";
            bottom.style.width = wrapRect.width + "px";
            bottom.style.height = band + "px";
        }
        if (right) {
            right.style.left = (wrapRect.right - unitRect.left + 8) + "px";
            right.style.top = (wrapRect.top - unitRect.top) + "px";
            right.style.width = "24px";
            right.style.height = wrapRect.height + "px";
        }
    }

    function positionTableResizers(unit) {
        if (!unit || !unit.isConnected) return;
        const table = unit.querySelector("table");
        const layer = unit.querySelector(":scope > .md-table-resizers");
        if (!table || !layer) return;
        positionTableControls(unit);
        const firstRow = table.rows && table.rows.length ? table.rows[0] : null;
        const unitRect = unit.getBoundingClientRect();
        const tableRect = table.getBoundingClientRect();
        layer.style.display = "block";
        layer.style.top = "0px";
        layer.style.height = Math.max(unitRect.height, tableRect.height) + "px";
        let index = 0;
        if (firstRow) {
            for (let i = 0; i < firstRow.cells.length - 1 && index < layer.children.length; i++, index++) {
                const cellRect = firstRow.cells[i].getBoundingClientRect();
                const handle = layer.children[index];
                handle.dataset.column = String(i);
                delete handle.dataset.row;
                handle.style.left = (cellRect.right - unitRect.left - 5) + "px";
                handle.style.top = (tableRect.top - unitRect.top) + "px";
                handle.style.width = "10px";
                handle.style.height = tableRect.height + "px";
            }
        }
        if (table.rows) {
            for (let r = 0; r < table.rows.length - 1 && index < layer.children.length; r++, index++) {
                const rowRect = table.rows[r].getBoundingClientRect();
                const handle = layer.children[index];
                handle.dataset.row = String(r);
                delete handle.dataset.column;
                handle.style.left = (tableRect.left - unitRect.left) + "px";
                handle.style.top = (rowRect.bottom - unitRect.top - 5) + "px";
                handle.style.width = tableRect.width + "px";
                handle.style.height = "10px";
            }
        }
    }

    function nearestTableHandle(unit, table, event) {
        const tableRect = table.getBoundingClientRect();
        const wrap = table.closest(".table-wrap");
        const wrapRect = wrap ? wrap.getBoundingClientRect() : tableRect;
        const x = event.clientX || 0;
        const y = event.clientY || 0;
        const withinX = x >= wrapRect.left - tableControlThreshold && x <= wrapRect.right + 40;
        const withinY = y >= wrapRect.top - tableControlThreshold && y <= wrapRect.bottom + 44;
        if (!withinX || !withinY) return null;

        let best = null;
        let bestDistance = tableControlThreshold + 1;
        const consider = function (target, distance) {
            if (target && distance < bestDistance) {
                best = target;
                bestDistance = distance;
            }
        };

        if (y >= wrapRect.bottom + 2 && y <= wrapRect.bottom + 42 && x >= wrapRect.left && x <= wrapRect.right) consider(unit.querySelector(".md-table-plus-bottom"), Math.abs(y - (wrapRect.bottom + 22)));
        if (x >= wrapRect.right + 2 && x <= wrapRect.right + 40 && y >= wrapRect.top && y <= wrapRect.bottom) consider(unit.querySelector(".md-table-plus-right"), Math.abs(x - (wrapRect.right + 20)));

        const movers = unit.querySelectorAll(".md-table-move-handle");
        for (const handle of movers) {
            const rect = handle.getBoundingClientRect();
            const inside = x >= rect.left && x <= rect.right && y >= rect.top && y <= rect.bottom;
            const near = x >= rect.left - tableControlThreshold && x <= rect.right + tableControlThreshold && y >= rect.top - tableControlThreshold && y <= rect.bottom + tableControlThreshold;
            if (!inside && !near) continue;
            const centerX = rect.left + rect.width / 2;
            const centerY = rect.top + rect.height / 2;
            consider(handle, inside ? 0 : Math.abs(x - centerX) + Math.abs(y - centerY));
        }

        const resizers = unit.querySelectorAll(".md-table-resizer");
        for (const handle of resizers) {
            const rect = handle.getBoundingClientRect();
            if (handle.classList.contains("md-table-col-resizer")) {
                if (y < tableRect.top || y > tableRect.bottom) continue;
                const center = rect.left + rect.width / 2;
                consider(handle, Math.abs(x - center));
            } else if (handle.classList.contains("md-table-row-resizer")) {
                if (x < tableRect.left || x > tableRect.right) continue;
                const center = rect.top + rect.height / 2;
                consider(handle, Math.abs(y - center));
            }
        }
        return bestDistance <= tableControlThreshold ? best : null;
    }

    function refreshTablePanState(wrap) {
        if (!wrap) return;
        wrap.classList.toggle("md-table-pannable", wrap.scrollWidth > wrap.clientWidth + 1);
    }

    function beginTablePan(event) {
        const wrap = event.currentTarget;
        if (!wrap || event.button !== 0 || wrap.scrollWidth <= wrap.clientWidth + 1) return;
        const target = event.target;
        if (!target || !target.closest("table")) return;
        if (target.closest("a,button,input,textarea,[contenteditable='true'],.md-table-plus,.md-table-resizer,.md-table-move-handle")) return;
        activeTablePan = {
            wrap: wrap,
            pointerId: event.pointerId,
            startX: event.clientX || 0,
            startY: event.clientY || 0,
            scrollLeft: wrap.scrollLeft,
            moved: false
        };
        try { wrap.setPointerCapture(event.pointerId); } catch (e) { }
    }

    function updateTablePan(event) {
        if (!activeTablePan) return;
        const state = activeTablePan;
        const dx = (event.clientX || 0) - state.startX;
        const dy = (event.clientY || 0) - state.startY;
        if (!state.moved && (Math.abs(dx) < 5 || Math.abs(dx) < Math.abs(dy))) return;
        if (!state.moved) {
            state.moved = true;
            state.wrap.classList.add("md-table-panning");
            document.body.classList.add("md-table-panning");
        }
        event.preventDefault();
        event.stopPropagation();
        state.wrap.scrollLeft = state.scrollLeft - dx;
        const unit = state.wrap.closest(".md-kind-table");
        if (unit) {
            positionTableResizers(unit);
            positionTableMoveHandles(unit);
        }
    }

    function finishTablePan(event) {
        if (!activeTablePan) return;
        const state = activeTablePan;
        activeTablePan = null;
        try { state.wrap.releasePointerCapture(state.pointerId); } catch (e) { }
        state.wrap.classList.remove("md-table-panning");
        document.body.classList.remove("md-table-panning");
        if (!state.moved) return;
        tablePanSuppressUntil = Date.now() + 250;
        event.preventDefault();
        event.stopPropagation();
    }

    function handleTablePointerMove(event) {
        if (activeTableResize || activeTableMove) return;
        const unit = event.currentTarget;
        const table = unit ? unit.querySelector("table") : null;
        if (!unit || !table) return;
        positionTableResizers(unit);
        positionTableMoveHandles(unit);
        showOnlyTableControl(unit, nearestTableHandle(unit, table, event));
    }

    function beginTableResize(event) {
        event.preventDefault();
        event.stopPropagation();
        const handle = event.currentTarget;
        const unit = handle.closest(".md-kind-table");
        const table = unit ? unit.querySelector("table") : null;
        if (!unit || !table) return;
        if (handle.classList.contains("md-table-row-resizer")) {
            const row = Number(handle.dataset.row);
            const heights = currentTableRowHeights(table);
            if (!Number.isFinite(row) || row < 0 || row + 1 >= heights.length) return;
            activeTableResize = { type: "row", unit: unit, table: table, row: row, startY: event.clientY || 0, heights: heights, handle: handle };
        } else {
            const column = Number(handle.dataset.column);
            const widths = currentTableWidths(table);
            if (!Number.isFinite(column) || column < 0 || column + 1 >= widths.length) return;
            activeTableResize = { type: "column", unit: unit, table: table, column: column, startX: event.clientX || 0, widths: widths, handle: handle };
        }
        handle.classList.add("is-visible", "is-active");
        document.body.classList.add("md-table-resizing", activeTableResize.type === "row" ? "md-table-row-resizing" : "md-table-column-resizing");
        try { handle.setPointerCapture(event.pointerId); } catch (e) { }
    }

    function updateTableResize(event) {
        if (!activeTableResize) return;
        event.preventDefault();
        const state = activeTableResize;
        if (state.type === "row") {
            const delta = (event.clientY || 0) - state.startY;
            const pairTotal = state.heights[state.row] + state.heights[state.row + 1];
            const top = Math.max(tableResizeMinHeight, Math.min(pairTotal - tableResizeMinHeight, state.heights[state.row] + delta));
            const bottom = Math.max(tableResizeMinHeight, pairTotal - top);
            const next = state.heights.slice();
            next[state.row] = top;
            next[state.row + 1] = bottom;
            applyTableRowHeights(state.unit, state.table, next);
            return;
        }

        const delta = (event.clientX || 0) - state.startX;
        const pairTotal = state.widths[state.column] + state.widths[state.column + 1];
        const left = Math.max(tableResizeMinWidth, Math.min(pairTotal - tableResizeMinWidth, state.widths[state.column] + delta));
        const right = Math.max(tableResizeMinWidth, pairTotal - left);
        const next = state.widths.slice();
        next[state.column] = left;
        next[state.column + 1] = right;
        applyTableWidths(state.unit, state.table, next);
    }

    function finishTableResize(event) {
        if (!activeTableResize) return;
        event.preventDefault();
        const state = activeTableResize;
        if (state.type === "row") saveTableRowHeights(state.unit, currentTableRowHeights(state.table));
        else saveTableWidths(state.unit, currentTableWidths(state.table));
        positionTableResizers(state.unit);
        if (state.handle) state.handle.classList.remove("is-active");
        activeTableResize = null;
        document.body.classList.remove("md-table-resizing", "md-table-row-resizing", "md-table-column-resizing");
    }

    function setupInteractiveTables() {
        const units = document.querySelectorAll(".md-kind-table");
        for (const unit of units) {
            const table = unit.querySelector("table");
            if (!table) continue;
            setupTableControls(unit);
            setupTableCellEditors(unit, table);
            setupTableMoveHandles(unit, table);
            const saved = loadTableWidths(unit, tableColumnCount(table));
            if (saved) applyTableWidths(unit, table, saved);
            const rowHeights = loadTableRowHeights(unit, table.rows ? table.rows.length : 0);
            if (rowHeights) applyTableRowHeights(unit, table, rowHeights);
            setupTableResizers(unit, table);
            const wrap = table.closest(".table-wrap");
            if (wrap && !wrap.__mdreaderTableScrollHooked) {
                wrap.__mdreaderTableScrollHooked = true;
                wrap.addEventListener("scroll", function () { positionTableResizers(unit); positionTableMoveHandles(unit); }, { passive: true });
                wrap.addEventListener("pointerdown", beginTablePan, true);
            }
            refreshTablePanState(wrap);
            if (!unit.__mdreaderTablePointerHooked) {
                unit.__mdreaderTablePointerHooked = true;
                unit.addEventListener("pointermove", handleTablePointerMove);
                unit.addEventListener("mouseleave", function () {
                    if (!activeTableResize) hideTableControls(unit);
                });
                unit.addEventListener("mouseenter", function () { positionTableResizers(unit); positionTableMoveHandles(unit); });
            }
        }
    }    function fit(textarea) {
        textarea.style.height = "auto";
        const minHeight = parseFloat(getComputedStyle(textarea).minHeight) || 28;
        const height = Math.max(minHeight, textarea.scrollHeight + 2);
        textarea.style.height = height + "px";
        if (textarea.__codeShell) textarea.__codeShell.style.height = height + "px";
    }

    function queueSync(id, textarea) {
        clearTimeout(autosyncTimer);
        autosyncTimer = setTimeout(function () {
            send("autosync", id, textarea.value);
        }, 240);
    }

    function finishUnit(id, textarea, kind, valueOverride) {
        if (finishing) return;
        finishing = true;
        clearTimeout(autosyncTimer);
        send(kind || "finish", id, valueOverride == null ? textarea.value : valueOverride);
    }

    function isSingleLineUnit(unit) {
        const kind = unit ? (unit.getAttribute("data-kind") || "paragraph") : "paragraph";
        return kind !== "codeblock" && kind !== "table" && kind !== "mathblock" && kind !== "metadata";
    }

    function startLineOf(unit) {
        const line = Number(unit ? unit.getAttribute("data-start-line") : 0);
        return Number.isFinite(line) ? line : 0;
    }

    function countNewlinesBefore(value, index) {
        const text = value || "";
        const limit = Math.max(0, Math.min(index == null ? text.length : index, text.length));
        let count = 0;
        for (let i = 0; i < limit; i++) {
            if (text.charCodeAt(i) === 10) count++;
        }
        return count;
    }

    function finishWithInsertedLine(unit, id, textarea, targetLineOffset, valueOverride) {
        const offset = Math.max(1, targetLineOffset || 1);
        finishUnit(id, textarea, "insertline:" + (startLineOf(unit) + offset), valueOverride);
    }

    function finishWithDeletedBlankLine(unit, id, textarea, targetLine) {
        if (!isSingleLineUnit(unit) || (textarea.value || "").length > 0) return false;
        finishUnit(id, textarea, "deleteblank:" + Math.max(0, targetLine || 0));
        return true;
    }

    function keepUnitPosition(unit, beforeTop) {
        if (!unit) return;
        const afterTop = unit.getBoundingClientRect().top;
        programmaticScrollTo(window.scrollX, window.scrollY + afterTop - beforeTop);
    }

    function sourceClass(unit) {
        const kind = unit.getAttribute("data-kind") || "paragraph";
        return "md-line-editor md-source-" + kind;
    }

    const codeLanguageAliases = {
        "c++": "cpp", "cc": "cpp", "cxx": "cpp", "h": "c", "hpp": "cpp",
        "c#": "csharp", "cs": "csharp", "js": "javascript", "jsx": "javascript",
        "ts": "typescript", "tsx": "typescript", "py": "python", "rb": "ruby",
        "golang": "go", "rs": "rust", "sh": "bash", "shell": "bash", "zsh": "bash",
        "ps": "powershell", "ps1": "powershell", "yml": "yaml", "htm": "html",
        "xml": "html", "md": "markdown"
    };

    const codeLanguageRules = {
        c: { line: "//", block: true, preprocessor: true, keywords: "auto break case char const continue default do double else enum extern float for goto if inline int long register restrict return short signed sizeof static struct switch typedef union unsigned void volatile while _Bool", constants: "NULL true false" },
        cpp: { line: "//", block: true, preprocessor: true, keywords: "alignas alignof asm auto bool break case catch char class concept const consteval constexpr constinit const_cast continue co_await co_return co_yield decltype default delete do double dynamic_cast else enum explicit export extern float for friend goto if inline int long mutable namespace new noexcept nullptr operator private protected public register reinterpret_cast requires return short signed sizeof static static_assert static_cast struct switch template this thread_local throw try typedef typeid typename union unsigned using virtual void volatile wchar_t while", constants: "nullptr true false NULL", builtins: "std string vector map set unordered_map unique_ptr shared_ptr cout cin cerr endl size_t" },
        java: { line: "//", block: true, keywords: "abstract assert boolean break byte case catch char class const continue default do double else enum extends final finally float for goto if implements import instanceof int interface long native new package private protected public return short static strictfp super switch synchronized this throw throws transient try void volatile while record sealed permits var", constants: "true false null", builtins: "String System Integer Long Double Boolean Object List Map Set Optional" },
        csharp: { line: "//", block: true, preprocessor: true, keywords: "abstract as async await base bool break byte case catch char checked class const continue decimal default delegate do double else enum event explicit extern finally fixed float for foreach if implicit in int interface internal is lock long namespace new object operator out override params private protected public readonly record ref return sbyte sealed short sizeof stackalloc static string struct switch this throw try typeof uint ulong unchecked unsafe ushort using var virtual void volatile while yield", constants: "true false null", builtins: "Console String DateTime List Dictionary Task IEnumerable" },
        javascript: { line: "//", block: true, keywords: "async await break case catch class const continue debugger default delete do else export extends finally for from function get if import in instanceof let new of return set static super switch this throw try typeof var void while with yield", constants: "true false null undefined NaN Infinity", builtins: "Array Boolean Date Error JSON Map Math Number Object Promise RegExp Set String console document window" },
        typescript: { line: "//", block: true, keywords: "abstract any as asserts async await bigint boolean break case catch class const constructor continue debugger declare default delete do else enum export extends finally for from function get if implements import in infer instanceof interface is keyof let namespace never new number object of private protected public readonly return set static string super switch symbol this throw true try type typeof unique unknown var void while yield", constants: "true false null undefined NaN Infinity", builtins: "Array Date Error Map Promise Record Set String" },
        python: { line: "#", keywords: "and as assert async await break class continue def del elif else except finally for from global if import in is lambda nonlocal not or pass raise return try while with yield match case", constants: "True False None NotImplemented Ellipsis", builtins: "abs all any bool dict enumerate filter float input int len list map max min next object open print range reversed set sorted str sum super tuple type zip" },
        go: { line: "//", block: true, keywords: "break default func interface select case defer go map struct chan else goto package switch const fallthrough if range type continue for import return var", constants: "true false nil iota", builtins: "append cap close complex copy delete imag len make new panic print println real recover string int int64 float64 byte rune error" },
        rust: { line: "//", block: true, keywords: "as async await break const continue crate dyn else enum extern fn for if impl in let loop match mod move mut pub ref return self Self static struct super trait type unsafe use where while", constants: "true false None Some Ok Err", builtins: "Box Option Result String Vec println print format panic" },
        ruby: { line: "#", keywords: "alias and begin break case class def defined do else elsif end ensure for if in module next not or redo rescue retry return self super then undef unless until when while yield", constants: "true false nil", builtins: "Array Hash Integer String puts print require attr_reader attr_writer" },
        bash: { line: "#", keywords: "case do done elif else esac fi for function if in select then time until while", constants: "true false", builtins: "cd echo eval exec exit export printf read set shift source test trap unset" },
        powershell: { line: "#", keywords: "begin break catch class continue data do dynamicparam else elseif end exit filter finally for foreach from function if in param process return switch throw trap try until using var while", constants: "$true $false $null", builtins: "Write-Host Write-Output Get-ChildItem Get-Content Set-Content Where-Object ForEach-Object" },
        sql: { line: "--", block: true, caseInsensitive: true, keywords: "add all alter and any as asc backup between by case check column constraint create database default delete desc distinct drop else end exists foreign from full group having in index inner insert into is join key left like limit not null or order outer primary procedure right select set table top truncate union unique update values view when where with", constants: "null true false", builtins: "avg count max min sum coalesce lower upper substring now" },
        json: { property: true, keywords: "", constants: "true false null" },
        css: { block: true, property: true, keywords: "important inherit initial revert unset none auto block inline flex grid absolute relative fixed sticky solid dashed transparent", constants: "" },
        yaml: { line: "#", property: true, keywords: "", constants: "true false null yes no on off" },
        markdown: { keywords: "", constants: "" },
        plain: { keywords: "", constants: "" }
    };

    function escapeCodeHtml(value) {
        return String(value || "").replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;");
    }

    function codeLanguageFromSource(source) {
        const first = String(source || "").replace(/\r\n?/g, "\n").split("\n", 1)[0].trim();
        const match = /^```\s*([^\s`]*)/.exec(first);
        const raw = match && match[1] ? match[1].toLowerCase() : "plain";
        return codeLanguageAliases[raw] || raw || "plain";
    }

    function codeWordSet(value, caseInsensitive) {
        const result = Object.create(null);
        String(value || "").split(/\s+/).forEach(function (word) {
            if (word) result[caseInsensitive ? word.toLowerCase() : word] = true;
        });
        return result;
    }

    function highlightMarkupCode(source) {
        let output = "";
        let last = 0;
        const tokenPattern = /<!--[\s\S]*?-->|<\/?[A-Za-z][^>]*>/g;
        let match;
        while ((match = tokenPattern.exec(source)) !== null) {
            output += escapeCodeHtml(source.slice(last, match.index));
            const token = match[0];
            if (token.indexOf("<!--") === 0) {
                output += '<span class="hl-comment">' + escapeCodeHtml(token) + '</span>';
            } else {
                const name = /^(<\/?\s*)([A-Za-z][\w:-]*)/.exec(token);
                if (!name) {
                    output += escapeCodeHtml(token);
                } else {
                    output += escapeCodeHtml(name[1]) + '<span class="hl-keyword">' + escapeCodeHtml(name[2]) + '</span>';
                    const rest = token.slice(name[0].length);
                    let restLast = 0;
                    const attributePattern = /("[^"]*"|'[^']*'|[A-Za-z_:][\w:.-]*(?=\s*=))/g;
                    let attribute;
                    while ((attribute = attributePattern.exec(rest)) !== null) {
                        output += escapeCodeHtml(rest.slice(restLast, attribute.index));
                        const css = attribute[0].charAt(0) === '"' || attribute[0].charAt(0) === "'" ? "hl-string" : "hl-function";
                        output += '<span class="' + css + '">' + escapeCodeHtml(attribute[0]) + '</span>';
                        restLast = attribute.index + attribute[0].length;
                    }
                    output += escapeCodeHtml(rest.slice(restLast));
                }
            }
            last = match.index + token.length;
        }
        return output + escapeCodeHtml(source.slice(last));
    }

    function highlightCodeText(source, language) {
        const normalized = codeLanguageAliases[language] || language;
        if (normalized === "html") return highlightMarkupCode(source);
        const rules = codeLanguageRules[normalized] || codeLanguageRules.plain;
        const insensitive = !!rules.caseInsensitive;
        const keywords = codeWordSet(rules.keywords, insensitive);
        const constants = codeWordSet(rules.constants, insensitive);
        const builtins = codeWordSet(rules.builtins, insensitive);
        let output = "";
        let i = 0;
        while (i < source.length) {
            const rest = source.slice(i);
            const ch = source.charAt(i);
            if (rules.line && rest.indexOf(rules.line) === 0) {
                const end = source.indexOf("\n", i);
                const stop = end < 0 ? source.length : end;
                output += '<span class="hl-comment">' + escapeCodeHtml(source.slice(i, stop)) + '</span>';
                i = stop;
                continue;
            }
            if (rules.block && rest.indexOf("/*") === 0) {
                const found = source.indexOf("*/", i + 2);
                const stop = found < 0 ? source.length : found + 2;
                output += '<span class="hl-comment">' + escapeCodeHtml(source.slice(i, stop)) + '</span>';
                i = stop;
                continue;
            }
            if (rules.preprocessor && source.slice(source.lastIndexOf("\n", Math.max(0, i - 1)) + 1, i).trim().length === 0 && ch === "#") {
                const end = source.indexOf("\n", i);
                const stop = end < 0 ? source.length : end;
                output += '<span class="hl-decorator">' + escapeCodeHtml(source.slice(i, stop)) + '</span>';
                i = stop;
                continue;
            }
            if (ch === '"' || ch === "'" || ch === "`") {
                let end = i + 1;
                while (end < source.length) {
                    if (source.charAt(end) === "\\") { end += 2; continue; }
                    if (source.charAt(end) === ch) { end++; break; }
                    end++;
                }
                const stringCss = rules.property && /^\s*:/.test(source.slice(end)) ? "hl-function" : "hl-string";
                output += '<span class="' + stringCss + '">' + escapeCodeHtml(source.slice(i, end)) + '</span>';
                i = end;
                continue;
            }
            if (/\d/.test(ch)) {
                const match = /^(?:0[xbo][\da-f]+|\d+(?:\.\d+)?(?:e[+-]?\d+)?)/i.exec(rest);
                const value = match ? match[0] : ch;
                output += '<span class="hl-number">' + escapeCodeHtml(value) + '</span>';
                i += value.length;
                continue;
            }
            if (/[A-Za-z_$]/.test(ch)) {
                const match = /^[A-Za-z_$][\w$-]*/.exec(rest);
                const value = match ? match[0] : ch;
                const lookup = insensitive ? value.toLowerCase() : value;
                let css = keywords[lookup] ? "hl-keyword" : constants[lookup] ? "hl-constant" : builtins[lookup] ? "hl-builtin" : "";
                if (!css && (rules.property && /^\s*:/.test(source.slice(i + value.length)) || /^\s*\(/.test(source.slice(i + value.length)))) css = "hl-function";
                output += css ? '<span class="' + css + '">' + escapeCodeHtml(value) + '</span>' : escapeCodeHtml(value);
                i += value.length;
                continue;
            }
            if (/[+\-*\/%=&|!<>^~?:]/.test(ch)) {
                const match = /^[+\-*\/%=&|!<>^~?:]+/.exec(rest);
                const value = match ? match[0] : ch;
                output += '<span class="hl-operator">' + escapeCodeHtml(value) + '</span>';
                i += value.length;
                continue;
            }
            output += escapeCodeHtml(ch);
            i++;
        }
        return output;
    }

    function highlightCodeEditorSource(source) {
        const normalized = String(source || "").replace(/\r\n?/g, "\n");
        const lines = normalized.split("\n");
        const language = codeLanguageFromSource(normalized);
        const first = '<span class="hl-fence">' + escapeCodeHtml(lines[0] || "") + '</span>';
        if (lines.length === 1) return first;
        const hasClosingFence = /^\s*```/.test(lines[lines.length - 1]);
        const bodyEnd = hasClosingFence ? lines.length - 1 : lines.length;
        const body = highlightCodeText(lines.slice(1, bodyEnd).join("\n"), language);
        return first + "\n" + body + (hasClosingFence ? "\n" + '<span class="hl-fence">' + escapeCodeHtml(lines[lines.length - 1]) + '</span>' : "");
    }

    function refreshCodeHighlight(textarea) {
        if (!textarea || !textarea.__codeHighlight) return;
        textarea.__codeHighlight.innerHTML = highlightCodeEditorSource(textarea.value) + "\n";
    }

    function setUnitKind(unit, kind) {
        if (!unit || !kind) return;
        const oldKind = unit.getAttribute("data-kind") || "paragraph";
        if (oldKind === kind) return;
        unit.classList.remove("md-kind-" + oldKind);
        unit.classList.add("md-kind-" + kind);
        unit.setAttribute("data-kind", kind);
        const textarea = unit.querySelector("textarea");
        if (textarea) textarea.className = sourceClass(unit);
    }

    function syncBlankVisualState(unit, textarea) {
        if (!unit || !textarea || unit.getAttribute("data-opened-blank") !== "true") return;
        if ((textarea.value || "").length > 0) setUnitKind(unit, "paragraph");
        else setUnitKind(unit, "blank");
    }

    function activeTextarea() {
        if (activeUnit) {
            const current = activeUnit.querySelector("textarea");
            if (current) return current;
        }
        const active = document.activeElement;
        if (active && active.tagName === "TEXTAREA" && active.classList.contains("md-line-editor")) return active;
        return null;
    }

    function syncTextarea(textarea) {
        if (!textarea) return;
        const id = textarea.getAttribute("data-block-id");
        mdSources[id] = textarea.value;
        refreshCodeHighlight(textarea);
        fit(textarea);
        queueSync(id, textarea);
    }

    function replaceSelection(textarea, value, caretOffset, selectionLength) {
        const start = textarea.selectionStart;
        const end = textarea.selectionEnd;
        textarea.value = textarea.value.slice(0, start) + value + textarea.value.slice(end);
        const pos = start + (caretOffset == null ? value.length : caretOffset);
        const selected = Math.max(0, selectionLength || 0);
        textarea.setSelectionRange(pos, pos + selected);
        syncTextarea(textarea);
    }

    function insertText(textarea, value, caretOffset) {
        replaceSelection(textarea, value, caretOffset, 0);
    }

    function insertMarkdownBlock(textarea, value) {
        const start = textarea.selectionStart;
        const end = textarea.selectionEnd;
        const prefix = start > 0 && textarea.value.charAt(start - 1) !== "\n" ? "\n\n" : "";
        const suffix = end < textarea.value.length && textarea.value.charAt(end) !== "\n" ? "\n\n" : "";
        const block = String(value || "");
        const marker = block.indexOf("内容");
        const caretOffset = prefix.length + (marker >= 0 ? marker : block.length);
        replaceSelection(textarea, prefix + block + suffix, caretOffset, marker >= 0 ? "内容".length : 0);
    }

    function normalizeStyleLineEndings(value) {
        return String(value || "").replace(/\r\n/g, "\n").replace(/\r/g, "\n");
    }

    function prefixStyleLines(value, prefix, numbered) {
        const lines = normalizeStyleLineEndings(value).split("\n");
        return lines.map(function (line, index) {
            return (numbered ? String(index + 1) + ". " : prefix) + line;
        }).join("\n");
    }

    function styleReplacement(selected, style) {
        const mode = style.mode || "wrap";
        const content = selected || style.placeholder || "文本";
        let replacement = content;
        let caretOffset = replacement.length;
        let selectionLength = selected ? 0 : content.length;

        if (mode === "wrap") {
            const prefix = style.prefix || "";
            const suffix = style.suffix || "";
            replacement = prefix + content + suffix;
            caretOffset = selected ? replacement.length : prefix.length;
            return { text: replacement, caretOffset: caretOffset, selectionLength: selectionLength };
        }

        if (mode === "linePrefix") {
            const prefix = style.prefix || "";
            replacement = prefixStyleLines(content, prefix, false);
            caretOffset = selected ? replacement.length : prefix.length;
            return { text: replacement, caretOffset: caretOffset, selectionLength: selectionLength };
        }

        if (mode === "numbered") {
            replacement = prefixStyleLines(content, "", true);
            caretOffset = selected ? replacement.length : "1. ".length;
            return { text: replacement, caretOffset: caretOffset, selectionLength: selectionLength };
        }

        if (mode === "codeBlock") {
            replacement = "```\n" + normalizeStyleLineEndings(content) + "\n```";
            caretOffset = selected ? replacement.length : "```\n".length;
            return { text: replacement, caretOffset: caretOffset, selectionLength: selectionLength };
        }

        if (mode === "link") {
            replacement = "[" + content + "](url)";
            caretOffset = selected ? replacement.length - "url)".length : 1;
            selectionLength = selected ? "url".length : content.length;
            return { text: replacement, caretOffset: caretOffset, selectionLength: selectionLength };
        }

        if (mode === "image") {
            replacement = "![" + content + "](path)";
            caretOffset = selected ? replacement.length - "path)".length : 2;
            selectionLength = selected ? "path".length : content.length;
            return { text: replacement, caretOffset: caretOffset, selectionLength: selectionLength };
        }

        return { text: replacement, caretOffset: caretOffset, selectionLength: selectionLength };
    }

    function applyMarkdownStyle(textarea, value) {
        let style = null;
        try {
            style = JSON.parse(value || "{}");
        } catch (e) {
            style = null;
        }
        if (!style) return false;

        const start = textarea.selectionStart;
        const end = textarea.selectionEnd;
        const selected = textarea.value.slice(start, end);
        if (style.mode === "block") {
            let block = String(style.block || "");
            if (selected) block = block.replace(/内容/g, selected);
            insertMarkdownBlock(textarea, block);
            return true;
        }

        const next = styleReplacement(selected, style);
        replaceSelection(textarea, next.text, next.caretOffset, next.selectionLength);
        return true;
    }

    function runTextareaNativeCommand(textarea, command) {
        textarea.focus();
        let ok = false;
        try {
            ok = document.execCommand(command);
        } catch (e) {
            ok = false;
        }
        setTimeout(function () {
            syncTextarea(textarea);
        }, 0);
        return !!ok;
    }

    window.MDreaderHasActiveEditor = function () {
        return !!activeTextarea();
    };

    function selectRenderedDocument() {
        const root = document.querySelector(".page") || document.body;
        const selection = window.getSelection ? window.getSelection() : null;
        if (!root || !selection || !document.createRange) return false;
        const range = document.createRange();
        range.selectNodeContents(root);
        selection.removeAllRanges();
        selection.addRange(range);
        return !selection.isCollapsed;
    }

    function storePendingDocumentSelectAll() {
        if (!window.sessionStorage) return;
        try {
            sessionStorage.setItem(pendingSelectAllKey, "1");
        } catch (e) {
        }
    }

    function takePendingDocumentSelectAll() {
        if (!window.sessionStorage) return false;
        try {
            const requested = sessionStorage.getItem(pendingSelectAllKey) === "1";
            sessionStorage.removeItem(pendingSelectAllKey);
            return requested;
        } catch (e) {
            return false;
        }
    }

    function requestSelectWholeDocument() {
        const textarea = activeTextarea();
        if (textarea) {
            storePendingDocumentSelectAll();
            finishUnit(textarea.getAttribute("data-block-id") || "-1", textarea, "finish");
            return true;
        }
        if (activeTableCell) {
            storePendingDocumentSelectAll();
            if (finishTableCellEdit(true)) return true;
            takePendingDocumentSelectAll();
        }
        return selectRenderedDocument();
    }

    function restorePendingDocumentSelectAll() {
        if (!takePendingDocumentSelectAll()) return;
        requestAnimationFrame(selectRenderedDocument);
        setTimeout(selectRenderedDocument, 100);
    }

    window.MDreaderRunEditorCommand = function (command, value) {
        const textarea = activeTextarea();
        if (command === "selectAll") return requestSelectWholeDocument();
        if (!textarea) return false;
        textarea.focus();
        switch (command) {
            case "undo":
                return runTextareaNativeCommand(textarea, "undo");
            case "redo":
                return runTextareaNativeCommand(textarea, "redo");
            case "cut":
                return runTextareaNativeCommand(textarea, "cut");
            case "copy":
                return runTextareaNativeCommand(textarea, "copy");
            case "pasteText":
                replaceSelection(textarea, value || "", null, 0);
                return true;
            case "insertBlock":
                insertMarkdownBlock(textarea, value || "");
                return true;
            case "applyMarkdownStyle":
                return applyMarkdownStyle(textarea, value || "{}");
            default:
                return false;
        }
    };

    function isCodeEditingUnit(unit) {
        return !!unit && (unit.getAttribute("data-kind") || "") === "codeblock" && unit.classList.contains("editing");
    }

    function isCodeBodySelection(textarea) {
        if (!textarea) return false;
        const value = String(textarea.value || "");
        const firstLineEnd = value.indexOf("\n");
        if (firstLineEnd < 0 || textarea.selectionStart <= firstLineEnd) return false;
        const lastLineStart = value.lastIndexOf("\n") + 1;
        const lastLine = value.slice(lastLineStart).trimStart();
        const bodyEnd = lastLine.indexOf("```") === 0 ? lastLineStart : value.length + 1;
        return textarea.selectionEnd < bodyEnd;
    }

    function isEscapedCodePosition(value, position) {
        let slashes = 0;
        for (let i = Math.max(0, position - 1); i >= 0 && value.charAt(i) === "\\"; i--) slashes++;
        return slashes % 2 === 1;
    }

    function handleAutoPairing(event, textarea, id, unit) {
        if (!isCodeEditingUnit(unit) || !isCodeBodySelection(textarea) || !autoPairing || event.ctrlKey || event.altKey || event.metaKey || event.key.length !== 1) return false;
        const pairs = { "(": ")", "[": "]", "{": "}", "`": "`" };
        pairs[String.fromCharCode(34)] = String.fromCharCode(34);
        pairs[String.fromCharCode(39)] = String.fromCharCode(39);
        const close = pairs[event.key];
        const closers = ")]}" + String.fromCharCode(34) + String.fromCharCode(39) + "`";
        if (closers.indexOf(event.key) >= 0 && textarea.selectionStart === textarea.selectionEnd && textarea.value.charAt(textarea.selectionStart) === event.key) {
            event.preventDefault();
            textarea.setSelectionRange(textarea.selectionStart + 1, textarea.selectionStart + 1);
            return true;
        }
        if (close) {
            const start = textarea.selectionStart;
            if ((event.key === String.fromCharCode(34) || event.key === String.fromCharCode(39)) && isEscapedCodePosition(textarea.value, start)) return false;
            event.preventDefault();
            const end = textarea.selectionEnd;
            const selected = textarea.value.slice(start, end);
            textarea.value = textarea.value.slice(0, start) + event.key + selected + close + textarea.value.slice(end);
            if (selected.length > 0) textarea.setSelectionRange(start + 1, start + 1 + selected.length);
            else textarea.setSelectionRange(start + 1, start + 1);
            mdSources[id] = textarea.value;
            refreshCodeHighlight(textarea);
            fit(textarea);
            queueSync(id, textarea);
            return true;
        }
        return false;
    }

    function deletePairedSymbols(event, textarea, unit) {
        if (!isCodeEditingUnit(unit) || !isCodeBodySelection(textarea) || !autoPairing || event.key !== "Backspace" || textarea.selectionStart !== textarea.selectionEnd) return false;
        const pos = textarea.selectionStart;
        if (pos <= 0 || pos >= textarea.value.length) return false;
        const pairs = { "(": ")", "[": "]", "{": "}", "`": "`" };
        pairs[String.fromCharCode(34)] = String.fromCharCode(34);
        pairs[String.fromCharCode(39)] = String.fromCharCode(39);
        if (pairs[textarea.value.charAt(pos - 1)] !== textarea.value.charAt(pos) || isEscapedCodePosition(textarea.value, pos - 1)) return false;
        event.preventDefault();
        textarea.value = textarea.value.slice(0, pos - 1) + textarea.value.slice(pos + 1);
        textarea.setSelectionRange(pos - 1, pos - 1);
        syncTextarea(textarea);
        return true;
    }

    function indentTextareaSelection(textarea, outdent) {
        const value = textarea.value;
        const start = textarea.selectionStart;
        const end = textarea.selectionEnd;
        const lineStart = value.lastIndexOf("\n", Math.max(0, start - 1)) + 1;
        if (start === end && !outdent) {
            const column = start - lineStart;
            const spaces = 4 - (column % 4 || 0);
            replaceSelection(textarea, " ".repeat(spaces), spaces, 0);
            return;
        }
        const selectedEnd = end > start && value.charAt(end - 1) === "\n" ? end - 1 : end;
        const lineEndMarker = value.indexOf("\n", selectedEnd);
        const lineEnd = lineEndMarker < 0 ? value.length : lineEndMarker;
        const original = value.slice(lineStart, lineEnd);
        const lines = original.split("\n");
        let removedFirst = 0;
        let delta = 0;
        const changed = lines.map(function (line, index) {
            if (!outdent) { delta += 4; return "    " + line; }
            const match = /^(?: {1,4}|\t)/.exec(line);
            const count = match ? match[0].length : 0;
            if (index === 0) removedFirst = count;
            delta -= count;
            return line.slice(count);
        }).join("\n");
        textarea.value = value.slice(0, lineStart) + changed + value.slice(lineEnd);
        const nextStart = outdent ? Math.max(lineStart, start - removedFirst) : start + 4;
        textarea.setSelectionRange(nextStart, Math.max(nextStart, end + delta));
        syncTextarea(textarea);
    }

    function insertCodeNewline(textarea) {
        const start = textarea.selectionStart;
        const end = textarea.selectionEnd;
        const value = textarea.value;
        const lineStart = value.lastIndexOf("\n", Math.max(0, start - 1)) + 1;
        const beforeCaret = value.slice(lineStart, start);
        const indent = (/^[\t ]*/.exec(beforeCaret) || [""])[0];
        const before = value.charAt(start - 1);
        const after = value.charAt(end);
        const matchingClose = { "{": "}", "[": "]", "(": ")" };
        if (matchingClose[before] === after) {
            const insertion = "\n" + indent + "    \n" + indent;
            replaceSelection(textarea, insertion, indent.length + 5, 0);
            return;
        }
        const extra = /(?:\{|\[|\(|:)\s*$/.test(beforeCaret) ? "    " : "";
        const insertion = "\n" + indent + extra;
        replaceSelection(textarea, insertion, insertion.length, 0);
    }

    function textOffsetFromPoint(unit, x, y) {
        if (!unit || !Number.isFinite(Number(x)) || !Number.isFinite(Number(y))) return null;
        let node = null;
        let offset = 0;
        if (document.caretPositionFromPoint) {
            const pos = document.caretPositionFromPoint(Number(x), Number(y));
            if (pos) {
                node = pos.offsetNode;
                offset = pos.offset;
            }
        } else if (document.caretRangeFromPoint) {
            const range = document.caretRangeFromPoint(Number(x), Number(y));
            if (range) {
                node = range.startContainer;
                offset = range.startOffset;
            }
        }
        if (!node || !unit.contains(node)) return null;
        try {
            const range = document.createRange();
            range.selectNodeContents(unit);
            range.setEnd(node, offset);
            return Math.max(0, range.toString().length);
        } catch (e) {
            return null;
        }
    }

    function isWhitespace(ch) {
        return /\s/.test(ch || "");
    }

    function charsMatch(sourceChar, renderedChar) {
        if (sourceChar === renderedChar) return true;
        return isWhitespace(sourceChar) && isWhitespace(renderedChar);
    }

    function sourceOffsetForRenderedOffset(source, rendered, renderedOffset) {
        const src = String(source || "");
        const out = String(rendered || "");
        if (!src.length) return 0;
        if (!out.length) return src.length;
        const target = Math.max(0, Math.min(Number(renderedOffset) || 0, out.length));
        let renderedIndex = 0;
        let firstVisibleSource = -1;
        for (let sourceIndex = 0; sourceIndex < src.length; sourceIndex++) {
            if (renderedIndex >= out.length) return sourceIndex;
            if (!charsMatch(src.charAt(sourceIndex), out.charAt(renderedIndex))) continue;
            if (firstVisibleSource < 0) firstVisibleSource = sourceIndex;
            if (target === 0) return firstVisibleSource;
            renderedIndex++;
            if (renderedIndex >= target) return sourceIndex + 1;
        }
        return target === 0 && firstVisibleSource >= 0 ? firstVisibleSource : src.length;
    }

    function caretOffsetFromPoint(unit, point, source) {
        if (!point) return null;
        const renderedOffset = textOffsetFromPoint(unit, point.x, point.y);
        if (renderedOffset == null) return null;
        const renderedText = unit.textContent || unit.innerText || "";
        return sourceOffsetForRenderedOffset(source, renderedText, renderedOffset);
    }

    function caretOffsetFromInput(unit, input, source) {
        if (!input) return null;
        const direct = Number(input.offset);
        if (Number.isFinite(direct)) return direct;
        return caretOffsetFromPoint(unit, input, source);
    }

    function pendingCaretStorageKey() {
        return previewScrollKey ? previewScrollKey + ":pending-caret" : "";
    }

    function storePendingCaret(unit, offset) {
        const key = pendingCaretStorageKey();
        if (!key || !window.sessionStorage || offset == null) return;
        const payload = {
            id: unit ? (unit.getAttribute("data-block-id") || "") : "",
            line: unit ? (unit.getAttribute("data-start-line") || "") : "",
            offset: Math.max(0, Number(offset) || 0)
        };
        try {
            sessionStorage.setItem(key, JSON.stringify(payload));
        } catch (e) {
        }
    }

    function storePendingCaretFromEvent(unit, event) {
        const source = unitSource(unit);
        const offset = caretOffsetFromInput(unit, event ? { x: event.clientX || 0, y: event.clientY || 0 } : null, source);
        storePendingCaret(unit, offset);
    }

    function takePendingCaret(unit) {
        const key = pendingCaretStorageKey();
        if (!key || !window.sessionStorage || !unit) return null;
        let payload = null;
        try {
            payload = JSON.parse(sessionStorage.getItem(key) || "null");
            sessionStorage.removeItem(key);
        } catch (e) {
            payload = null;
        }
        if (!payload) return null;
        const id = unit.getAttribute("data-block-id") || "";
        const line = unit.getAttribute("data-start-line") || "";
        if (payload.id !== id && payload.line !== line) return null;
        const offset = Number(payload.offset);
        return Number.isFinite(offset) ? offset : null;
    }

    function openUnit(unit, caretPoint) {
        if (activeUnit && activeUnit !== unit) {
            const current = activeUnit.querySelector("textarea");
            if (current) {
                pendingSwitchUnit = unit;
                const switchCaret = caretOffsetFromInput(unit, caretPoint, unitSource(unit));
                storePendingCaret(unit, switchCaret);
                finishUnit(activeUnit.getAttribute("data-block-id"), current, switchCommandFor(unit));
                return;
            }
        }
        if (unit.classList.contains("editing")) return;

        saveScrollState();
        const rect = unit.getBoundingClientRect();
        const beforeTop = rect.top;
        const beforeHeight = Math.ceil(rect.height);
        const id = unit.getAttribute("data-block-id");
        const source = mdSources[id] || "";
        const renderedHtml = unit.innerHTML;
        const initialCaret = caretOffsetFromInput(unit, caretPoint, source);

        activeUnit = unit;
        if ((unit.getAttribute("data-kind") || "") === "blank") unit.setAttribute("data-opened-blank", "true");
        unit.classList.add("editing");
        if (beforeHeight > 0) {
            unit.style.minHeight = beforeHeight + "px";
            unit.setAttribute("data-edit-min-height", String(beforeHeight));
        }
        unit.textContent = "";

        const isCodeEditor = (unit.getAttribute("data-kind") || "") === "codeblock";
        const codeShell = isCodeEditor ? document.createElement("div") : null;
        const codeHighlight = isCodeEditor ? document.createElement("pre") : null;
        if (codeShell) {
            codeShell.className = "md-code-editor-shell";
            codeHighlight.className = "md-code-editor-highlight";
            codeHighlight.setAttribute("aria-hidden", "true");
            codeShell.appendChild(codeHighlight);
            unit.appendChild(codeShell);
        }
        const textarea = document.createElement("textarea");
        textarea.className = sourceClass(unit);
        textarea.setAttribute("data-block-id", id);
        textarea.setAttribute("spellcheck", "false");
        textarea.setAttribute("autocomplete", "off");
        textarea.setAttribute("rows", "1");
        textarea.value = source;
        textarea.__renderedHtml = renderedHtml;
        textarea.__renderedSource = source;
        textarea.addEventListener("pointerdown", beginEditorSelectionIntent, true);
        if (codeShell) {
            codeShell.appendChild(textarea);
            textarea.__codeShell = codeShell;
            textarea.__codeHighlight = codeHighlight;
            refreshCodeHighlight(textarea);
        } else {
            unit.appendChild(textarea);
        }
        fit(textarea);

        try {
            textarea.focus({ preventScroll: true });
        } catch (e) {
            textarea.focus();
        }
        const caret = initialCaret == null ? textarea.value.length : Math.max(0, Math.min(initialCaret, textarea.value.length));
        textarea.setSelectionRange(caret, caret);
        keepUnitPosition(unit, beforeTop);
        requestAnimationFrame(function () {
            keepUnitPosition(unit, beforeTop);
        });
        setTimeout(function () {
            keepUnitPosition(unit, beforeTop);
            saveScrollState();
        }, 30);

        textarea.addEventListener("input", function () {

            mdSources[id] = textarea.value;
            refreshCodeHighlight(textarea);
            syncBlankVisualState(unit, textarea);
            fit(textarea);
            if (isSingleLineUnit(unit) && textarea.value.indexOf(String.fromCharCode(10)) >= 0) {
                finishWithInsertedLine(unit, id, textarea, countNewlinesBefore(textarea.value, textarea.selectionStart));
                return;
            }
            queueSync(id, textarea);
        });

        textarea.addEventListener("blur", function () {
            setTimeout(function () {
                if (activeUnit === unit && !finishing) {
                    const next = pendingSwitchUnit;
                    pendingSwitchUnit = null;
                    finishUnit(id, textarea, next ? switchCommandFor(next) : "finish");
                }
            }, 20);
        });

        textarea.addEventListener("keydown", function (event) {
            if ((event.ctrlKey || event.metaKey) && String(event.key).toLowerCase() === "s") {
                event.preventDefault();
                finishUnit(id, textarea, "save");
                return;
            }
            if (event.key === "Escape" || (event.ctrlKey && event.key === "Enter")) {
                event.preventDefault();
                finishUnit(id, textarea, "finish");
                return;
            }
            if ((event.key === "Backspace" || event.key === "Delete") && isSingleLineUnit(unit) && (textarea.value || "").length === 0) {
                event.preventDefault();
                const line = startLineOf(unit);
                const targetLine = event.key === "Backspace" ? Math.max(0, line - 1) : line;
                if (finishWithDeletedBlankLine(unit, id, textarea, targetLine)) return;
            }
            const codeEditing = isCodeEditingUnit(unit);
            const codeBodyEditing = codeEditing && isCodeBodySelection(textarea);
            if (codeEditing && deletePairedSymbols(event, textarea, unit)) return;
            if (codeBodyEditing && event.key === "Tab") {
                event.preventDefault();
                indentTextareaSelection(textarea, event.shiftKey);
                return;
            }
            if (event.key === "Enter") {
                if (isSingleLineUnit(unit)) {
                    event.preventDefault();
                    const start = textarea.selectionStart;
                    const end = textarea.selectionEnd;
                    const nextValue = textarea.value.slice(0, start) + String.fromCharCode(10) + textarea.value.slice(end);
                    mdSources[id] = nextValue;
                    textarea.style.caretColor = "transparent";
                    unit.classList.add("render-pending");
                    finishWithInsertedLine(unit, id, textarea, countNewlinesBefore(nextValue, start + 1), nextValue);
                } else if (codeBodyEditing) {
                    event.preventDefault();
                    insertCodeNewline(textarea);
                }
                return;
            }
            if (codeBodyEditing) handleAutoPairing(event, textarea, id, unit);
        });
    }

    function closeLightbox() {
        const old = document.querySelector(".image-lightbox");
        if (old && old.parentNode) old.parentNode.removeChild(old);
    }

    function openImageLightbox(img) {
        closeLightbox();
        const box = document.createElement("div");
        box.className = "image-lightbox";
        const clone = document.createElement("img");
        clone.src = img.currentSrc || img.src;
        clone.alt = img.alt || "";
        box.appendChild(clone);
        box.addEventListener("click", closeLightbox);
        document.body.appendChild(box);
    }

    function escapeSearchRegex(value) {
        return String(value || "").replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
    }

    function makeSearchRegex() {
        if (!searchTerm) return null;
        let pattern = searchUseRegex ? searchTerm : escapeSearchRegex(searchTerm);
        if (searchWholeWord) pattern = "(?<![\\p{L}\\p{N}_])(?:" + pattern + ")(?![\\p{L}\\p{N}_])";
        try {
            return new RegExp(pattern, (searchMatchCase ? "g" : "gi") + "u");
        } catch (e) {
            return null;
        }
    }

    function highlightSearch() {
        const regex = makeSearchRegex();
        if (!regex) return;
        const root = document.querySelector(".page");
        if (!root) return;

        const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT, {
            acceptNode: function (node) {
                if (!node.nodeValue) return NodeFilter.FILTER_REJECT;
                const parent = node.parentElement;
                if (!parent || parent.closest("script,style,textarea,pre,code,.mermaid")) return NodeFilter.FILTER_REJECT;
                return NodeFilter.FILTER_ACCEPT;
            }
        });

        const nodes = [];
        let node;
        while ((node = walker.nextNode())) nodes.push(node);

        let hit = 0;
        for (const current of nodes) {
            const value = current.nodeValue;
            regex.lastIndex = 0;
            if (!regex.test(value)) continue;
            regex.lastIndex = 0;

            const fragment = document.createDocumentFragment();
            let pos = 0;
            let match;
            while ((match = regex.exec(value)) !== null) {
                if (!match[0]) {
                    regex.lastIndex++;
                    continue;
                }
                const at = match.index;
                if (at > pos) fragment.appendChild(document.createTextNode(value.slice(pos, at)));
                const mark = document.createElement("mark");
                mark.className = "search-hit" + (hit === activeSearchHit ? " search-hit-active" : "");
                mark.setAttribute("data-hit-index", hit);
                mark.textContent = value.slice(at, at + match[0].length);
                fragment.appendChild(mark);
                pos = at + match[0].length;
                hit++;
            }
            if (pos < value.length) fragment.appendChild(document.createTextNode(value.slice(pos)));
            current.parentNode.replaceChild(fragment, current);
        }

        if (autoScrollSearchHit) {
            const active = document.querySelector(".search-hit-active") || document.querySelector(".search-hit");
            if (active) {
                active.scrollIntoView({ behavior: "smooth", block: "center" });
                saveAfterProgrammaticScroll();
            }
        } else {
            scheduleRestoreScroll();
        }
    }

    window.scrollToSearchHit = function (index) {
        const previous = document.querySelector(".search-hit-active");
        if (previous) previous.classList.remove("search-hit-active");
        const hit = document.querySelector(".search-hit[data-hit-index=" + index + "]");
        if (hit) {
            hit.classList.add("search-hit-active");
            hit.scrollIntoView({ behavior: "smooth", block: "center" });
            saveAfterProgrammaticScroll();
        }
    };

    window.scrollToMarkdownLine = function (line) {
        const units = Array.prototype.slice.call(document.querySelectorAll(".md-edit-unit"));
        let target = null;
        for (const unit of units) {
            if (parseInt(unit.getAttribute("data-start-line"), 10) <= line) target = unit;
        }
        if (target) {
            target.scrollIntoView({ behavior: "smooth", block: "center" });
            target.classList.add("jump-flash");
            setTimeout(function () {
                target.classList.remove("jump-flash");
            }, 900);
            saveAfterProgrammaticScroll();
        }
    };

    function openPendingEditUnit() {
        if (pendingEditBlockId < 0 && pendingEditStartLine < 0) return;
        let unit = null;
        if (pendingEditBlockId >= 0) unit = findUnitByAttr("data-block-id", pendingEditBlockId);
        if (unit && pendingEditStartLine >= 0 && unit.getAttribute("data-start-line") !== String(pendingEditStartLine)) unit = null;
        if (!unit && pendingEditStartLine >= 0) unit = findUnitByAttr("data-start-line", pendingEditStartLine);
        if (!unit && pendingEditStartLine >= 0) unit = findUnitNearLine(pendingEditStartLine);
        if (unit) {
            userMovedScroll = false;
            const pendingCaret = takePendingCaret(unit);
            openUnit(unit, pendingCaret == null ? null : { offset: pendingCaret });
            blockScrollRestore = true;
            restoreScrollUntil = 0;
            saveScrollState();
        }
    }

    document.addEventListener("keydown", function (event) {
        if (event.key === "Escape") {
            closeLightbox();
            if (activeTableSelectionUnit) clearTableSelection(activeTableSelectionUnit);
            return;
        }
        const key = String(event.key || "");
        const lower = key.toLowerCase();
        const active = document.activeElement;
        const editingText = active && (active.tagName === "TEXTAREA" || active.getAttribute("contenteditable") === "true");
        if ((event.ctrlKey || event.metaKey) && !event.altKey && !event.shiftKey && lower === "a") {
            event.preventDefault();
            event.stopPropagation();
            requestSelectWholeDocument();
            return;
        }
        if (!editingText && (key === "Delete" || key === "Backspace") && deleteSelectedTableAxis(event)) return;
        if (!editingText && (event.ctrlKey || event.metaKey) && !event.shiftKey && lower === "z") {
            event.preventDefault();
            event.stopPropagation();
            send("undo", "-1", "");
            return;
        }
        if (!editingText && (event.ctrlKey || event.metaKey) && (lower === "y" || (event.shiftKey && lower === "z"))) {
            event.preventDefault();
            event.stopPropagation();
            send("redo", "-1", "");
        }
    }, true);

    document.addEventListener("error", function (event) {
        const img = event.target;
        if (!img || img.tagName !== "IMG" || img.classList.contains("missing-image")) return;
        img.classList.add("missing-image");
        const note = document.createElement("span");
        note.className = "missing-image-note";
        note.textContent = "图片无法加载：" + (img.getAttribute("src") || "");
        img.insertAdjacentElement("afterend", note);
        img.style.display = "none";
        scheduleRestoreScroll();
    }, true);

    setupInteractiveTables();
    resumePendingTableOperation();
    document.addEventListener("pointerdown", beginPointerIntent, true);
    document.addEventListener("pointermove", updatePointerIntent, true);
    document.addEventListener("pointermove", updateEditorSelectionIntent, true);
    document.addEventListener("pointermove", updateTableResize, true);
    document.addEventListener("pointermove", updateTableMove, true);
    document.addEventListener("pointermove", updateTablePan, true);
    document.addEventListener("pointerup", finishPointerIntent, true);
    document.addEventListener("pointerup", finishEditorSelectionIntent, true);
    document.addEventListener("pointerup", finishTableResize, true);
    document.addEventListener("pointerup", finishTableMove, true);
    document.addEventListener("pointerup", finishTablePan, true);
    document.addEventListener("pointercancel", finishTableMove, true);
    document.addEventListener("pointercancel", finishTablePan, true);
    document.addEventListener("pointercancel", clearPointerIntent, true);
    document.addEventListener("pointercancel", finishEditorSelectionIntent, true);
    document.addEventListener("mousedown", rememberSwitchTargetFromEvent, true);
    document.addEventListener("click", function (event) {
        if (event.target.closest("textarea")) return;
        const wikiLink = event.target.closest("a.wiki-link");
        if (wikiLink) {
            event.preventDefault();
            event.stopPropagation();
            saveScrollState();
            if (window.chrome && chrome.webview) {
                const target = wikiLink.getAttribute("data-wiki-target") || "";
                chrome.webview.postMessage("wikilink|0|" + encodeURIComponent(target));
            }
            return;
        }
        if (event.target.tagName === "IMG") {
            event.preventDefault();
            event.stopPropagation();
            openImageLightbox(event.target);
        }
    });

    setTimeout(function () {
        highlightSearch();
        scheduleRestoreScroll();
        restorePendingDocumentSelectAll();
    }, 60);

    window.addEventListener("scroll", function () {
        if (!suppressScrollMark) scheduleScrollStateSave();
    }, { passive: true });
    window.addEventListener("wheel", markUserScroll, { passive: true });
    window.addEventListener("touchstart", markUserScroll, { passive: true });
    window.addEventListener("keydown", function (event) {
        const active = document.activeElement;
        if (active && active.tagName === "TEXTAREA") return;
        const keys = "PageDown PageUp End Home ArrowDown ArrowUp Space";
        if (keys.indexOf(event.key) >= 0) markUserScroll();
    }, true);
    window.addEventListener("beforeunload", saveScrollState);
    window.addEventListener("load", function () {
        setupInteractiveTables();
        scheduleRestoreScroll();
        setTimeout(scheduleRestoreScroll, 320);
        setTimeout(scheduleRestoreScroll, 900);
    });

    if (window.ResizeObserver) {
        const observer = new ResizeObserver(function () {
            scheduleRestoreScroll();
        });
        observer.observe(document.body);
    }

    requestAnimationFrame(openPendingEditUnit);
    setTimeout(openPendingEditUnit, 30);
    setTimeout(openPendingEditUnit, 120);

    restoreScrollState();
    requestAnimationFrame(restoreScrollState);
    setTimeout(restoreScrollState, 80);
    setTimeout(restoreScrollState, 260);
    setTimeout(scheduleRestoreScroll, 900);
})();
