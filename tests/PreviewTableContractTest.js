const fs = require("fs");
const path = require("path");

const root = path.resolve(__dirname, "..");
const source = fs.readFileSync(path.join(root, "Resources", "preview.js"), "utf8");
let failures = 0;

function section(start, end) {
    const from = source.indexOf(start);
    const to = source.indexOf(end, from + start.length);
    if (from < 0 || to < 0) {
        fail("missing section " + start);
        return "";
    }
    return source.slice(from, to);
}

function expect(condition, name) {
    if (condition) return;
    fail(name);
}

function fail(name) {
    failures++;
    console.error("FAIL: " + name);
}

const plus = section("function makeTablePlus", "function setupTableControls");
const setup = section("function setupTableControls", "function plainTableCellText");
const positioning = section("function positionTableControls", "function positionTableResizers");
const hitTesting = section("function nearestTableHandle", "function handleTablePointerMove");

expect(plus.includes('button.addEventListener("click", run, true)'), "add command uses one standard click event");
expect(!plus.includes('button.addEventListener("pointerup", run, true)'), "pointerup cannot compete with the horizontal scrollbar");
expect(!plus.includes('button.addEventListener("pointerdown", run, true)'), "pointerdown never executes add command");
expect(setup.includes('"md-table-plus-bottom"') && setup.includes('"tableappendrow"'), "bottom edge appends a row");
expect(setup.includes('"md-table-plus-right"') && setup.includes('"tableappendcolumn"'), "right edge appends a column");
expect(!setup.includes("md-table-plus-top"), "top add control removed");
expect(!setup.includes("md-table-plus-left"), "left add control removed");
expect(!positioning.includes("md-table-plus-top") && !positioning.includes("md-table-plus-left"), "removed controls are not positioned");
expect(!hitTesting.includes("md-table-plus-top") && !hitTesting.includes("md-table-plus-left"), "removed controls cannot steal drag hit testing");
expect(source.includes('handle.classList.add("md-table-row-mover")'), "left row move handles remain enabled");
expect(source.includes('handle.addEventListener("pointerdown", beginTableMove, true)'), "row and column drag starts on pointerdown");
expect(source.includes('"tablemoverow:"') && source.includes('"tablemovecolumn:"'), "drag operations still write back to Markdown");
expect(source.includes('const pendingTableOperationKey = previewScrollKey + ":pending-table-operation"'), "structural operations survive cell-edit rerender");
expect(source.includes("changed && savePendingTableOperation(unit, command)"), "pending cell edit is committed before a structural operation");
expect(source.includes("resumePendingTableOperation();"), "queued table operation resumes after rerender");
expect(positioning.includes("wrapRect.bottom - unitRect.top + 8"), "bottom add control sits below the scroll container");
expect(source.includes('wrap.addEventListener("pointerdown", beginTablePan, true)'), "table body supports left-button horizontal panning");
expect(source.includes("state.wrap.scrollLeft = state.scrollLeft - dx"), "table panning changes horizontal scroll position");

if (failures > 0) process.exit(1);
console.log("Preview table interaction contract test passed.");
