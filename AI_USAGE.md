# AI Usage Statement

**CCST9077 Final Project — Quantum Tactics**

---

## Summary

AI (Claude, via an agentic coding assistant) was used as a **pair-programming
assistant**. It wrote a large share of the C# implementation. The game design,
the rules, every balance number, and the direction of each iteration were
decided by me and validated by playtesting.

I am stating this in as much detail as I can because the course asks for the
originality of the work to be judged on AI usage, and a vague statement would
not be honest.

---

## What AI did

- **Implemented features from my specifications.** I described units, attack
  shapes, card effects, and UI layouts; it wrote the C#.
- **Debugged.** When I reported a symptom ("enemy HP bar keeps pulsing after all
  enemies collapsed"), it located the cause and fixed it.
- **Generated boilerplate.** Runtime UI construction, sprite loading, font
  fallbacks, and similar mechanical code.
- **Wrote documentation drafts**, which I then reviewed and corrected.

---

## What I did

- **Designed the rules.** The core mechanic — damage from a superposed enemy
  being stored as conditional claims that resolve retroactively when the enemy
  collapses — is my design. It comes from the course's treatment of measurement
  as destructive: once you measure, the other possibility never happened.
- **Made every balance decision.** Unit HP/damage, action-point economics,
  reinforcement rates, card weights. Each was chosen, playtested, and then
  usually changed again. The changelog in `Docs/README.md` records this
  iteration, including changes I tried and **reverted**.
- **Directed the physics.** When a teammate proposed a teleportation card that
  produced a four-way uniform mixture (25% each of four unit types), I rejected
  it: Bell measurement on the measured subsystems leaves each one *maximally
  mixed within its own two basis states*, not a mixture across four types. A
  unit cannot exhibit a type it never had. The implemented card follows the
  correct version — which, as a side effect, means no unit ever carries more
  than two types, so the complexity the teammate was worried about never arises.
- **Caught AI errors.** On several occasions I identified that the assistant had
  misdiagnosed a bug, made an unverified factual claim, or introduced a
  regression. Those corrections are visible in the design documents.
- **Wrote and edited all documentation**, including this statement.

---

## Honest note on version control

**The Unity project was developed without git.** The repository was initialised
at the very end of development, so the single commit in this repository does
**not** reflect the development timeline.

I considered backdating commits to make the history look like a gradual
development process. I did not, because faking a history would misrepresent how
the work was actually done.

**The accurate record of how the game evolved is in `Docs/`:**

- `Docs/README.md` — a version-by-version changelog (v0.3 → v1.0). Each entry
  describes what changed and *why*, including the reasoning for reversals.
- `Docs/规则手册_v2.md` — the complete rules manual, with an explicit change
  table against the original design (numbers changed, mechanics changed, and
  twelve bugs found and fixed).
- `Docs/数值总表.md` — balance tables derived from "how many hits should a pike
  need to kill a cannon", which is how the damage numbers were actually chosen.

These were written during development, not retrofitted for submission.

---

## Files in this repository

| File | Origin |
|---|---|
| `Assets/*.cs` gameplay logic | Mostly AI-written from my specifications; reviewed and corrected by me |
| `Assets/Resources/Sprites/units/*.png` | Original art by a teammate |
| `Assets/Resources/Sprites/cards/*.png` | Original art by a teammate |
| `Docs/*` | Written by me with AI drafting; all content reviewed, corrected, and in places rewritten |
| This file | Written by me with AI drafting |
