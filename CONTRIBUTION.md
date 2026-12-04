# Contribution Statement

**CCST9077 Final Project — Quantum Tactics (量子战棋)**

> The course requires: *"For a group project, make sure that each group member
> contributes substantially. The contribution of each group member should be
> spelled out clearly, either in the work itself, or in an attached file."*

---

## Group members

| Member | Role |
|---|---|
| **Shen Jiaxu (申家旭)** — GitHub [`sjx0115`](https://github.com/sjx0115) | Core gameplay · game design and iteration · algorithm design · small-scale animation design · code (with AI) · testing |
| **Wang Zhehao (王哲浩)** | All artwork · wrote the first rules document after the prototype discussions · wrote an intermediate revision note |
| **Li Fangyao (李方耀)** | In-depth study of the course material and outside popular-science sources · designed several quantum cards · wrote the final README |

**The game prototype was discussed and developed by all three members together.**
Every member contributed substantially, and no member's work was substituted by
another.

---

## Shen Jiaxu (申家旭)

**Core gameplay and game design.** Defined the central mechanic: *damage from a
superposed enemy is not applied immediately, but stored as a conditional claim
that is resolved globally when the enemy collapses.* Came from the course's
treatment of measurement as destructive, and was chosen before any code existed.
Also drove the subsequent design iterations — including the changes that were
tried and then reverted.

**Algorithm design.** The quantum-state data structure (a weight map), the
`(source, attackId)` grouping rule for damage claims, the termination condition
for the collapse cascade, the rule that an enemy fires with *every* type it
might be, and the per-type threat range.

**Small-scale animation design.** Decided what should animate and how it should
read: enemies cross-fading between their possible types, the entanglement link,
the archer's landing reticle, and the attack range lighting up per type in phase
with the icon.

**Balance.** All unit HP, damage, movement, action-point costs, the
reinforcement schedule and card draw weights. See
the unit tables in `Docs/README_full.docx`.

**Code.** Worked with an AI assistant to implement all ~6,200 lines of C#.
**The AI wrote the code; Shen Jiaxu supplied the specifications, reviewed it, and
corrected its errors.** Full disclosure in [`AI_USAGE.md`](AI_USAGE.md).

**Testing and debugging.** Led playtesting and found and reported almost all
bugs; the twelve most substantial are listed in [`AI_USAGE.md`](AI_USAGE.md) §6.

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

**Documented the group's rules — twice, in writing. Both documents are in the
repository, unmodified.**

1. **Wrote the first rules document** —
   [`Docs/original-design/initial-rules.txt`](Docs/original-design/initial-rules.txt)
   (2026-11-22). After the prototype discussions, Wang Zhehao wrote them up into
   the initial written rule set: board size, resource phases, deployment,
   action-point economy, the four original cards, and the unit table. **This is
   what turned a discussion into a playable specification** — the design work of
   all three members passed through this document.
2. **Wrote an intermediate revision note** —
   [`Docs/original-design/improvement-notes-1.txt`](Docs/original-design/improvement-notes-1.txt)
   (2026-11-29). Nine concrete changes written once a playable prototype existed.
   **All nine are in the final game**, including the Shield unit becoming a
   1×2 footprint, the archer's arrow landing a turn later, and the assassin's
   ±2-column search.

   That note also contains a line about **how to work with the AI**: *"don't feed
   this document to the AI directly — enter the requirements one at a time as
   prompts instead."* It is reproduced unedited. **It is the clearest evidence
   that the group was directing the AI, not receiving a finished product.**

**Also contributed a design suggestion**: that the card face should embed the
illustration with the card text below it, rather than forcing a fixed 400×500
layout. This directly shaped how the card UI was implemented.

**AI usage: none.** Every document Wang Zhehao wrote was written by hand.

---

## Li Fangyao (李方耀)

**In-depth study of the course material and of outside popular-science sources.**
Went through the lectures and external reading in depth, which is what the card
design below was built on. **The quantum-mechanical content of this project was
grounded in human study of the course, not generated by AI.**

**Designed several quantum cards.**

- **Teleportation** — Li Fangyao's idea: use an entangled pair to move one
  unit's type distribution onto another. The original numbers were physically
  incorrect (a four-way uniform mixture, 25% each of four unit types); Shen Jiaxu
  corrected the physics. **The concept is Li Fangyao's; the correction is Shen
  Jiaxu's.** The implemented card follows the corrected version — see
  [`AI_USAGE.md`](AI_USAGE.md) §1.6.
- **Several further cards were designed but not implemented**: the schedule ran
  out before they could be built. This is design work that exists on paper only.

**Wrote the full documentation** (`Docs/README_full.docx`) — the illustrated
document a reader meets first. **Sections 1 to 3 and the references are his.**

  ⚠️ **One clarification, so the line below is not misread.** After Li Fangyao
  finished the document, **Shen Jiaxu later added three parts to it using AI**:
  section 2.1 (how to obtain the build), the workload distribution in section 4,
  and the AI usage section. The document records this itself in its authorship
  block. **Li Fangyao took no part in those edits and did not use any AI tool.**

**AI usage: none.**

---

## Summary

> **The prototype, the rules, the core gameplay, the algorithm design, the
> animation design, the card designs and all artwork are human work.
> The AI wrote the code, from the group's specifications.
> Only one member used AI tools, and their complete conversation is disclosed.**
