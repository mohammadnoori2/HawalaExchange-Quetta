# Build and test output hygiene

- Keep the currently running application, IIS and Cloudflared running unless the user explicitly asks to stop them.
- For checks that need isolated output, reuse `-p:OutputPath=obj/codex-check/bin/` across projects. Do not create a new dated output directory for each task.
- Run builds/tests sequentially when they share an output directory.
- Keep browser snapshots and diagnostics under ignored `obj` folders. Retain only useful current evidence.
- Use `tools/Clear-OldBuildOutputs.ps1` to preview cleanup; use `-Apply` only when cleanup is authorized. It protects normal Debug/Release output, current appearance checks, reusable codex-check output, QA folders, locked files and directories containing data/backups.
- Never run a repository-wide `git clean -xfd` or delete upload, database, backup, deployment or published application directories as part of build cleanup.
