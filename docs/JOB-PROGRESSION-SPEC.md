> Authoritative for jobs, progression and sprites; wins over docs/PROJECT-SPEC.md where they disagree.
> Filed 2026-12-09 (user-supplied design spec, kept verbatim below).

# Final Fantasy V Pixel Remaster Mod Specification: FFI Job Progression & Sprite Coverage

* **Target Engine:** *Final Fantasy V Pixel Remaster* (22 Base Jobs)
* **Job Pool:** FFV jobs only (no *Final Fantasy Tactics* jobs, no *FFV Advance* bonus jobs)
* **Sprite Sourcing:** Extracted from *Final Fantasy I Pixel Remaster* and *Final Fantasy III Pixel Remaster* installations, with temporary FFV Bartz placeholders for **Samurai**, **Dancer**, and **Mime**

---

## 1. Global Progression & Limit-Break Rules

### Starting State (Game Start)
* **Available Jobs (6 Base Jobs):** **Knight**, **Monk**, **Thief**, **White Mage**, **Black Mage**, **Red Mage**.
* **Locked at Start:** **Freelancer** (unlocked at the Water Crystal) and **Mime** (unlocked at the Wind Crystal).
* **Pre-Bahamut Job Level Cap:** All jobs are capped at **Job Level 3**. Excess ABP earned at Job Lv. 3 either halts cleanly or banks silently without unlocking Lv. 4+ abilities until Bahamut's blessing.
* **Pre-Bahamut Command Slots:** `Attack` + `Innate Job Command` + **1 Secondary Ability Slot** + `Item`. Passive inheritance across jobs is disabled prior to Bahamut.

### Citadel of Trials Milestone (Rat's Tail -> Bahamut's Blessing)
* **Job Level Uncap:** Removes the Job Level 3 cap, opening **Job Levels 4 through Master** across all unlocked jobs.
* **Extra Command Slot:** Opens the **2nd Secondary Ability Slot** (when using Freelancer/Mime or expanded command slots).
* **Passive Inheritance:** Enables passive ability inheritance for **Freelancer** and **Mime** once unlocked.
* **Knight Promotion Perk:** Grants **Knight** access to `!White (Lv. 3)` at Job Lv. 4+.

---

## 2. Crystal Unlock Tree (Branching Progression)

Each major milestone branches horizontally by shifting mechanical function rather than acting as a direct stat upgrade of the same archetype.

* **Game Start (6 Base Jobs):**
  * **Knight** — Heavy physical mitigation & weapon offense (`!Guard`, `Cover`)
  * **Monk** — Unarmed physical burst & counter-tanking (`!Kick`, `!Focus`, `!Chakra`)
  * **Thief** — Turn speed, evasion, & item acquisition (`!Steal`, `!Flee`)
  * **White Mage** — Healing, resurrection, & defensive buffs (`!White` Lv. 1–6)
  * **Black Mage** — Elemental nuking & crowd control (`!Black` Lv. 1–6)
  * **Red Mage** — Action economy & hybrid Lv. 1–3 casting (`!Red` Lv. 1–3, `!Dualcast`)

* **Earth Crystal (*Lich* Defeated) — Unlocks 12 Tier 1 Jobs (2 per Base Job):**
  * **Knight** -> `Dragoon` & `Samurai`
  * **Monk** -> `Berserker` & `Beastmaster`
  * **Thief** -> `Ninja` & `Ranger`
  * **White Mage** -> `Chemist` & `Bard`
  * **Black Mage** -> `Time Mage` & `Summoner`
  * **Red Mage** -> `Blue Mage` & `Mystic Knight`

* **Citadel of Trials (*Bahamut* Defeated) — Limit Break:**
  * Uncaps **Job Levels 4–Master**, opens the **2nd Secondary Ability Slot**, enables passive inheritance, and grants **Knight** `!White (Lv. 3)`.

* **Fire Crystal (*Marilith* Defeated) — Unlocks 2 Hybrid Jobs:**
  * `Geomancer` *(Prerequisite: Black Mage Lv. 3 + Monk Lv. 3 or Ranger Lv. 3)*
  * `Dancer` *(Prerequisite: Thief Lv. 3 + Bard Lv. 3)*

* **Water Crystal (*Kraken* Defeated) — Unlocks 1 Synthesis Job:**
  * `Freelancer` *(Prerequisite: Master at least 1 job from any 3 starting branches)* — Inherits all mastered passives and highest positive stat deltas.

* **Wind Crystal (*Tiamat* Defeated) — Unlocks 1 Capstone Job:**
  * `Mime` *(Prerequisite: Master at least 1 job from all 6 starting branches)* — 3 free ability slots + `!Mimic`.

---

## 3. Master Job Table (Abilities, Bahamut Split, & Stats)

*HP/MP scale dynamically via `Base * (Stat/32 + 1)` against base `24` (`1.000x`).*

| Job | Unlock Tier | Innate Command | Pre-Bahamut (Lv. 1–3) | Post-Bahamut (Lv. 4–Master) | Stat Deltas (`STR/AGL/STA/MAG`) | `HP*` / `MP*` |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **Knight** | Start | `!Guard` | `Cover`, `!Guard`, `Two-Handed` | `!White (Lv. 3)`, `Equip Shields`, `Equip Armor`, `Equip Swords` | `+23 / +1 / +20 / -14` | `1.357x` / `0.750x` |
| **Monk** | Start | `!Kick` | `!Focus`, `Barehanded`, `!Chakra` | `Counter`, `HP +10%`, `HP +20%`, `HP +30%` | `+26 / +1 / +26 / -23` | `1.464x` / `0.589x` |
| **Thief** | Start | `!Steal` | `Find Passages`, `!Flee`, `Sprint`, `!Steal` | `Vigilance`, `!Mug`, `Artful Dodger` | `+1 / +16 / +2 / -6` | `1.036x` / `0.893x` |
| **White Mage** | Start | `!White` (Lv. 6) | `!White` (Lv. 1–4) | `!White` (Lv. 5–6), `MP +10%` | `-7 / +1 / 0 / +25` | `1.000x` / `1.446x` |
| **Black Mage** | Start | `!Black` (Lv. 6) | `!Black` (Lv. 1–4) | `!Black` (Lv. 5–6), `MP +30%` | `-9 / 0 / -2 / +31` | `0.964x` / `1.554x` |
| **Red Mage** | Start | `!Red` (Lv. 3) | `!Red` (Lv. 1–2) | `!Red` (Lv. 3), `!Dualcast` | `+8 / +5 / -6 / +8` | `0.893x` / `1.143x` |
| **Dragoon** | Earth (Lich) | `!Jump` | `!Jump`, `!Lancet` | `Equip Lances` | `+18 / +5 / +15 / -12` | `1.268x` / `0.786x` |
| **Samurai** | Earth (Lich) | `!Zeninage` | `!Mineuchi`, `!Zeninage`, `Shirahadori` | `Equip Katanas`, `!Iainuki` | `+19 / +2 / +19 / -12` | `1.339x` / `0.786x` |
| **Berserker** | Earth (Lich) | *(Innate Berserk)* | `Berserk` | `Equip Axes` | `+21 / -9 / +25 / -23` | `1.446x` / `0.589x` |
| **Beastmaster** | Earth (Lich) | `!Catch`/`!Release` | `!Calm`, `!Control`, `Equip Whips` | `!Catch` / `!Release` | `+13 / +1 / +8 / -3` | `1.143x` / `0.946x` |
| **Ninja** | Earth (Lich) | `!Throw` | `!Smoke`, `!Image`, `First Strike` | `!Throw`, `Dual-Wield` | `+15 / +14 / +3 / -10` | `1.054x` / `0.821x` |
| **Ranger** | Earth (Lich) | `!Aim` | `!Animals`, `!Aim`, `Equip Bows` | `!Rapid Fire` | `+16 / +12 / +1 / -5` | `1.018x` / `0.911x` |
| **Chemist** | Earth (Lich) | `!Mix` | `Pharmacology`, `!Mix`, `!Drink` | `!Recover`, `!Revive` | `+2 / +3 / +6 / -4` | `1.107x` / `0.929x` |
| **Bard** | Earth (Lich) | `!Sing` | `!Hide`, `Equip Harps` | `!Sing` *(full song list)* | `-8 / +8 / -9 / +11` | `0.839x` / `1.196x` |
| **Time Mage** | Earth (Lich) | `!Time` (Lv. 6) | `!Time` (Lv. 1–4) | `!Time` (Lv. 5–6), `Equip Rods` | `-5 / +2 / -3 / +24` | `0.946x` / `1.429x` |
| **Summoner** | Earth (Lich) | `!Summon` (Lv. 5) | `!Summon` (Lv. 1–3), `!Call` | `!Summon` (Lv. 4–5), `MP +20%` | `-10 / -1 / -1 / +33` | `0.982x` / `1.589x` |
| **Blue Mage** | Earth (Lich) | `!Blue` | `!Check`, `Learning`, `!Blue` *(Tier 1–2)* | `!Scan`, `!Blue` *(endgame spells)* | `-8 / +1 / +3 / +23` | `1.054x` / `1.411x` |
| **Mystic Knight** | Earth (Lich) | `!Spellblade` (Lv. 6) | `Magic Shell`, `!Spellblade` (Lv. 1–4) | `!Spellblade` (Lv. 5–6) | `+14 / +14 / +14 / +1` | `1.250x` / `1.018x` |
| **Geomancer** | Fire (Marilith) | `!Gaia` | `!Gaia`, `Find Pits` | `Light Step` | `+4 / +2 / +4 / +24` | `1.071x` / `1.429x` |
| **Dancer** | Fire (Marilith) | `!Dance` | `!Flirt`, `!Dance` | `Equip Ribbons` | `+5 / +5 / -10 / -5` | `0.821x` / `0.911x` |
| **Freelancer** | Water (Kraken) | *(2 free slots)* | *(Locked until Water Crystal)* | Inherits all mastered passives & highest deltas | `+0 / +0 / +0 / +0` | `1.000x` / `1.000x` |
| **Mime** | Wind (Tiamat) | `!Mimic` *(3 slots)* | *(Locked until Wind Crystal)* | `!Mimic` + inherits mastered passives & deltas | `+0 / +0 / +0 / +0` | `1.000x` / `1.000x` |

---

## 4. Sprite Coverage Manifest (FFI / FFIII PR + Placeholders)

All 22 jobs have an assigned sprite source. No FFV character sprites are used except for three explicitly flagged temporary placeholders (**Samurai**, **Dancer**, **Mime**).

| FFV Job | Sprite Source | Placeholder Flag | Implementation Notes |
| :--- | :--- | :--- | :--- |
| **Knight** | FFI `Warrior` / `Knight` *(or FFIII `Knight`)* | `false` | Pre-Bahamut uses base/Warrior sprite; post-Bahamut uses promoted Knight sprite. |
| **Monk** | FFI `Monk` / `Master` *(or FFIII `Monk` / `Black Belt`)* | `false` | Pre-Bahamut uses base/Monk sprite; post-Bahamut uses promoted Master sprite. |
| **Thief** | FFI `Thief` *(or FFIII `Thief`)* | `false` | Direct match. |
| **White Mage** | FFI `White Mage` / `White Wizard` *(or FFIII `White Mage` / `Devout`)* | `false` | Pre-Bahamut uses White Mage sprite; post-Bahamut uses White Wizard sprite. |
| **Black Mage** | FFI `Black Mage` / `Black Wizard` *(or FFIII `Black Mage` / `Magus`)* | `false` | Pre-Bahamut uses Black Mage sprite; post-Bahamut uses Black Wizard sprite. |
| **Red Mage** | FFI `Red Mage` / `Red Wizard` *(or FFIII `Red Mage`)* | `false` | Pre-Bahamut uses Red Mage sprite; post-Bahamut uses Red Wizard sprite. |
| **Dragoon** | FFIII `Dragoon` | `false` | Direct match. |
| **Samurai** | FFV `Samurai` (Bartz placeholder) | `true` | Temporary placeholder until custom or FFVI Cyan sprite is integrated. |
| **Berserker** | FFIII `Viking` | `false` | Shares FFIII `Viking` sheet with Beastmaster; assign distinct party-slot variant or palette ID. |
| **Beastmaster** | FFIII `Viking` | `false` | Shares FFIII `Viking` sheet with Berserker; assign distinct party-slot variant or palette ID. |
| **Ninja** | FFI `Ninja` *(or FFIII `Ninja`)* | `false` | Direct match. |
| **Ranger** | FFIII `Ranger` | `false` | Direct match. |
| **Chemist** | FFIII `Scholar` | `false` | Closest FFI/FFIII match. |
| **Bard** | FFIII `Bard` | `false` | Direct match. |
| **Time Mage** | FFIII `Magus` | `false` | Assigned. |
| **Summoner** | FFIII `Evoker` / `Summoner` | `false` | Direct match. |
| **Blue Mage** | FFIII `Devout` (blue recolor) | `false` | Apply blue palette/hue shift to distinguish from White Mage. |
| **Mystic Knight** | FFIII `Dark Knight` (2D Magic Knight) | `false` | Direct match for 2D FFIII Magic Knight sprite. |
| **Geomancer** | FFIII `Geomancer` | `false` | Direct match. |
| **Dancer** | FFV `Dancer` (Bartz placeholder) | `true` | Temporary placeholder until custom or NPC sprite is integrated. |
| **Freelancer** | FFIII `Onion Knight` | `false` | Base/master job sprite. |
| **Mime** | FFV `Mime` (Bartz placeholder) | `true` | Temporary placeholder until custom or Gogo/custom sprite is integrated. |
