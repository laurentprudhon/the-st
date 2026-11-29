# 9.9 — A fixture whose model table must fail

The negative test for the model-table check: every row below is wrong in one of the three ways the check exists to
catch.

> **In one page.** This file is not a chapter.

## 1. A table with three bad cells

| part | state | code | register row | declared |
|---|---|---|---|---|
| the check | `probably` | `Nowhere.cs` | Z99 | `because` |

*Sources: `scripts/check-book-sources.py` (`check_model_table`).*

## Where this comes from

1. `scripts/verify-book.sh` — the wrapper that runs this fixture and expects it to fail.
