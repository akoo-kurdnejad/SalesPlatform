---
name: new-adr
description: Write a new Architecture Decision Record in docs/adr, or append an Amendment to an existing one, following this repository's numbering, template and index. Use when an architectural decision must be recorded or changed.
argument-hint: "<title> | amendment <number>"
---

# New ADR or Amendment

Input: `$ARGUMENTS`. `amendment <number>` → section B. Anything else is the title of a new ADR → section A.

Read `docs/adr/README.md` first: its index, reserved numbers and rules are authoritative. Write the document in Persian; keep code, identifiers and established technical terms in English, like the existing ADRs.

## Which one?
- The core decision stands and only a detail or one clause changes → **Amendment**.
- The decision itself changes → **new ADR** that supersedes the old one.
- If the request says "amendment" but the core decision would change, stop, explain, and propose a new ADR.

Never edit the decision text of an accepted ADR.

## A. New ADR
1. **Number:** the next one that is neither used nor reserved. Reserved numbers are listed in `docs/adr/README.md`; use one only for its own topic. Numbers may also be taken on an unmerged branch, so check them all:
   `git log --all --name-only --format= -- docs/adr`
2. **Context:** read the related ADRs, the relevant plan in `docs/plans/` and the code concerned. Check claims about the current code; do not write them from memory.
3. **File:** copy `docs/adr/0000-template.md` to `docs/adr/<NNNN>-<english-kebab-slug>.md` and fill in every section:
   - Status `Proposed`, unless the owner explicitly said Accepted. Date: today. Keep the template's decision-maker line.
   - Decision: specific and actionable.
   - Options: at least two real options with complexity, advantages and disadvantages, followed by the trade-off analysis. Include what the chosen option costs.
   - Consequences: easier, harder, to be revisited.
   - Action items: only work that follows from this decision.
4. **Supersede** (only if it replaces an ADR): name the old ADR in the new one. While the new ADR is `Proposed`, leave the old status alone. Once it is Accepted, change only the old ADR's status line to `Superseded by ADR-<NNNN>`, plus its index row.
5. **Index:** add the row to the table in `docs/adr/README.md` (link, title, status, source). If the number was reserved or the topic is listed under future ADRs, remove it there.

## B. Amendment
1. Read the whole ADR, including earlier amendments. `N` is the last amendment number plus one. Example of the format: the end of `docs/adr/0011-order-lifecycle-state-pattern.md`.
2. Append `## Amendment N (YYYY-MM-DD): <title>` at the end of the same file:
   - its own status line (`Proposed` unless the owner said Accepted);
   - **scope**: exactly which clause or section it replaces, and that the core decision stands;
   - context, replacement decision, options with trade-offs, consequences, validation.
3. Update the status line at the top of the ADR so it points to the amendment, and the status column in `docs/adr/README.md`. Mark it as Proposed in both places until the owner accepts it. Nothing else in the original text changes.

## Finish
- Check that relative links in the changed files resolve, and that `git diff` shows no change in the decision text of an accepted ADR.
- Report: file, number and why that number, status, the options in one line each, and questions only the owner can answer.
- Do not implement a `Proposed` decision; wait for the owner. Do not commit.
