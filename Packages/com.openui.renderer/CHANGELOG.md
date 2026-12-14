# Changelog

## 0.9.0
- Parser: comments, single-quoted strings, index access, multi-line statements, Markdown fences and stored-message markers.
  A statement is accepted when a newline ends it; pass `complete: true` with the last chunk.
- Runtime: mutation results (`status`, `data`, `error`), form scope, validation rules and messages, gap tokens.
- Renderer: dropdown Select, Callout bound to a `$variable`, form validation before a primary button runs, Stack/Card `align`, `justify` and `wrap` (rows),
  aligned table rows, `ResetSession()` for a new assistant message, a layout group added when the host has none.
- Query refresh interval (fourth argument) refetches while playing.
- Fixes: an open Select overlapped the block below it; Callout auto-hide timers; stale edit errors.
- Not covered yet: asynchronous queries, restoring form state from a stored message, table pagination, several library components
  (see the README coverage table).

## 0.1.0
- First version: streaming parser, evaluator and uGUI renderer for OpenUI Lang 1.0.
