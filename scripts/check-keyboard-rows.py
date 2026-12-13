#!/usr/bin/env python3
"""scripts/check-keyboard-rows.py — the physical grid behind the keyboard panel (#264).

WHAT THIS GRADES, AND WHY IT IS A SCRIPT AND NOT A LOOK

  `research/keyboard-rows.json` is the machine's keyboard as a grid: six rows of slots, each slot a
  matrix position with a width and an offset. The page draws the panel from it, so a slot that goes
  missing is a key that silently leaves the page — and nothing else in the tree can see that, because
  the projection (`keyboard-table`) knows *characters*, not *places*.

  Four rules, each a sentence of the ticket:

    1. every position the reference image prints at appears **exactly once** in the grid — and no slot
       is orphaned: a slot either prints (class `legend` or `keypad`) or is one of the twelve chrome
       keys and five modifiers that print nothing, never something else;
    2. every slot's position exists in the 128-column table the image's decoder indexes;
    3. no row is empty, the rows are in reading order, and within a row the slots do not overlap on the
       keyboard's own axis;
    4. the eighteen `keypad` slots are the machine's eighteen keypad positions, in the matrix's own
       arithmetic (`$63`–`$72` and the `-`/`+` at `$4A`/`$4E`) — the same set `KeyboardPositions`
       carries, derived here rather than copied.

  The classes are the cross-check that keeps the first rule honest: `legend` and `keypad` are the keys
  that print, `chrome` and `modifier` the ones that do not, and the two sets together are the table.

  The reference image is the one the grid was drawn for (`etos256uk.img`, layout `e105f5a25ec0`): the
  UK ISO keyboard, 95 keys. `--image` names another and re-grades the same grid against it, which is the
  whole claim of #264's second conclusion — one grid, every language, legends moved and slots kept.

Usage:
    scripts/check-keyboard-rows.py                 grade against the reference image
    scripts/check-keyboard-rows.py --image NAME    grade against another shipped image
    scripts/check-keyboard-rows.py --rows PATH     grade another grid file
"""

import argparse
import json
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ROWS_PATH = os.path.join(ROOT, 'research', 'keyboard-rows.json')
LAYOUTS_PATH = os.path.join(ROOT, 'research', 'keyboard-layouts.json')

SCHEMA = 'the-st/keyboard-rows/1'

#: The columns an image's decoder indexes: the grid is a subset of these, never of its own numbering.
COLUMNS = 128

#: The widths the panel draws, in key units. Half a key is the grid's own resolution (the source
#: drawing's 54 px), and the space bar is the one key wider than the modifiers.
WIDTHS = (1.0, 1.5, 2.0, 8.5)

#: The keypad, by the matrix's own arithmetic: its twenty keys are `$63`–`$72` plus the `-` and `+`
#: that sit in the main block's run. Eighteen positions, which is `KeyboardPositions.KeypadPositions`.
KEYPAD = set(range(0x63, 0x73)) | {0x4A, 0x4E}

CLASSES = ('legend', 'keypad', 'chrome', 'modifier')

#: What the grid must count on the reference image — the four classes, pinned so a row that moves is
#: seen. 60 + 18 print (the image's 78 positioned characters); 12 + 5 print nothing.
COUNTS = {'legend': 60, 'keypad': 18, 'chrome': 12, 'modifier': 5}

#: The keys whose cap carries a word or a symbol of its own: the ten function keys, Help, Undo, Insert,
#: `Clr Home`, Delete, the four arrows and the five modifiers. Every other cap carries the image's
#: characters, which is why the grid names only these.
NAMED = 24

failures = 0


def check(condition, assertion, measured):
    """One row of the gate: the sentence, and the numbers it was read at."""
    global failures
    print(f"   {'ok  ' if condition else 'FAIL'}  {assertion}")
    print(f"         {measured}")
    if not condition:
        failures += 1


def named(code, charset):
    """Whether the charset names a code — the rule `ProjectionSource.Character` applies.

    Below `$80` a code is its own character; above it, only the charset's table can say, and a code the
    table does not carry prints nothing at that position (ADR 0017 §3.2's residue).
    """
    if code == 0:
        return False
    return code < 0x80 or code in charset


def printing_positions(layout, charset):
    """Every position the image prints at, in either column — the projection's `rows`."""
    return {
        position
        for position in range(COLUMNS)
        if named(layout['norm'][position], charset) or named(layout['shift'][position], charset)
    }


def main(argv):
    parser = argparse.ArgumentParser(description='grade the keyboard grid behind the panel (#264)')
    parser.add_argument('--rows', default=ROWS_PATH, help='the grid file')
    parser.add_argument('--layouts', default=LAYOUTS_PATH, help='the per-image layout table')
    parser.add_argument('--image', default=None, help='grade against this image instead of the reference')
    args = parser.parse_args(argv)

    for path in (args.rows, args.layouts):
        if not os.path.exists(path):
            print(f'FAIL {os.path.relpath(path, ROOT)} does not exist')
            return 1

    with open(args.rows, encoding='utf-8') as handle:
        grid = json.load(handle)
    with open(args.layouts, encoding='utf-8') as handle:
        layouts = json.load(handle)

    image = args.image or grid['reference']['image']
    row = next((r for r in layouts['images'] if r['image'] == image), None)
    if row is None:
        print(f'FAIL {image} is not a shipped image of research/keyboard-layouts.json')
        return 1

    layout = layouts['layouts'][row['layout']]
    charset = {int(code): character for code, character in layouts['charsets'][layout['charset']]['codes'].items()}
    for column in ('norm', 'shift'):
        layout[column] = bytes.fromhex(layout[column])

    print(f'check-keyboard-rows — #264: the panel\'s grid, graded against {image} (layout {row["layout"]})')
    print()

    # ---- the shape ---------------------------------------------------------------------------
    print('1. the grid — six rows, in reading order, no overlap on the keyboard\'s axis')
    rows = grid['rows']
    check(grid.get('schema') == SCHEMA,
          f'the file is `{SCHEMA}`',
          f'{grid.get("schema")}')

    slots = [slot for one in rows for slot in one['slots']]
    check(len(rows) == 6 and all(one['slots'] for one in rows),
          'six rows, and not one of them empty — a row with no slot is a line the page draws and nothing sits on',
          ', '.join(f"{one['name']} {len(one['slots'])}" for one in rows))

    overlaps = []
    for one in rows:
        previous = None
        for slot in one['slots']:
            if previous is not None and (slot['left'] < previous['left'] or slot['left'] < previous['left'] + previous['width']):
                overlaps.append((one['name'], previous['position'], slot['position']))
            previous = slot
    check(not overlaps,
          'within a row the slots run left to right and never overlap — the page\'s own flex order is the keyboard\'s',
          'no slot overlaps its neighbour' if not overlaps else f'{overlaps}')

    # ---- the positions -----------------------------------------------------------------------
    print()
    print('2. the positions — every one inside the 128-column table, and none shared by two slots')
    positions = [slot['position'] for slot in slots]
    outside = sorted({position for position in positions if not 0 <= position < COLUMNS})
    check(not outside,
          f'every slot\'s position is a column of the image\'s table (0–{COLUMNS - 1})',
          f'{len(slots)} slot(s), {len(set(positions))} distinct position(s)' + (f', outside: {outside}' if outside else ''))

    shared = sorted({position for position in positions if positions.count(position) > 1})
    check(not shared,
          'a position appears exactly once — two slots on one position is two keys for one cell, and the second never receives a key',
          f'{shared} shared' if shared else f'{len(slots)} slots on {len(set(positions))} positions')

    # ---- the classes, against the image's own table ------------------------------------------
    print()
    print('3. the classes — the ones that print are the ones the image prints at, and only those')
    prints = printing_positions(layout, charset)
    printing_slots = {slot['position'] for slot in slots if slot['class'] in ('legend', 'keypad')}
    silent_slots = {slot['position'] for slot in slots if slot['class'] in ('chrome', 'modifier')}

    check(printing_slots == prints,
          'the `legend` and `keypad` slots are exactly the positions the image prints at — every one present, none invented',
          f'{len(printing_slots)} slot(s) against {len(prints)} printing position(s): '
          + ('the same set' if printing_slots == prints else f'missing {sorted(prints - printing_slots)}, extra {sorted(printing_slots - prints)}'))

    check(not (silent_slots & prints),
          'no `chrome` or `modifier` slot prints at its position in this image — the kind and the table agree',
          f'{len(silent_slots)} silent slot(s), {len(silent_slots & prints)} of them printing')

    check(printing_slots | silent_slots == set(positions),
          'the four classes cover every slot, and nothing else does — the grid has no unclassified key',
          f'{len(printing_slots)} + {len(silent_slots)} = {len(positions)}; classes {sorted({slot["class"] for slot in slots})}')

    stray = sorted({slot['class'] for slot in slots} - set(CLASSES))
    check(not stray,
          f'the classes are `{"`, `".join(CLASSES)}`',
          f'{sorted({slot["class"] for slot in slots})}')

    # ---- the keypad --------------------------------------------------------------------------
    print()
    print('4. the keypad — eighteen slots, in the matrix\'s own arithmetic')
    keypad = {slot['position'] for slot in slots if slot['class'] == 'keypad'}
    check(keypad == KEYPAD,
          'the `keypad` slots are the machine\'s eighteen keypad positions ($63–$72, and the - and + at $4A/$4E)',
          f'{len(keypad)} slot(s): ' + ', '.join(f'${position:02X}' for position in sorted(keypad)))

    # ---- the sizes ---------------------------------------------------------------------------
    print()
    print('5. the sizes — half a key\'s resolution, and the space bar the only 8.5')
    width_list = sorted({slot['width'] for slot in slots})
    check(set(width_list) <= set(WIDTHS),
          'every width is one the panel draws — 1, 1.5, 2 or the space bar',
          ', '.join(f'{width:g}u x {sum(1 for slot in slots if slot["width"] == width)}' for width in width_list))

    heights = sorted({slot.get('height', 1) for slot in slots})
    check(set(heights) <= {1, 2},
          'a slot is one row tall or two (Return and the keypad\'s Enter), never a third',
          f'heights {heights}, {sum(1 for slot in slots if slot.get("height") == 2)} two-row key(s)')

    # ---- the keypad's geometry ----------------------------------------------------------------
    print()
    print('6. the keypad\'s place — one rectangle: four columns of one unit, the same left edge in every row')
    keypad_slots = [slot for slot in slots if slot['class'] == 'keypad']
    columns = sorted({slot['left'] for slot in keypad_slots})
    pitch = {round(columns[index + 1] - columns[index], 2) for index in range(len(columns) - 1)}
    check(len(columns) == 4 and pitch == {1.0},
          'the keypad has four columns, one key unit apart — a column that slips half a unit is a pad that '
          'leans (#308: the tall -/+/Enter column sat at 22.5 while the number row\'s sat at 22.0)',
          f'column lefts {columns}, pitches {sorted(pitch)} '
          '(measured on the reference photograph: key faces 2 143 / 2 252 / 2 360 / 2 469 px, '
          'pitch 108.7 px against the main block\'s 108.4 px a unit)')

    off_grid = sorted({slot['left'] for slot in keypad_slots} - set(columns))
    check(not off_grid,
          'and every keypad slot\'s left edge is one of those four — no fifth column hiding in a row',
          f'{len(keypad_slots)} keypad slot(s) on {len(columns)} column(s)' + (f', off-grid: {off_grid}' if off_grid else ''))

    tall = [slot for slot in keypad_slots if slot.get('height', 1) == 2]
    check(len(tall) == 1 and tall[0]['left'] == columns[-1],
          'the pad\'s one two-row key (Enter) is in the last column, so the tall key is the column\'s own '
          'and the row beside it is not drawn around it',
          f'{len(tall)} two-row keypad key(s), lefts {[slot["left"] for slot in tall]}')

    # ---- the counts --------------------------------------------------------------------------
    print()
    print('7. the counts — the four classes pinned, so a row that moves is seen')
    counted = {name: sum(1 for slot in slots if slot['class'] == name) for name in CLASSES}
    check(counted == COUNTS,
          f'the grid is {len(slots)} slots: ' + ', '.join(f'{COUNTS[name]} {name}' for name in CLASSES),
          ', '.join(f'{name} {counted[name]}' for name in CLASSES))

    # ---- the names ---------------------------------------------------------------------------
    print()
    print('8. the names — a key whose cap carries a word, and a key that prints, never both and never neither')
    named = {slot['position']: slot['name'] for slot in slots if 'name' in slot}
    nameless = [slot for slot in slots if 'name' not in slot]
    check(all(isinstance(name, str) and name.strip() for name in named.values()),
          'every name is a word the page can draw — the ten function keys, Help, Undo, Insert, Clr Home, Delete, the arrows, the modifiers',
          f'{len(named)} named slot(s): ' + ', '.join(sorted(set(named.values()))))

    blank = sorted(slot['position'] for slot in nameless if slot['position'] not in prints)
    check(not blank,
          'a slot with no name prints at its position — a nameless key with no legend is a blank key on the page',
          f'{len(nameless)} nameless slot(s), {len(blank)} of them silent' + (f': {[f"${position:02X}" for position in blank]}' if blank else ''))

    check(len(named) == NAMED,
          f'{NAMED} slots carry a name — the physical keys whose cap is a word, and no others',
          f'{len(named)} named, {len(nameless)} nameless')

    print()
    if failures == 0:
        print(f'keyboard-rows PASS — {len(slots)} slots in six rows, the image\'s {len(prints)} printing positions '
              'each exactly once, no slot orphaned, and the eighteen keypad keys where the matrix puts them')
        return 0

    print(f'keyboard-rows FAIL — {failures} assertion(s)')
    return 1


if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))
