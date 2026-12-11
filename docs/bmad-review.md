# BMad review of the renderer

Run with `bmad-review` (lenses: adversarial, edge-case-hunter, verification-gap) over the package source and the parser checks.
The three lenses returned about 100 raw findings. Each was read against the code; the ones that were real and harmful were fixed.

## Fixed
- Parser: recursion depth limit (hostile nesting overflowed the stack), `\u` and `\r` escapes, stray closing bracket swallowing later statements, last line without a newline (`SetText(text, complete: true)`).
- Runtime: a successful mutation did not refresh queries; Query cache key collided for nested arguments; failed or null query results were retried every render; division by zero and NaN reached the UI; `@Round` digits out of range threw; descending sort reversed ties; a faulty host handler aborted the remaining action steps.
- Renderer: a component containing itself overflowed the stack; `@OpenUrl` opened any scheme (now http/https only); clicking a button right after typing could destroy the button before pointer-up (rebuilds are deferred); stale form fields were sent with later actions; tab selection reset while tabs streamed in; bare-array chart series were ignored; Eval errors blanked the UI; font and EventSystem fallbacks for other Unity versions.
- Verification: parser/runtime checks extended (mutations, query failures, nested keys, operators, cycles, streaming stability), Unity EditMode tests for the renderer, CI for the parser checks.

## Known and left alone
- Every chunk re-parses the whole text (O(n^2)); fine for answer-sized text, not for very long streams.
- Index access (`rows[0]`) and `//` comments are not in the spec pages read, so they are not parsed.
- One flat store for form values, so field names are assumed unique across forms.
- Select cycles on click instead of opening a dropdown; Input validation rules are ignored.
