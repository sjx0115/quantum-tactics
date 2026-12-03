# AI Usage Statement

**CCST9077 Final Project — Quantum Tactics (量子战棋)**
**Group project**

---

## What this document is

The course requires that the originality of the work be judged on how AI was
used. This statement therefore draws the line as precisely as I can, rather
than summarising.

The companion file **`AI对话记录_游戏开发.md`** is the full transcript of the
game-development conversation, so the claims below can be checked against the
primary record.

---

## Division of labour

| Area | Who did it |
|---|---|
| **Game design — core mechanic, rules, systems** | **Human** |
| **All numeric values and balance** | **Human** |
| **Algorithm design** (how the quantum state, damage claims, collapse cascade and enemy AI are modelled) | **Human** |
| **Animation design** (what should move, when, and how) | **Human** |
| **Art** — game icons, drawn by hand and revised twice | **Human** |
| **Implementation of all game code and all animation code** | **AI** |
| **Debugging** | **Human reported symptoms; AI located and fixed; humans verified** |
| **This statement and the design documentation** | **AI drafted; human reviewed and corrected** |

---

## What the AI wrote

**All of the C# code.** That is approximately 6,000 lines across 14 files:
the quantum state model, the damage-claim system, the collapse cascade, the
enemy AI, the card system, the runtime UI, and every animation curve.

**This is the honest framing of the boundary: the AI wrote the implementation.
It did not invent the game.**

---

## What the humans decided — the part the AI could not do

The AI was never asked "design me a game". It was given a design and asked to
build it. Concretely:

**1. The core mechanic is human.**
> An enemy exists in a superposition of two unit types. The damage it deals is
> *not applied immediately* — it is stored as a conditional claim. When the
> enemy collapses, every claim it ever made is re-resolved against the type it
> actually turned out to be: matching damage sticks, the other branch is
> cancelled and the player's HP comes back.

This mapping — "measurement rewrites the past" — came from the course material,
and it was chosen before any code existed. The AI implemented it; it did not
propose it.

**2. Every number is human.**
Unit HP, damage, move ranges, action-point costs, reinforcement rates, card
draw weights. These were derived from a stated target (*"a pike should take five
hits to kill a cannon"*) and then iterated. `Docs/数值总表.md` records the
derivation; `Docs/README.md` records the changes.

**3. The humans overruled the AI, repeatedly.**
Three examples that are visible in the transcript:

- **Rejected a physically wrong card design.** A teammate proposed a
  teleportation card producing a four-way uniform mixture (25% each of four unit
  types). We rejected it: Bell measurement on the measured subsystems leaves each
  one maximally mixed *within its own two basis states*, not a mixture across
  four types. A unit cannot exhibit a type it never had. The implemented card
  follows the corrected physics.
- **Rejected the AI's model of body size.** The AI tied a unit's footprint to its
  most-likely type, which made the footprint fluctuate and allowed overlap. The
  human rule is "if Shield is *any* of the possible types, it is two tiles wide".
- **Rejected the AI's balance numbers.** The AI's first reinforcement schedule
  left the player unable to keep up; the humans changed the cadence and added
  the reforge mechanic.

**4. Art and animation are human.**
Game icons were hand-drawn and revised twice (which is why the repository
contains two team colour variants, deep blue and light blue). The animation
*design* — which units breathe, what the entanglement link looks like, how the
range display tracks the superposition — is human; only the code behind it is AI.

**5. Facts were checked.**
The course requires that no factual mistakes be present. The quantum-mechanical
content was scrutinised by the humans, not accepted from the AI. The teleportation
card described above is the clearest example.

---

## Honest note on version control

**The Unity project was developed without git.** The repository was initialised
at the very end, so the commit history does **not** reflect the development
timeline.

We considered backdating commits to make the history look like gradual
development. **We did not**, because that would misrepresent how the work was
actually done.

The accurate record of how the game evolved is in `Docs/`:

- `Docs/README.md` — version-by-version changelog (v0.3 → v1.0), each entry
  saying what changed and why, including reversals.
- `Docs/规则手册_v2.md` — the complete rules manual, with a change table against
  the original design and a list of twelve bugs found and fixed.
- `Docs/数值总表.md` — the balance tables and how the numbers were derived.

The conversation transcript (`AI对话记录_游戏开发.md`) is dated and covers the
whole development period, and is a more reliable account of the process than the
commit history.

---

## Summary in one line

> **The AI wrote the code. The humans wrote the game — and corrected the AI every
> time it got the physics, the geometry, or the balance wrong.**
