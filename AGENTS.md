# Project instructions for agents

These instructions apply throughout this repository.

## Keep documentation current

- Update all documentation affected by a change in the same task as the change.
- Keep descriptions, examples, shortcuts, setup steps, and implementation status
  consistent with the actual application.
- Review `README.md` and the relevant files in `docs/` before finishing. Clearly
  distinguish proposed features from implemented behavior.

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
