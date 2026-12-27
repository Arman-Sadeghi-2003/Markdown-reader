# Project instructions for agents

These instructions apply throughout this repository.

## Scope and context efficiency

- Match investigation and validation to task complexity and risk. For a small
  change, locate the relevant code, make the change, and run targeted checks.
- Use targeted searches and bounded reads; avoid whole-repository dumps,
  repeated reads of unchanged files, and unrelated refactoring.
- Exclude `MarkdownReader/Web/libs/`, fonts, binary assets, generated files,
  build outputs and dependency directories from routine searches. Inspect them
  only when directly relevant; prefer filenames or metadata over full contents.
- Read archived issues, design specifications and implementation plans only
  when the task depends on them. Use headings or targeted searches first.
- Keep command output bounded. Escalate to broader tests or investigation when
  risk, failures or the requested scope justify it.
- Read-only questions do not require documentation edits, changelog entries or
  builds. For actual changes, retain the governance requirements below.
- Stop when the requested work and appropriate validation are complete; report
  any remaining uncertainty or checks not run.

## Keep documentation current

- Update all documentation affected by a change in the same task as the change.
- Keep descriptions, examples, shortcuts, setup steps, and implementation status
  consistent with the actual application.
- Review only affected sections of `README.md` and `docs/` before finishing.
  Clearly distinguish proposed features from implemented behavior.

## Record every change

- Record every change, including documentation changes, in the root
  `CHANGELOG.md` before finishing the task.
- Add entries under `Unreleased` until a release version is assigned. Describe
  what changed and its effect; preserve existing release history.

## Confirm and approve discovered issues

When discovering an issue or bug:

1. Verify the finding with reproducible steps or concrete evidence. Distinguish
   confirmed behavior from assumptions and describe the impact.
2. Present the evidence and proposed next step to the developer and obtain their
   explicit approval before registering or fixing the finding. Approval already
   given for that specific finding in the current conversation is sufficient.
3. After approval, add the finding to `docs/ISSUE_FEATURE_REGISTER.md`. Include an
   ID, title, type, status, affected area, evidence or reproduction steps, expected
   and actual behavior, impact, developer approval reference, and proposed action.
4. Keep the entry current as work proceeds. Record the resolution and validation
   when it is fixed, and add the change to `CHANGELOG.md`.

While approval is pending, continue independent authorized work. Do not treat
silence as approval or enter unapproved findings into the register.

Use `docs/ISSUE_FEATURE_REGISTER.md` for newly approved findings. Preserve the
existing history in `docs/archive/LEGACY_ISSUES.md`; link to existing entries when relevant
instead of duplicating them.

## Documentation ownership

Use `docs/ARCHITECTURE.md` for implemented architecture, `docs/USER_GUIDE.md` for usage, `docs/DEVELOPMENT.md` for engineering procedures, and `docs/design/` for proposed designs. Preserve archived evidence and link rather than duplicate it.
