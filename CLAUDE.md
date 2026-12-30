# Working in this repo

## Code philosophy

- **DRY (Don't Repeat Yourself).** Eliminate duplication by creating reusable, consistent components and shared logic. Maintain a single source of truth so changes are made once, reducing complexity, errors and maintenance overhead.

- **Self-Documenting Code (strict).** Write code that clearly communicates its intent through meaningful names, simple structures and expressive methods. Code should explain what it does and why without relying on excessive comments or external documentation.

- **Clarity, Consistency and Maintainability.** Prioritize readable, reusable and intuitive code over clever or overly complex solutions. Make it easy for others (and your future self) to understand, extend and maintain the code with confidence.

- **Leave the codebase better than you found it.** If working in a branch or PR, tidy up code surrounding your change. Don't just stick in the feature and force it to work in the current environment; consider the architecture and how your changes affect it. Assess whether your change improves or worsens the design and maintainability of the codebase, and see whether your feature would benefit from a refactor of the surrounding code. If you see a better way to do something, at least consider it.


## Writing code

These rules apply to all code you write. In a review, they apply to every function in the diff. If you spot problems outside the area you're working on, mention them; don't fix them unless the task is a refactor.

**Start from deletion.** For each comment, docstrings included, ask "could the code say this?", not "is this comment true or useful?". If it could, change the code and delete the comment. Keep a comment only for a *why* the code can't express: a non-obvious reason, an outside constraint, or domain jargon.

Ways to make a comment unnecessary:
- **Units:** use a named type (`Seconds = NewType("Seconds", float)`) or a parameter name (`retention_minutes`) instead of "in seconds" or "0 to 1".
- **A condition:** give it a name (`record_missing = …`, `transfer_started = …`).
- **A magic number:** make it a named constant (`PROGRESS_EVENT_INTERVAL`).
- **A special value or flag:** split the function (`serve(job, zipped=True)` → `serve_zip(job)` and `serve_track(job)`).
- **A hidden return value:** split it into an action and a query (`claim(job)` + `is_claimed(job)`).

Checks on the design:
- **Judge a name where it's called.** `from x import y` drops the module, so a name must make sense without its file.
- **Read every caller.** If callers undo part of what a function returns, narrow the function. If callers all compute its input the same way, let it take the raw values.
- **Name a repeated sequence once,** even if it's only two lines.
- **Say each fact once,** on the thing that owns it. Never name callers in a comment; that goes stale.

