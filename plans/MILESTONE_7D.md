# Milestone 7D: Light settings (accumulating)

Richard, 2026-12-21: this file collects **global traffic light settings**, the defaults every new light starts with. Settings are added here as milestones 7A to 7C bring them up; 7D is built once they're collected (after 7A at the earliest, since it needs lights to exist).

Related: [MILESTONE_7A.md](MILESTONE_7A.md), [MILESTONE_7B.md](MILESTONE_7B.md), [MILESTONE_7C.md](MILESTONE_7C.md), PLAN.md section 8.4 (the general Settings… dialog, not yet scheduled).

---

## 1. Where the settings live (proposal)

- A **Lights…** button in the top bar next to **Driver…**, opening a **Light settings** dialog, the same way Driver… opens the driver settings.
- Saved **with the map**, like the driver settings (Richard, milestone 5: all settings belong with the map). A new map starts with the built-in defaults below.
- Changing a default affects **lights placed afterwards** only. Existing lights keep their own values until you press **Apply to all lights**.

---

## 2. Settings

| # | Setting | Built-in default | Range | From |
|---|---|---|---|---|
| 1 | Green, main phase | 30 s | 5–120 s | 7A assumption 4 (Richard, 2026-12-21) |
| 2 | Green, other phases | 20 s | 5–120 s | 7A assumption 4 (Richard, 2026-12-21) |

More rows get added here as later assumptions call for them.

---

## 3. Apply to all lights

- A button in the dialog (Richard, 2026-12-21): **Apply to all lights** sets every existing light on the map to the current defaults.
- It overwrites values set by hand in Node Properties (or, after 7B, the phase editor), so it asks first: "Reset the greens of all 12 lights to the defaults?".
- Only the settings in this dialog are applied; anything else about a light (its plan, mode) stays.

---

## 4. Open questions

1. **Lights… or Settings…**: a separate **Lights…** top-bar button (proposed above), or a "Lights" group in PLAN 8.4's general **Settings…** dialog once that's built?
2. **Apply to all**: should it skip lights whose values were edited by hand, or reset everything (proposed above, with a confirmation)?
