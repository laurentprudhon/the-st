# What a code shape costs in the core's hot path (G8)

Every instruction in `the-st` runs through the same three frames: the machine's `Run` loop, the
instruction's dispatch, and its script. A refactor that adds a frame is a perf change even when it adds
no work, and the custom `SimTask` builder is why.

## The builder's cost is on the suspending path

`SimTask`/`SimTaskBuilder` (a struct awaitable, no boxing) allocates nothing when an `await` completes
synchronously. The cost is the **continuation a suspending await registers**: most instructions suspend
at their first bus cycle, so a frame that is entered per instruction is entered per suspension, and its
cost is the registered continuation, not an allocation in the loop.

Measured: making `ExecuteAsync` `async` only so it could call a boundary helper after the dispatch (the
take of a pending exception) read **+1.18 / +1.23 / +2.09 ms** on the desktop window against the parent,
three interleaved Release pairs, `boot --frames 1400` (child 9.00 / 8.74 / 9.58 ms against parent
7.82 / 7.51 / 7.49). Removing the wrapper — the helper is called by `Run` and by
`SingleStep.StepAsync` one statement after `ExecuteAsync`, which is the same instant — restores parity
without changing a record.

**Rule:** a new `await` frame between the loop and the dispatch is a measurable regression at ~1 ms a
frame; the cheapest correct shape is the one with the fewest frames. If a helper must run at the
boundary, call it from the loops that already are the boundary, not from a wrapper around the dispatch.

## What is free, and what is not

| shape | cost |
|---|---|
| a plain (non-`async`) helper call, a field write, an enum switch | free |
| a `try`/`finally` around an exception entry (~4.5k entries over 800 frames) | free |
| an `#if DEBUG` observer / `internal` instrument field | free in Release (erased) |
| a new `async` frame per instruction (wrapper around the dispatch) | ~+1 ms on the desktop window |
| a `ushort[]`/table-driven dispatch or an interpreter | refused by shape (ADR 0015 §10), not measured |

## Pricing a shape without reading the whole gate

- Three **interleaved** Release pairs, order alternating, `boot --frames 1400` both sides, same `frame_n`.
  Quote the **desktop window** (149 frames a side from `settle_cut`), not the whole run — the boot's own
  frames are cheaper and dilute a real delta.
- A sibling session's boot holding a core inflates both sides; sample `ps -eo pcpu,args | head` and
  `loadavg` before and after. It does **not** manufacture a consistent delta: the host's false red is a
  series that flips sign near the floor, so read the *series*, and a delta of ~1 ms with the same sign in
  all three pairs is the change.
- A `Debug` boot's wall time is an instrument reading (the per-instant digest and the assertions), never a
  G8 number; G8 is Release only.
