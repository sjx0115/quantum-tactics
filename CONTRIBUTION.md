# Contribution Statement

**CCST9077 Final Project — Quantum Tactics (量子战棋)**

> The course requires: *"For a group project, make sure that each group member
> contributes substantially. The contribution of each group member should be
> spelled out clearly, either in the work itself, or in an attached file."*

---

## Group members

| Member | Role |
|---|---|
| **Shen Jiaxu (申家旭)** — GitHub [`sjx0115`](https://github.com/sjx0115) | Game design · all balance numbers · algorithm design · animation design · code (with AI) · testing · documentation |
| **Wang Zhehao (王哲浩)** | All artwork — hand-drawn units, card illustrations, game icon, aiming reticle, flag |
| **Li Fangyao (李方耀)** | Rule design discussion · playtesting · original proposal for the teleportation card |

**All three members contributed substantially.** No member's work was
substituted by another.

---

## Shen Jiaxu (申家旭)

**Game design — the core mechanic.**
Defined the central mechanic of the project: *damage from a superposed enemy is
not applied immediately, but stored as a conditional claim that is resolved
globally when the enemy collapses.* This is the foundation of the whole game.

**All balance numbers.**
Unit HP, damage, movement, action-point costs, the action-point economy, the
reinforcement schedule, and card draw weights. Derived from a stated target
(*"a pike should take five hits to kill a cannon"*) and then tuned by
playtesting. Recorded in [`Docs/balance-tables.md`](Docs/balance-tables.md).

**Algorithm design.**
The quantum-state data structure (a weight map), the `(source, attackId)`
grouping rule for damage claims, the termination condition for the collapse
cascade, the rule that an enemy fires with *every* type it might be, and the
per-type threat range.

**Animation design.**
Decided what should animate and how it should read: enemies cross-fading between
their possible types, the entanglement link, the archer's landing reticle, and
the attack range lighting up per type in phase with the icon.

**Physical correctness.**
Rejected the team's original teleportation card design, which produced a
four-way uniform mixture (25% each of four unit types). After Bell measurement
the measured subsystems are each **maximally mixed within their own two basis
states** — a unit cannot exhibit a type it never had. The implemented card
follows the corrected physics.

**Code.**
Worked with an AI assistant to implement all ~6,200 lines of C#. **The AI wrote
the code; Shen Jiaxu supplied the specifications, reviewed it, and corrected its
errors.** Full disclosure in [`AI_USAGE.md`](AI_USAGE.md).

**Testing and debugging.**
Led playtesting, found and reported almost all bugs. Twelve are catalogued in
[`Docs/rules-manual.md`](Docs/rules-manual.md) §10.3.

**Documentation.**
Wrote and reviewed the README, rules manual, balance tables, design rationale
and AI usage statement.

**AI usage: the only member who used AI tools.** Their complete, unedited
conversation is at
[`Docs/ai-conversation-full.md`](Docs/ai-conversation-full.md).

---

## Wang Zhehao (王哲浩)

**All artwork. Every image in this project was drawn by hand. No AI image
generation was used at any point.**

| Work | Detail |
|---|---|
| **Unit sprites** | All pieces, in two team colour sets (deep blue and light blue) so the team could compare them |
| **Card illustrations** | Interference, Entanglement, Superposition, **Teleportation**, **Black Hole** |
| **Game icon** | **Hand-drawn, revised twice** |
| **Aiming reticle** | The archer's landing marker |
| **Battle flag** | The flag piece |
| **Background** | `cosmo.png` starfield |

**Also contributed a design suggestion**: that the card face should embed the
illustration with the card text below it, rather than forcing a fixed 400×500
layout. This directly shaped how the card UI was implemented.

**AI usage: none.**

---

## Li Fangyao (李方耀)

**Rule design discussion.**
Took part in the design discussions and the trade-offs behind the rule set.

**Original proposal for the teleportation card.**
Proposed the *idea* of using an entangled pair to move one unit's type
distribution onto another. The original numbers were physically incorrect (a
four-way uniform mixture); Shen Jiaxu corrected the physics and the implemented
card follows the corrected version. **The concept belongs to Li Fangyao; the
correction belongs to Shen Jiaxu.** See [`AI_USAGE.md`](AI_USAGE.md) §1.6.

**Playtesting.**
Played the build and gave feedback on feel, balance and readability.

**AI usage: none.**

---

## Summary

> **Game design, all balance numbers, algorithm design, animation design and all
> artwork were produced by the group without AI.
> The AI wrote the code from the group's specifications.
> Only one member used AI tools, and their complete conversation is disclosed.**
