# Items, equipment, chests and shops (Phase 5.0, design)

FFI's weapons, armor and items in FFV's engine, the few FFV items the jobs need, what the chests hold, and what
the shops sell. Status per part: MASTER-PLAN Phase 5. FFI's data: `ff1-cache/data/Master/` (docs/FFI-ASSETS.md).

## 1. What FFI has

- 40 weapons, 7 categories: swords 19, knives 4, katanas 2 (Sasuke's Blade, Masamune), nunchaku 2, axes 4,
  hammers 3, staves 6.
- 40 armor pieces: shields 9, body 16 (heavy armor, light armor, robes, armlets), heads 7, hands 8 (gloves, rings).
- 21 usable items (Potion … Remedy, Tent, Cottage, Sleeping Bag, the four Caravan tonics) and 17 key items.
- 249 chests (32 weapons, 48 armor, 63 items, 106 gil). 40 shop lists in 11 towns plus the Caravan.
- Same table schemas as FFV (weapon, armor, item, content, product, job_group).

## 2. Decisions

1. **New rows, not FFV's.** Every FFI item becomes its own row: weapon / armor / item id 1000 + FFI id, with a
   new content id, FFI's name and description (`MSG_FF1_*`). FFV's rows stay as they are (coexistence rule 1).
2. **Stats on FFV's scale, by rank.** FFI's numbers are on another scale (FFI's best armor has 42 defense, FFV's
   22; Excalibur 45 against 110). Each FFI weapon's attack becomes the value at the same rank in FFV's weapon
   list; armor defense and magic defense the same, per slot (shield, body, head, hands). This keeps FFI's own
   order and lands on FFV's numbers, which the scaled monsters were built against. Elements, slayer species,
   added status, stat bonuses and spell-casting effects keep FFI's values, with ids mapped as the monster
   generator maps them.
3. **Who equips what.** The six FFI jobs keep FFI's permissions (Warrior / Knight → Knight, Thief / Ninja →
   Thief, Monk / Master → Monk, Red, White, Black Mage → the same). FFI's Ninja class becomes FFV's Ninja.
   The other FFV jobs follow FFV's own category rules: a sword goes to whoever FFV lets equip swords (Mystic
   Knight, Blue Mage), an FFI knight-only sword (Excalibur, Defender, Razer ...) to the Knight, axes to the
   Berserker, katanas to the Samurai, hammers to FFV's flail users, staves to FFV's staff users, heavy armor to
   FFV's heavy-armor jobs, robes to the mages, and so on. Freelancer and Mime equip everything, as in FFV.
4. **FFV items only where a job needs them.** FFI has no spears, bows, harps, bells, whips, rods, throwing
   weapons, or Mix ingredients, so these jobs would have nothing:

   | Job | Needs | FFV items used (FFV's own rows, unchanged) |
   |---|---|---|
   | Dragoon | spears | Spear, Mythril Spear, Trident, Heavy Lance, Partisan, Holy Lance, Dragon Lance |
   | Ranger | bows | Silver Bow, Flame / Frost / Thunder Bow, Killer Bow, Elven Bow, Yoichi's Bow, Artemis's Bow |
   | Bard | harps | Silver Harp, Dream Harp, Lamia's Harp, Apollo's Harp |
   | Geomancer | bells | Diamond Bell, Gaia Bell, Rune Chime, Tinklebell |
   | Beastmaster | whips | Whip, Blitz Whip, Chain Whip, Beast Killer, Fire Lash, Dragon's Whisker |
   | Black / Time Mage, Summoner, Blue Mage | rods (the spec's "Equip Rods") | Rod, Flame / Frost / Thunder Rod, Poison Rod, Lilith Rod, Magus Rod |
   | Ninja | Throw | Shuriken, Fuma Shuriken; Flame / Water / Lightning Scrolls |
   | Chemist | Mix | Maiden's Kiss, Holy Water, Turtle Shell, Dragon Fang, Dark Matter |
   | Dancer | dancer gear | Rainbow Dress, Red Slippers |

   No other FFV equipment or items appear (no Genji gear, no Brave Blade, no FFV armor).
5. **Spellblade.** FFV's Spellblade spells are sold in the Black Magic shops, after that town's black spells,
   by level (FFV's Lv. 1–6 blades). The magic plan's three new blades join them:
   - Dark (Lv. 1): weapon hits blind.
   - Hold (Lv. 2): weapon hits paralyze, 35%.
   - Quake (Lv. 4): weapon hits deal earth damage (×2 on weak foes, miss floating ones).
   FFV picks a blade's on-hit effect by ability id inside its battle code, so the three are carried out by the
   hook the touch attacks use (`FfiSpellRules.Touch`), keyed on the attacker's active blade.
6. **Time Magic: a secret shop in each magic town.** FFI's shops sell some spells our design files under Time
   Magic (Haste, Slow, Slowra, Hold, Stun, Temper, Saber, Fear, Stop, Teleport, Warp). They leave the White and
   Black lists and, with FFV's Time spells of the same level, go to a hidden shop in the same town: a seller
   off the beaten path (behind a counter, in a back room, a hidden corridor), different in each town and
   unmarked on the map. Each town's secret shop sells the Time spells of that town's spell level.
7. **Summons and songs** (no FFI source): Summon Lv. 1–3 sold in the Black Magic shops of the later towns
   (Elfheim on), Lv. 4–5 as story rewards (Phase 6). Bard songs taught for gil by a bard NPC in a few towns
   (FFV learns them from pianos).

## 3. Chests: same as FFI, with a fairness fix

Chests keep FFI's contents. FFI's 32 chest weapons are swords, knives, katanas, axes, hammers and staves only, so
under decision 3 a Dragoon, Ranger, Bard, Geomancer or Beastmaster finds no weapon of their own in any chest,
and the rod casters only knives and staves. Their weapons come from shops (decision 4), which keeps them behind
the FFI jobs whose best weapons are chest-only (Masamune, Excalibur, Sun Blade, Ragnarok-tier finds).

Remedy:
- **Shops:** each FFV-only ladder is sold in FFI's weapon shops, one step per town, at the tier of that town's
  FFI weapons.
- **Gil chests:** of FFI's 106 gil-only chests, the ones in the dungeons where FFI hides its top weapons turn into
  the top of each ladder (Holy Lance, Yoichi's Bow, Apollo's Harp, Tinklebell, Dragon's Whisker, Magus Rod,
  Fuma Shuriken, Dark Matter ...), one per ladder per dungeon tier. No FFI equipment or item chest changes.
- The analysis (weapons usable per job, from chests and shops, before and after) is generated with the rows
  and kept below.

## 4. Shops

- FFI's lists, with FFI's items replaced by their new rows and FFI's spells by our spell ids (FFV's spell where
  FFV has the same one, the new 7101+ rows otherwise). FFI's prices.
- Added: the FFV-only ladders (weapon shops), Spellblade (black magic shops), Mix ingredients (item shops of the
  later towns), the secret Time Magic shops.

## Open questions (decided as above unless the user says otherwise)

- Ribbon: FFI lets every job wear it; FFV only the Dancer ("Equip Ribbons"). Kept FFI's (everyone), which makes
  the Dancer's Equip Ribbons useless; alternative: FFV's rule.
- FFI's Caravan (Bottled Faerie, tonics) stays as in FFI.
