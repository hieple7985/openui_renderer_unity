<!-- bmad:context -->
<!-- Verified 2026-12-11 against 2681e39. Managed by bmad-project-context; edits inside this block are replaced on refresh. Keep anything you want preserved outside the markers. -->

## openui_renderer_unity

Unity uGUI renderer for OpenUI Lang 1.0 (Burn The Chat, Renderer track, entries close Dec 20). C#, UPM package in `Packages/com.openui.renderer`; the parser and evaluator in `Runtime/Parser` have no Unity dependency. Submission steps: `SUBMISSION.md`.

## Policy

- Never push to main without the user asking; this repo is public, so keep secrets and personal data out of commits.
- Never edit `_bmad/` or `.agents/`; they are managed by `npx bmad-method update`.

## Where things are

- Parser and evaluator: `Packages/com.openui.renderer/Runtime/Parser/`; uGUI renderer: `Runtime/Renderer/OpenUIRenderer.cs`; demo: `Runtime/OpenUIDemo.cs`.
- Review notes and known gaps: `docs/bmad-review.md`.

## Running and verifying

- Parser and runtime checks: `dotnet run --project tests/ParserCheck` (also run by CI).
- Renderer tests need a Unity project that lists `com.openui.renderer` under `testables`; run them in Unity 6000.3 with `-runTests -testPlatform EditMode`. The repo itself is not a Unity project.
- Verify Unity-side changes by compiling and running in a headless Unity run, never with a `dotnet build` of the package files: it reported no errors on code that did not compile.

## Conventions that differ from defaults

- Put test code that has a `Main` or a csproj outside `Packages/`: Unity compiles every `.cs` inside a package.
- Keep `Runtime/Parser` free of `UnityEngine`; `tests/ParserCheck` compiles it with plain .NET.

## Known pitfalls

- A global gitignore on this machine ignores any path ending in `~` (such as `Tests~/`); new test folders there silently stay out of commits.
- Rebuilding the UI inside a button's click handler destroys the button mid-dispatch; use `RequestRebuild()`.
<!-- /bmad:context -->
