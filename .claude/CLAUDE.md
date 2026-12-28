# Polhem.AI.Apple — guidance for coding agents

## Language

- Everything maintained together is written in **English**: source code (C# and Swift), XML documentation, comments,
  test method names and their `DisplayName` text, commit messages, and the files under `.claude/`.
- This overrides any personal or user-level setting that asks for another language for prose. Replies in a
  conversation may still follow the user's language.
- User documents are bilingual (`name.md` and `name.zh-TW.md`); change both files together.

## Project overview

`Polhem.AI.Apple` is a `Microsoft.Extensions.AI` `IChatClient` for Apple's on-device Foundation Models.

- The framework is Swift-only, so `native/AppleIntelligenceBridge.swift` exposes a small C ABI and
  `src/Polhem.AI.Apple/Interop/NativeMethods.cs` calls it. **The two sides must change together**: the function
  signatures, the `Availability` and `Status` values (`BridgeAvailability`, `BridgeStatus`) and the request JSON
  (`BridgeRequest`, `BridgeTurn`, `BridgeAttachment`, `BridgeTool`, `BridgeToolCall`).
- The build of `src/Polhem.AI.Apple` runs `native/build.sh` on macOS; `native/build.sh` says which Xcode it needs.
  The package carries the library under `runtimes/osx-arm64/native`, and packing fails without it (PAI9002).
- **Version**: `src/Directory.Build.props`, the only place it is declared.
- **Dependencies**: only `Microsoft.Extensions.AI.Abstractions`, at the lowest version the package supports.
  `src/Directory.Build.targets` (PAI9001) enforces it. Do not add a package reference without asking. The package must
  not depend on the Polhem framework.
- **Tests never ask a real model for an answer.** The client is tested over `ScriptedBridge`; `NativeBridgeTests` only
  checks loading and the unavailable path.
- **Downstream**: Polhem MD (`polhem-dev/polhem-md`) uses the client. Changing what it exposes changes what it sees;
  say so in the pull request.

## Build and test

```bash
dotnet build Polhem.AI.Apple.slnx --configuration Release
dotnet test Polhem.AI.Apple.slnx --configuration Release --no-build
# The parts of the native bridge that run without the model
native/test.sh
# Relative links of the documents, with a clone of polhem-dev/.github next to this repository
../.github/actions/check-md-links/check-md-links.sh
```

## Workflow

- How changes reach `main`, and who merges them, is the polhem-dev organization's contributing guide,
  <https://github.com/polhem-dev/.github/blob/main/CONTRIBUTING.md>: contributors work from a fork and open a pull
  request, and only the maintainer merges. `main` is protected, so nothing is pushed to it directly.
- Every change reaches `main` through a pull request. Agents name their branches `claude/<topic>`.
- Build and test locally before pushing when the environment allows it.
- **Never push a `v*` tag without the user's explicit consent.** Once publishing is set up it publishes the package
  to nuget.org, and a published package cannot be withdrawn.
- Never change a test or the source code just to make a check pass.

## Local working documents

- `local/` at the repository root is ignored by git. Keep plans, drafts and personal notes there.
- Never commit anything under `local/`, never add it with `git add -f`, and never link to it or name a file in it from a
  committed file.
- Work other maintainers need to see belongs in a GitHub issue or pull request.
