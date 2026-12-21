# The corpus's two dumps, and what neither of them can see

`cpu-tests --corpus mame` carries two per-record dumps beside its pass/fail columns. Both are Debug
instruments, both are cheap, and neither is a general "what did the machine do" log — reading them as one
is how a placement change gets reported as "nothing moved".

## `--clocks FILE` — the whole corpus, one line per record

A header line, then 317 501 lines for the 127-file MAME corpus: `file, name, length, our_bus,
our_internal, our_total`, then the frame columns (`frame_pc`, `fetch_ptr`, `pc_counter`, `ir_addr`,
`refetched`, `trailing`, `vector`). It is a *summary per record*, so it answers "did any record's counts
change" and "which column moved" — the column-by-column diff is the procedure in
`references/field-retirement.md`.

## `--reads FILE` — one file at a time, and it short-circuits

`--reads` returns **before** the corpus loop: it dumps `files[0]` and exits. So a combined
`--clocks X --reads Y` run writes only `Y` (the first file), never `X`, and still exits 0 — the tell is a
missing clocks file beside a successful run. A whole-corpus reads comparison is a loop:

    for f in tests/680x0/mame/*.json; do
        b=$(basename "$f" .json)
        validation-harness cpu-tests --corpus mame --dir tests/680x0/mame --quiet \
            --file "$b" --reads "out/reads/$b.txt"
    done

`--file` matches a **substring of the opcode name**, so a fragment names a family when one is all you
want. Dump both trees with the same loop and compare with `diff -rq` (127 files, 317 500 lines) — not
with `cmp` on a concatenation, which cannot say *which* file moved.

**The partial dump it leaves is a file of real rows, so delete it before the real run.** A short-circuited
`--reads` writes 2 500 plausible lines for one file; two trees dumped that way compare **equal** while
1/127th of the corpus has been looked at, which is a false "identical" proof of exactly the kind this file
warns about. Write the loop's output into its own directory named in the record (`out/reads/`), and never
`cmp` a path a combined run may have written.

## What both are blind to

Neither dump records *where inside an instruction* an access sits. A change that issues the same fetch
addresses with the same clock counts in a different order leaves both byte-identical while
`run.digest`/`run.stream` move. So a placement correction is proved by **the pair moving with both dumps
equal**: that combination is the finding, not a contradiction, and it is the sentence to put in the record
and the bless ask. A session that quotes only the dumps as "nothing moved" has quoted the wrong
instrument for that ticket's question.
