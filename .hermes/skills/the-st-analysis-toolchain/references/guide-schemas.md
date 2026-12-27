# Guide diagrams: SVG schemas for a reversible-C book

When the guide needs schemas explaining data structures and code logic, add them as static SVG
files under `<guide>/schemas/` and embed them in the chapter they explain.

## Recipe

1. **Read the facts before drawing.** Pull field names, offsets and call names from the shipped
   project's `declarations` (struct definitions, enums) and the tracked source headers
   (`include/*.h`, the source function's `file:line`), never from memory. A diagram that asserts
   an offset the declaration does not carry is a wrong fact.
2. **One file per idea**, named `NN-topic.svg` following the chapter order (e.g.
   `01-memory-map.svg`, `12-screen-bitplanes.svg`, `16-disk-rw-stack.svg`), viewBox about 960
   wide and a height that fits the content.
3. **Self-contained and theme-proof:** a `<rect>` background in a light cream (e.g. `#fcfbf7`),
   dark ink text, explicit font-family (`Segoe UI` for prose, a monospace stack for code),
   a `<defs>` arrow marker. No external CSS, fonts, scripts or images; it renders on GitHub and
   in local previews alike.
4. **Write a tiny drawing helper** (`Svg` with `box`, `arrow`, `text`, `note`, `save`) rather than
   hand-writing coordinates in every file: kind colours (node blue, data amber, code green,
   warning red, neutral grey), title + bullet lines, arrow labels. This keeps the 20+ diagrams
   consistent and quick to regenerate after a wording fix.
5. **Embed beside the chapter** with an alt text and an italic numbered caption:

   ```markdown
   ![The ST address map](schemas/01-memory-map.svg)

   *Figure 1.1 — the 68000's address space: vectors at 0, low variables, the TPA, the ROM at 0x00E00000, and the hardware registers.*
   ```

   Keep a `schemas` index table in the guide's `README.md` (file + chapter).
6. **Preview before shipping:** serve the guide directory with
   `python3 -m http.server <port>` in the background, open
   `http://127.0.0.1:<port>/schemas/NN-topic.svg` in the browser and inspect a screenshot for
   overlapping/clipped text; `file://` tabs may not render the SVG. Kill the server afterwards.

## Pitfalls

- **The citation check reads every `*.md`, captions included.** A caption with a five-or-more-hex
  `0x` address that is not in the project (`0x00FF8000`) is an unresolved address token; write
  `$FF8000`, a name, or an address the project carries instead. A backticked bare prefix such as
  `` `sub_` `` or `` `run_` `` counts as an unresolved symbol mention; write it in plain text or
  name a concrete placed symbol.
- **`check-citations` does not read the SVG files**, so diagram text is not graded — keep it
  accurate yourself (offsets, register names, counts).
- **Counts in diagrams must be the measured ones.** Use the shipped project's census/declaration
  counts; if a code change moves them, regenerate the diagrams with the same pass as the text
  (a stale bar in a figure is as wrong as stale prose).
- **Do not draw what the project does not know.** Say "unknown bytes are listed by the CFG"
  rather than inventing a name; show the measured split instead of guessing.
- **Keep box text inside its box**: estimate ~6 px per character at 11–12 px font; widen the box
  or shorten the line, then preview the rendered SVG.
