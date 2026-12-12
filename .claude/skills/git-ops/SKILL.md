---
name: git-ops
description: Use when starting new work on a branch, preparing a commit, preparing or updating a pull request, or recovering from a failed git or gh step (rejected push, conflict, failed check, failed PR request) in this repository.
---

# Git operations

Every pull request is **one reviewable outcome** that the owner reads in one sitting, and every commit is **one coherent task**. This skill is the procedure behind "Small plans, small PRs" in [CLAUDE.md](../../../CLAUDE.md#building). Use Git for local work and the GitHub CLI (`gh`) for pull requests.

## Ground rules

- **Look freely, change only on a yes.** Reading files, inspecting state, running checks and drafting previews need no approval. Switching or creating branches, staging, committing, pushing, and creating or updating a PR each wait until the owner explicitly approves what you showed them. A yes covers what was shown, and nothing past it.
- **Stop where the request stops.** "Plan the branch", "prepare a commit" and "prepare the PR" are separate stages. Asked to prepare a commit, end with the commit. Don't push or open a PR unless that was asked for too.
- **The owner merges.** Never run `gh pr merge` and never enable auto-merge.
- **Merge, never rebase.** Never force-push, never skip hooks or checks (`--no-verify`), and never commit to `main`.
- **Preserve work.** Never use `reset --hard`, `checkout -- <file>`, `clean`, or `stash drop` to get unstuck.

## Orient (the start of every stage)

Read-only. Run these and report the results before proposing anything:

```bash
git rev-parse --show-toplevel                  # which repository and worktree
git branch --show-current
git status --short --branch                    # staged, unstaged, untracked
git worktree list
git fetch origin
git log --oneline origin/<base>..HEAD          # commits the PR would contain
gh pr list --head <branch> --state all --json number,state,baseRefName,url
```

**The intended base** is `main`. A stacked PR is the one exception: its base is the branch it stacks on, until that branch merges or is deleted. Then retarget the PR to `main`.

## Stage 1: Plan the branch

1. **State the outcome and scope before editing.** The outcome is one sentence: what the owner can confirm once the PR is merged. The scope says what's in and what's deferred. Link the spec or plan instead of repeating it.
2. **Choose the branch:**
   - For new work, use a short-lived task branch from a fresh `origin/main`.
   - For a follow-up to an open PR (review fixes, a missed test for the same outcome), use that PR's existing branch.
3. **Name a new branch after the task, so any developer reading `git branch -a` knows what it holds without opening it.** Derive the name from the outcome sentence in step 1:
   - **Shape:** `<type>/<what-changes>`. The type is the Conventional Commits type of the main change: `feat`, `fix`, `docs`, `test`, `chore`, `ci` or `refactor`. The pull request gets a label with the same name automatically ([ADR-0025 §9](../../../docs/adr/general/0025-ci-cd-and-deployment.md#9-each-pull-request-gets-its-reviewer-assignee-and-label-automatically)). Follow it with three to six lowercase, hyphenated plain words that name the change itself. Add the product (`order-plane`, `ops-portal`) only when the words would otherwise be ambiguous.
   - **Leave out project codes:** milestone or step numbers (`m1-12b`), scenario or question IDs (`v1-v4`), ticket numbers and personal names. A developer new to the repo can't decode them. The milestone belongs in the plan, the commit titles and the PR description.
   - **Leave out vague words:** `update`, `changes`, `fixes`, `misc`, `wip`.

   | Unclear | Clear |
   |---|---|
   | `feat/m1-12b-lease-reschedule` | `feat/reschedule-held-lease-through-outbox` |
   | `feat/m1-4-key-vault` | `feat/load-oauth-secrets-from-key-vault` |
   | `test/m1-exit-scenarios` | `test/prove-acceptance-scenarios-end-to-end` |

   **If no name covers the work without "and" or a vague word, the branch holds more than one task.** Split it before starting. `chore/local-dev-leftovers` held a client ID change, a hashing cleanup and a parked question, and no single name fit them.
4. **Never carry unrelated work in progress onto the branch.** If the checkout holds uncommitted work for something else, propose a separate worktree and ask first:
   ```bash
   git worktree add --no-track ../<repo>-<topic> -b <branch> origin/main
   ```
   `--no-track` stops the new branch from tracking `main`. The first push, `git push -u`, sets its real upstream.
5. **Check the size.** If the planned change won't fit in one sitting, propose the split now, before any code is written.

### Unrelated work found along the way

Record it as a follow-up before touching it: in the conversation, or in [open-questions.md](../../../docs/open-questions.md) if it's an undecided design topic. Then decide where it goes:

- If it needs its own review decision, keep it out of the open PR and agree with the owner where it belongs. **A later commit on the same branch is still part of the open PR.**
- If it's a fix the PR's own outcome needs, it's in scope after all. Say so in the scope.

## Stage 2: Prepare a commit

**Where a commit ends:** one coherent task. The code, tests and docs that implement or verify that task go in together. Distinct tasks get separate commits, even when they serve the same PR outcome. File count doesn't decide: a migration, its generated designer and snapshot, and the code that uses them are one task, while a port change and a hashing cleanup are two.

1. **Orient.**
2. **Run the checks for what changed:** `dotnet build PosOrderRelay.slnx` for code (it enforces `.editorconfig`), the tests the plan names, and `python .github/scripts/check_links.py .` for docs.
3. **Propose the scope:** the files, and for a file that also holds unrelated changes, the hunks (`git diff -- <file>`) with how to isolate them. To stage only some hunks:
   ```bash
   git diff -- <file> > <scratch>/part.patch     # outside the repo; delete the unrelated hunks
   git apply --cached --check <scratch>/part.patch
   git apply --cached <scratch>/part.patch
   ```
4. **Propose the message.** Write a descriptive Conventional Commits title that names the change, with the milestone step at the end when there is one, for example `docs: make PR review decisions explicit` or `feat(order-plane): reschedule a held lease through the outbox (M1.12b)`.
   - If the title tells the whole story, commit the title alone.
   - If a significant detail is missing, add a body of one or two short sentences saying what changed or why.
   - Test results, review findings and rollout details go in the PR description, never in the commit.
5. **Show the owner the exact scope, title and any body, then wait.**
6. **On approval, stage by explicit path:** `git add -- <paths>`, or the patch above. Never use `git add -A`, `git add .`, `git add -u` or `git commit -a`. Confirm that `git diff --cached --stat` matches what was approved, then commit with `git commit -F <message file>`.
7. **Report** the commit hash and anything still unstaged. Stop here unless publishing was also requested.

## Stage 3: Prepare the pull request

When `finishing-a-development-branch` runs, its PR option goes through this stage. Its local-merge option isn't used in this repo: the owner merges every change through a pull request.

1. **Orient.** Check for an existing PR on the branch. If there is one, this is an update, not a new PR.
2. **Review the whole diff against the base yourself:** `git diff --stat origin/<base>...HEAD`, then the full diff.
   - Is anything outside the stated scope?
   - Is each commit one task?
   - Does anything need explaining that the description doesn't cover?
3. **Size check.** If the diff has grown past one sitting, propose a split, or explain which parts must stay together and why (for example, a migration and the code that first uses it).
4. **Validate:** build, run the tests that prove the outcome, and run the link check if docs changed. Note what ran, its result, and what remains unverified, including checks that can only happen after deploy.
5. **Title the PR after the change, in Conventional Commits form, with no milestone or step code:** `docs: decide the ops portal's code structure`, not `… (M3.1)`. The milestone goes in the body.
6. **Draft the body from [the template](../../../.github/pull_request_template.md).** Write for a reviewer who has none of the conversation's context:
   - **Short bullets, one idea each.** No paragraphs. Link the plan, spec or ADR rather than explaining it.
   - **Decisions:** record each call the owner made in the conversation as `Decided:`, with a short reason. Ask the owner about any remaining call before opening the PR. If one is still open, write it as `Open:` with your recommendation. Never mark an Open call as Decided yourself.
   - **Where to look:** link each file to the branch, with a line range where it helps: `https://github.com/<owner>/<repo>/blob/<branch>/<path>#L<start>-L<end>`. Give each link one short question. For a generated file, link the handwritten part.
   - **How it's proven:** one bullet per proof, plus `Not yet:` for anything unchecked.
   - Never tick "Before merging".
7. **Show the owner, then wait.** Show the outcome, the diff stat, the commit list, the validation results, the draft body, and the count of unresolved decisions.
8. **On approval to publish:**
   ```bash
   dotnet build PosOrderRelay.slnx          # never push a broken build
   git push -u origin <branch>
   gh pr list --head <branch> --state all   # check again right before creating
   gh pr create --base <base> --title "<title>" --body-file <scratch>/body.md
   ```
   **If any discussion is still waiting** (an `Open:` decision, or a question the owner parked for later), add `--draft`. Once every one is settled and the body says `Decided:`, run `gh pr ready <number>`. Never mark it ready while one is still open.

   Use `gh pr edit <number> --body-file ...` to update an existing PR. Report the URL and leave the merge to the owner.
9. **Expect `merge-checklist` to be red** until the owner ticks "Before merging" and settles every Open decision ([ADR-0025 §10](../../../docs/adr/general/0025-ci-cd-and-deployment.md#10-a-pull-request-cant-merge-until-the-owner-has-ticked-its-checklist)). Report it as waiting for the owner. It isn't a failure to fix.
10. **After pushing to a PR whose boxes are already ticked**, tell the owner that the ticks cover the older diff, and name the new commits.

## When a step fails

Diagnose the failure, recommend a recovery, and preserve the work. Bring the decision back to the owner whenever the recovery would **change the reviewed diff, extend the scope, or rewrite history**.

| Symptom | Diagnose with | Recommended recovery | Owner decides? |
|---|---|---|---|
| Push rejected (non-fast-forward) | `git log --oneline HEAD..origin/<branch>` | `git merge origin/<branch>`, then rebuild | Yes, if the incoming commits change the diff |
| Branch behind `main`, or conflicts | `git merge origin/main` | Explain both sides of each conflict and propose a resolution | Yes, for every conflict |
| Build, format or hook failure | The error output | Fix it inside the scope, for example `dotnet format PosOrderRelay.slnx` | Yes, if the fix touches files outside the scope |
| `gh pr create` failed or timed out | `gh pr list --head <branch> --state all` | Retry only if no PR exists. Otherwise `gh pr edit` | No |
| Wrong change committed, not pushed | `git show --stat HEAD` | `git reset --soft HEAD~1` and restage | Yes, because it rewrites history |
| Wrong change already pushed | `git log origin/<branch>` | A new commit that undoes it (`git revert`) | Yes |
| Committed on `main` locally | `git log origin/main..main` | Create a branch at that commit, then move `main` back | Yes |
| Authentication error | `gh auth status` | Ask the owner to sign in again | Yes |

## Red flags: stop and ask

| Thought | Reality |
|---|---|
| "It's a two-line fix, I'll fold it in" | It needs its own review decision. Record it as a follow-up. |
| "A separate commit keeps it out of the PR" | A commit on this branch is part of the open PR. |
| "All the tests go in one commit, all the docs in another" | Split by task, not by file type. |
| "The findings are listed, so I can tick the box" | Decisions and ticks belong to the owner. Leave them empty. |
| "`merge-checklist` is red, I'll tick the boxes to make it pass" | Red means the owner hasn't reviewed yet. Report it and wait. |
| "The request failed, I'll just retry" | Check for an existing PR first. |
| "A quick force-push fixes it" | Never. Merge, revert, or ask. |
