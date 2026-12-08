---
paths:
  - "src/SessionManager.Core/**"
  - "tests/**"
  - "samples/**"
---
# Core and tests
- Read spec section 5 and `Docs/DECISIONS.md` before touching import, classification, dates or filters.
- Export data is untrusted and its schema is unofficial: any field may be missing, null or the wrong type. One odd record must not crash the import.
- "Last message" is the latest visible user/assistant `create_time` on the `current_node` parent chain, never `update_time`.
- Unknown stays unknown. Do not replace a missing date, archived flag or membership with a default.
- Parse and validate everything before opening the SQLite transaction, so a failed import leaves the old cache intact.
- Every parser or filter change adds a smoke assertion. Build extra cases (split files, cycles, missing nodes, corrupt JSON) in code or a temp folder; keep `samples/conversations.json` at its five records.
- CSV: quote correctly, and neutralize titles starting with `=`, `+`, `-` or `@`.
