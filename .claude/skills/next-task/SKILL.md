---
name: next-task
description: Build the next task from Docs/BACKLOG.md, or the task ID given.
argument-hint: "[task ID, e.g. T03]"
disable-model-invocation: true
---
Task: $ARGUMENTS (if empty, the first unchecked task in `Docs/BACKLOG.md` whose dependencies are done).

1. Read the task, its spec sections and `Docs/DECISIONS.md`.
2. If an open question blocks the task, or the spec leaves visible behavior undefined, ask the user and record the answer in `Docs/DECISIONS.md` before coding.
3. Implement only this task, with smoke assertions for Core behavior.
4. Run `/check` until it passes.
5. Run the `spec-reviewer` agent on the change. Fix real problems, then run `/check` again.
6. Tick the task in `Docs/BACKLOG.md`. If it needs manual UI testing, add "(UI untested)" until the user confirms.
7. Tell the user what now works, what they should try by hand, and what is next. Do not commit unless asked.
