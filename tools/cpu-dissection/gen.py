#!/usr/bin/env python3
"""Generates the two variant CPU sources that cannot be expressed as a compile-time switch.

The A/B variants are the machine's own files, linked straight from `src/` and never copied. Two
variants do have to be different *code*:

  C  (Sync)   — the same instruction set with no async at all: every `await` is deleted, every
                `SimTask<T>` becomes `T` (a forwarder keeps its body, so its leaf's type is what it
                returns), every `SimTask` becomes `void`, and the waits become direct calls on the
                bench's own sync verbs. `B - C` is then the price of the state machine itself.
  D  (Folded) — the same async code with the bus helpers folded into one leaf, so a bus cycle costs
                one suspended frame instead of three. `A - D` was the price of the extra frames until
                #62 landed the fold: since then A *is* folded and D is a control that must equal it.
                To re-run the pre-#62 contrast, check the sources of record out of `115da43` first.

Both are generated from the sources of record, so they cannot drift from the CPU they price. The
generator is a deletion, not a translation: where a shape has no meaning without a task (a `return` of
one, a switch over tasks, a ternary of them), the code of record says it in statements — which is why
the dispatch (`M68000.cs`) and the line entries (`M68000.Scripts.cs`) read the way they do (#172, #201).

    python3 gen.py            # writes Gen/Sync/ and Gen/Folded/
"""

import pathlib
import re

HERE = pathlib.Path(__file__).resolve().parent
SRC = HERE.parent.parent / "src" / "TheST.Machine" / "Cpu"

# The class's own indent (4 spaces) for a method the stripper made `void`, and the line that closes its
# body: every file in the core is `dotnet format`-clean, so this is exact. The pass runs *after* the
# types are stripped, so the header it looks for is the one the stripper wrote.
VOID_HEADER = re.compile(r"^    (?:static |internal |private |public )*void \w")


def read(name: str) -> str:
    return (SRC / name).read_text()


def strip_async(text: str) -> str:
    # #168 replaced the BCL's `ValueTask` with the machine's own `SimTask`: the coroutine is a struct
    # with a state-machine builder, and the variant's rule is unchanged — a value-returning call keeps
    # its value, a void one becomes `void`. The `await` keyword goes last, and the two wait shapes are
    # rewritten to the bench's sync verbs *before* it (a discarded awaiter would never move the clock).
    text = text.replace("await WaitFor(", "WaitForSync(")
    text = text.replace("await WaitUntil(", "WaitUntilSync(")
    text = re.sub(r"async SimTask<([^>\n]+)> ", r"\1 ", text)
    text = re.sub(r"(?<![\w.])SimTask<([^>\n]+)> ", r"\1 ", text)
    text = re.sub(r"async SimTask ", "void ", text)
    text = re.sub(r"(?<![\w.])SimTask ", "void ", text)
    text = text.replace("await ", "")
    return text


def void_returns(text: str) -> str:
    """C# has no void-valued expressions, and variant C's methods are all void: a `return E;` inside
    one is not a statement the compiler accepts. It becomes `{ E; return; }` — the block keeps the
    exit inside an `if (...) return E;` and is legal wherever the `return` was — and `return default;`
    (a task that is nothing) becomes a bare `return;`. Nothing is rewritten in a method that still
    returns a value, which is why this pass reads the header indent rather than the whole file."""
    lines = text.split("\n")
    out: list[str] = []
    i = 0
    while i < len(lines):
        line = lines[i]
        if VOID_HEADER.match(line) and "(" in line and "=>" not in line:
            out.append(line)
            i += 1
            while i < len(lines) and lines[i] != "    }":
                body = re.sub(r"\breturn default;", "return;", lines[i])
                body = re.sub(r"\breturn (?!;)(.+?);", r"{ \1; return; }", body)
                out.append(body)
                i += 1
            continue
        out.append(line)
        i += 1
    return "\n".join(out)


def main() -> None:
    # The CPU is six partial files of one class (#78 split it into its die's blocks). Gen processes
    # every one of them: a variant that carried only two would be a bench against another core.
    sources = sorted(p.name for p in SRC.glob("M68000*.cs"))
    text = {name: read(name) for name in sources}

    def renamed(t: str, space: str) -> str:
        return t.replace("namespace TheST.Machine.Cpu;", f"namespace {space};")

    # ---- C: no async at all ----------------------------------------------------------------
    sync: dict[str, str] = {}
    for name, t in text.items():
        t = strip_async(t)
        t = void_returns(t).replace("_ = Run();", "Run();")
        sync[name] = renamed(t, "TheST.Machine.Cpu.Sync")

    # ---- D: the folded shape, which since #62 *is* the shape of record ----------------------
    # The bus's helpers are folded into one leaf in the core itself (A − D is spent: `A is folded and
    # D is a control that must equal it`, README). D is therefore the sources unchanged, in its own
    # namespace — the pre-#62 contrast reproduces by checking the sources of record out of 115da43.
    folded: dict[str, str] = {}
    for name, t in text.items():
        folded[name] = renamed(t, "TheST.Machine.Cpu.Folded")

    for variant, files in (("Sync", sync), ("Folded", folded)):
        target = HERE / "Gen" / variant
        target.mkdir(parents=True, exist_ok=True)
        for stale in target.glob("*.cs"):     # a file the core no longer has is not a variant's
            if stale.name not in files:
                stale.unlink()
        lines = 0
        for name, body in files.items():
            (target / name).write_text(body)
            lines += body.count("\n")
        print(f"wrote {target.relative_to(HERE)}/ ({lines} lines, {len(files)} files)")


if __name__ == "__main__":
    main()
