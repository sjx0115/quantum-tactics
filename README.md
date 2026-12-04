# Quantum Tactics

A turn-based tactics game about **measurement**.

Final project for **CCST9077 — The Quantum Revolution: From Secret Codes to Black Holes**.

---

## The idea

An enemy in this game does not have a definite type. It exists in a
superposition of two unit types (with a third sometimes added by cards), and
you never get to "look" at it for free.

The damage such an enemy deals is **not applied immediately**. It is stored as a
conditional *claim*: "if I turn out to be a Cannon, you take 7; if I turn out to
be a Pike, you take 3." Your HP therefore has two readings — a best case and a
worst case — and the health bar pulses while you are living inside that
uncertainty.

When the enemy finally **collapses** (is measured), every claim it ever made is
resolved against the type it actually turned out to be:

- claims that match → the damage sticks
- claims from the other branch → **cancelled, and your HP comes back**

So a collapse rewrites the past as well as the present. You do not win by
fighting harder. You win by controlling **when** and **as what** an enemy gets
fixed.

> This is the course's central lesson made playable: quantum advantage does not
> come from "trying all the answers at once" — it comes from *amplifying the
> right answer via interference*.

---

## Running the game

### Playable build (Windows x64)

Download `v1.zip` from the [**Releases**](../../releases/latest) page, extract
the whole folder, and run `Quantum Tactics.exe`.

> The executable needs the `Quantum Tactics_Data/`, `UnityPlayer.dll` and
> `MonoBleedingEdge/` folders next to it — do not move the `.exe` out on its own.

Built with **Unity 2022.3.62f3c1**.

### Open the source

Unity Hub → *Add project from disk* → select this folder. The scene is
`Assets/Scenes/SampleScene.unity`.

---

## Controls

| Input | Action |
|---|---|
| Left click a piece | Select it — its range lights up, its stats appear top-left |
| Left click a tile | Move / attack / deploy / teleport |
| Left click a card | Inspect it in the top-left panel |
| Left click a target, then the **same** target again | Play the card (the first click previews its area of effect) |
| Right click | Cancel selection / cancel a card preview |
| `Q` | Discard the selected quantum card (cards only — pieces cannot be discarded) |
| `←` `→` | Flip pages in the Codex |
| `ESC` | Close the Codex |

---

## The quantum mechanics in the rules

| Course concept | Where it lives |
|---|---|
| Superposition | Enemies hold a probability distribution over two unit types |
| Measurement is destructive | A collapse is one-way; the enemy never returns to superposition |
| Interference | **Destructive Interference** cancels a type; **Constructive Interference** amplifies one |
| Entanglement | The **Entanglement** card links two enemies — when one collapses, the other follows |
| Quantum teleportation | The **Teleportation** card moves one enemy's type distribution onto another |
| Decoherence | Enemies drift toward their stronger type by +10%/turn after 2 turns, capped at 90% |

---

## Repository layout

```
Assets/             C# gameplay code, runtime-built UI, sprites, scene
  QuantumState.cs     probability distribution + collapse + interference
  Unit.cs             a piece: claims, HP in two worlds, collapse cascade
  GameManager.cs      turn loop, enemy AI, cards, rules
  HudUI.cs            all runtime UI (menus, codex, toasts, info panel)
  UnitDef.cs          unit stats and card definitions
Docs/               design documentation
  changelog.md           version changelog (v0.3 → v1.0) and the reasoning behind each change
  rules-manual.md        full rules manual, with a change table against the original design
  balance-tables.md          balance tables
ProjectSettings/    Unity project settings
Packages/           package manifest
```

---

## AI usage

See [**AI_USAGE.md**](AI_USAGE.md).

---

## Known limitations

- **There is no win condition yet** — only "HP reaches 0 = loss". A "keep the flag
  alive for N turns" victory condition is designed but not implemented.
- The `red_demon` and flag sprites were never drawn; those units currently reuse
  the player-side demon sprite and a plain white square.
- The rider's jump range excludes the tile it jumps over, which differs from the
  original design note and is still unconfirmed.
