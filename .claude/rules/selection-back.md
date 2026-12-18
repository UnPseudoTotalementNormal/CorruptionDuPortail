---
paths:
  - "Assets/Scripts/Characters/Powers/**/*.cs"
  - "Assets/Scripts/GameLogic/GameStates/**/*.cs"
  - "Assets/Scripts/UI/BoardUI/**/*.cs"
---

# A player or role choice: does its back give information away?

Every choice opened through `SelectionFlowService` has a back (right click, Backspace, the key hint; maquettes
bouton-retour v1 A1 + B1): one step back inside the flow, and from the first step the power closes, unused. Poyo asked
(2026-12-16) that this be checked for every power, new or changed, so **each `Start*Selection` call sets `backAllowed`
itself** (`SelectionBackGuardTests` fails on a call that does not).

Before writing `backAllowed = true`, ask:

- Does **reaching this step** tell the player something he did not know? It does when the step opens on a server's
  answer that depends on hidden state (Luma: « who holds it? » comes only if the chosen role is in play). Then
  `backAllowed = false`, and leaving the step any other way (the power clicked again, the night ending) must spend the
  power (`PCardsShuffling.Cancel`): otherwise the player probes for free, again and again.
- Does a **step's list of targets depend on an earlier pick** in a way that reveals hidden state? Then going back to
  change the earlier pick probes it: same answer.
- Has something **already been sent to the server** before the last pick? Going back must undo it there too
  (`TakeDownThePortalState.OnBackToCharacterServer`), or the step has no back.

Nothing above: `backAllowed = true`. A power that chains its own pickers gives `onBack` (Vision of the Impossible takes
the last pick back). A design doubt (is this information hidden?) goes to Wouh, not guessed.
