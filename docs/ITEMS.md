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

1. **New rows, except where FFV has the same piece** (decided 2026-12-12, docs/PLAN-SAME-NAME-EQUIPMENT.md).
   Every FFI item becomes its own row: weapon / armor / item id 1000 + FFI id, with a new content id, FFI's name
   and description (`MSG_FF1_*`). FFV's master files stay as they are (coexistence rule 1). Same-name pieces:
   - **Merged into FFV's piece** (a common shop piece only a little apart in power): Knife, Dagger, Mythril
     Knife, Mythril Hammer, Staff; Leather Armor, Iron Armor, Leather / Iron / Mythril Shield, Leather Cap; and
     every armlet, which is FFV's accessory (FFI's body-armor Copper / Silver / Ruby / Diamond Armlet → FFV's
     Silver / Silver / Power / Diamond Armlet). Same-name consumables were already FFV's own rows.
   - **Kept, with "Ⅰ" after the name** (big power gap, other ability, or chest-only): Broadsword, Longsword,
     Mythril Sword, Battle Axe, Rune Blade, Coral Sword, Great Sword, Defender, Excalibur, Masamune, Thor's
     Hammer, Healing Staff, Power Staff, Ice Brand; White / Black Robe, Diamond Armor, Mythril / Diamond Helm,
     Ribbon, Ice / Flame / Diamond / Aegis Shield, Mythril Gloves, Gauntlets, Protect Ring. Their FFV namesakes
     never appear in this mod (the generator refuses to place one). Other games' duplicates get numerals later.
   - Flame Sword and Sasuke's Blade have no FFV namesake (Flametongue, Sasuke's Katana): no numeral.
   - Sprites and animations of merged pieces: FFV's for now (open).
2. **Stats on FFV's scale, by rank.** FFI's numbers are on another scale (FFI's best armor has 42 defense, FFV's
   22; Excalibur 45 against 110). Each FFI weapon's attack becomes the value at the same rank among all FFV
   weapons (FFI's order across kinds kept: Masamune first, Excalibur second); accuracy, crit, look and hit effect
   come from the FFV weapon of the same kind and rank. Armor defense the same per kind (heavy, light, robes,
   shields, helms, gauntlets), magic defense and evasion from the FFV piece of that kind and rank. Prices are
   FFI's own, and so is the gil monsters drop (2026-12-14, issue #5: the monster gil curve used before bent
   FFI's ratios, e.g. Potion 40 and Sleeping Bag 50 both cost 70). FFV-only pieces are priced on FFI's scale
   by their rank. Elements, slayer species,
   added status, stat bonuses and spell-casting effects keep FFI's values, with ids mapped as the monster
   generator maps them.
3. **Who equips what** (decided 2026-12-12). The six FFI jobs (Knight, Thief, Monk, Red, White, Black Mage)
   follow FFI's permissions, promoted classes folded in (Warrior / Knight → Knight, Monk / Master → Monk, Black
   Mage / Wizard → Black Mage, ...), on FFV's pieces too: FFV's Mythril Hammer and Staff go to White Mage as in
   FFI. Ninja and the other FFV jobs follow FFV's rules: the FFV namesake's job group, or FFV's rule for the kind
   (swords to Mystic Knight and Blue Mage, knight swords to the Knight, axes to the Berserker, katanas to the
   Samurai, heavy armor to FFV's heavy-armor jobs, and so on); so FFV's Ninja keeps FFV's Ninja's choice (knives,
   ninja blades, Throw), not FFI's Ninja's. A Ⅰ piece and its FFV namesake allow the same jobs. Freelancer equips
   everything. FFV pieces whose permissions differ in this mod (table "FFV pieces with FFI-mode permissions") are
   swapped in memory while the game is FFI (`FfiItems`, rows `FfiItemRows.FfvWeapon` / `FfvArmor`); FFV's own
   objects come back otherwise.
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
   | Samurai | katanas (FFI has two: Sasuke's Blade is Ninja-only, Masamune is the final chest) | Ashura, Kotetsu, Osafune, Kikuichimonji, Murasame, Murakumo |
   | White / Black Mage | body armor (FFI's armlets were their body armor; armlets are accessories now) | Cotton Robe, Silk Robe, Sage's Surplice, Gaia Gear, Luminous Robe (Elfheim, Melmond, Crescent Lake, Gaia: where FFI sold armlets) |

   Besides these and the merged pieces (decision 1), no FFV equipment or items appear (no Genji gear, no Brave
   Blade).
5. **Spellblade.** Not sold (user decision 2026-12-13, as FFV: the fandom page "Spellblade (Final Fantasy V)").
   A blade joins the !Spellblade list when the party gets its white or black spell: FFV's table
   `MagicSwordData.magicSwordIdList` (Fire -> Fire blade, 18 pairs). The magic plan's three new blades are linked
   the same way to FFI's spells of the same name (`FfiSpellblade`):
   - Dark (Lv. 1): weapon hits blind.
   - Hold (Lv. 2): weapon hits paralyze, 35%.
   - Quake (Lv. 4): weapon hits deal earth damage (×2 on weak foes, miss floating ones).
   FFV picks a blade's on-hit effect by ability id inside its battle code, so the three are carried out by the
   hook the touch attacks use (`FfiSpellRules.Touch`), keyed on the attacker's active blade.
6. **Time Magic: a secret shop in each magic town.** FFI's shops sell some spells our design files under Time
   Magic (Haste, Slow, Slowra, Hold, Stun, Temper, Saber, Fear, Stop, Teleport, Warp). They leave the White and
   Black lists and, with FFV's Time spells, go to a hidden shop (towns and prices: decision 7): a seller
   off the beaten path (behind a counter, in a back room, a hidden corridor), different in each town and
   unmarked on the map.
   Placed (user design, 2026-12-12): a magus (FFIII's field sprite) in a back corner of each magic town's
   Black Magic shop from Melmond on (tools/maps/gen.py places every special seller: the reachable back-row tile farthest from
   the clerk that blocks no one's way). Lufenia has none.
7. **Special sellers** (user design, 2026-12-12): each kind of
   magic FFI has no shop for is sold by its own figure, product groups 1000 + 100·kind + 1 + town index.
   **None before Melmond** (user decision 2026-12-19): their jobs come with the Earth Crystal, and Melmond is the last
   town before it. Until then they started in Corneria.
   - Towns (`SELLER_TOWN`): by FFV level, 1–2 Melmond, 3–4 Crescent Lake, 5 Onrac (of no use before Bahamut), 6 Gaia.
     FFI's own Time spells stay in FFI's town; those of Corneria, Pravoka and Elfheim move to Melmond, except Fear
     (FFV level 5: Onrac).
   - Prices (`SELLER_PRICE`), on FFI's price steps: level 1–6 cost 1000, 2500, 4000, 13,000, 30,000, 40,000. FFI's own
     spells keep FFI's price (Slow 250, Haste 2500, Stop 40,000 ...).
   - Spellblade: no seller (decision 5; the dark knight was removed 2026-12-13).
   - Songs: a bard (FFIII) in the White Magic shop, groups 1501+ (FFV teaches them at pianos). Levels: Sinewy
     Etude and Swift Song 1, Mighty March and Mana's Paean 2, Hero's Rime 3, Requiem 4, Romeo's Ballad 5,
     Alluring Air 6.
   - Summons: an old wizard (FFI's mapobject 28; was the hooded mapobject 84 until 2026-12-13) beside the church
     aisle, a plain shopkeeper (his scene with the priest was removed 2026-12-19), groups 1601+. He stands on the floor right of the
     candlesticks (which are drawn over anyone in their column); the party walks to him between them (2026-12-19, tested in game). Melmond has no
     church: there he stands in the White Magic shop. Lv. 4–5 and Bahamut are story rewards (Phase 6).
   - FFV's White and Black spells FFI never sold (Libra, Mini, Shell, Reflect, Berserk, Esuna, Poison, Toad,
     Drain, Bio, Osmose): **not sold** (user decision 2026-12-13: only what the added jobs need is added;
     `SELL_FFV_ONLY_SPELLS` in tools/items/gen.py).
   The sprites: FFIII's Magus, Bard and Dark Knight field bundles (mapobject 1900 + FFIII job: 1913, 1919,
   1920), copied by the extractor from the FFIII install.

8. **Prices** (decided 2026-12-12): proportionate to where FFI sells things and to the other pieces in the
   same shop; a special piece is never cheaper than a plain one. Rules and the resulting prices: the generated
   table "FFV pieces with FFI-mode prices" (`ffi_prices()` in tools/items/gen.py).
9. **Balance review** (decided 2026-12-12; all in tools/items/gen.py):
   - Light armor: FFI's Thief and Black Belt wore armlets on the body, and armlets are FFV's accessories, so
     they had nothing past Leather Armor. FFV's light armor is sold a step behind the town's heavy armor:
     Copper Cuirass (Pravoka), Kenpo Gi (Elfheim), Silver Plate (Melmond), Ninja Suit and Power Sash
     (Crescent Lake), Diamond Plate (Gaia).
   - Armlets: FFI's Copper and Silver Armlets are one row (FFV's Silver Armlet), so only Elfheim sells it.
     Armlets cost half of FFV's accessory prices since 2026-12-17 (Ruby, as FFV's Power Armlet, was 12000 for
     defense 3).
   - Spears one town earlier: Spear and Mythril Spear (Elfheim), Trident and Wind Spear (Melmond), Heavy
     Lance (Crescent Lake), Twin Lance (Gaia).
   - Consumables FFV also has cost what FFI's economy gives them in FFI mode (the FFV item rows FfiItems swaps
     in, as for equipment): Ether 400 not 1500, Cottage 3300 not 600.
   - Blink (FFV level 4) is sold in Crescent Lake, the last town before Bahamut lifts the level-3 cap.
   - FFI's level 7 Curaja and Blind are spells of their own (they were merged into Curaga and Dark, so Gaia and
     Onrac re-sold those): Curaja (White 6, full HP and cures one ally) in Gaia, Blind (Black 5, Darkness on
     all enemies) in Onrac (tools/magic/gen.py).
   - Mythril Mail is FFV's Mythril Armor (defense 9, was 6 like Iron Armor): between Iron and Knight's, and the
     Red Mage's best body armor. Katanas by attack: Osafune (51) in Crescent Lake, Kotetsu (58) in Gaia.
     Leather Armor has defense 2 in FFI mode (FFV_STATS), a step above Clothes.

## 3. Chests: same as FFI, with a fairness fix

Chests keep FFI's contents. FFI's 32 chest weapons are swords, knives, katanas, axes, hammers and staves, so a
Dragoon, Ranger, Bard, Geomancer, Beastmaster or Samurai finds only the two chest knives and Masamune (the table
"Chest weapons per job" below), while the FFI jobs find 8–31.

Remedy (generated by `tools/items/gen.py`, tables below):
- **When:** these jobs unlock with the Earth crystal (Geomancer and Dancer with Fire), so their pieces start in
  Melmond's shops and tier 3 dungeons.
- **Shops:** the lower steps of each FFV-only ladder in the weapon shops of Melmond, Crescent Lake and Gaia
  ("FFV-only pieces in shops").
- **Gil chests:** the upper steps replace the largest gil chests of the dungeon tier they belong to, the tier's
  dungeons taking turns: 22 of FFI's 106 gil chests ("Gil chests that hold an FFV-only piece"). No FFI equipment or
  item chest changes. Each of those jobs goes from 3 chest weapons to 5–6.
- Armor needs no fix: light-armor jobs get FFI's armlets, Leather Cap and Ribbon, exactly what FFI's Thief and Monk
  have; the dancer gear is in two chests.
- The swaps are data (`FfiItemRows.ChestSwaps`: map, chest entity, content), applied when the dungeons are added
  (5.3).

## Item effects (tested)

FFV runs every consumable on per-item code (function 23, "Unique": its Hi-Potion heals 500 though the row says 100),
so a copied row does nothing by itself, and FFV never runs the Recovery function for items. FFI's own items, per
item:
- FFV has it (Potion, Hi-Potion, Ether, Elixir, Phoenix Down, Antidote, Eye Drops, Gold Needle, Tent, Cottage):
  FFV's own row. FFV's amounts (Hi-Potion 500, Ether 40 MP), not FFI's.
- X-Potion (all HP) and Dry Ether (all MP): in battle the act becomes a cast of FFV's Mix X-Potion (216) / an
  MP-only copy of the Mix Elixir (data 2); in the menu `FfiItemEffects` heals through OwnedItemClient's functions.
  **Tested:** battle HP 1 → 9999 / MP 1 → 999; menu HP 1 → max, MP 1 → max, greyed out when not needed.
- Sleeping Bag: half of max HP to the party, in the menu. **Tested.**
- Echo Grass (cures silence) and Remedy (FFV's Mix Remedy statuses): function groups without the Unique function.
  **Tested** in battle.
- The tonics: copies of FFV's Goliath Tonic, Power Drink, Iron Draft, Speed Shake (generic add-status functions).
  Giant's Tonic **tested** in battle.

## 4. Shops

- FFI's lists, with FFI's items replaced by their new rows and FFI's spells by our spell ids (FFV's spell where
  FFV has the same one, the new 7101+ rows otherwise). FFI's prices.
- Added: the FFV-only ladders (the town's shop of the piece's kind; Melmond has no item shop, so its scrolls
  and Mix ingredients are in the weapon shop), the special sellers (decision 7).
- Town spell levels on FFV's scale, in travel order: Corneria 1, Pravoka 2, Elfheim 3, Melmond 4, Crescent Lake
  and Onrac 5, Gaia and Lufenia 6. The special sellers have their own towns (decision 7); a Time spell in two FFI lists (Exit / Teleport, Warp / Banish) is sold once.
- A spell of the other school (FFI's black Confuse is FFV's white Confuse) moves to that town's shop of its
  school.
- **FFI's economy throughout** (user decision 2026-12-17): monster gil, shops, spells, inns, chests and what shops pay
  are FFI's. An FFI spell costs FFI's price wherever it is sold; FFV-only spells, songs and summons cost what FFI's
  spells do where they are sold (decision 7; table "Spell prices"). `FfiItems` sets the spell prices in FFI mode only.
  Exceptions, from earlier decisions: armlets cost half of FFV's accessory prices, the priest's counsel is 10 gil,
  and 22 gil chests hold an FFV-only piece.

## Open questions (decided as above unless the user says otherwise)

- Ribbon: decided 2026-12-12 with the same-name rules: Ribbon Ⅰ allows the six FFI jobs plus FFV's Ribbon
  jobs (Dancer).
- FFI's Caravan (Bottled Faerie, tonics) stays as in FFI.

## Generated tables

<!-- gen:items (tools/items/gen.py writes this section) -->

### Weapons

| Weapon | Kind | FFI attack | Attack | Looks / hits like | FFI price | Price | Jobs (besides Freelancer) | Effects |
|---|---|---|---|---|---|---|---|---|
| Knife | knife | 5 | 7 | FFV's Knife (merged) | 4 | 150 | Thief, Red Mage, Black Mage, Knight, Ninja, Ranger, Geomancer, Dragoon, Bard, Summoner, Berserker, Samurai, Time Mage, Chemist, Dancer, Blue Mage, Mystic Knight, Beastmaster, Mime |  |
| Dagger | knife | 7 | 14 | FFV's Dagger (merged) | 140 | 300 | Thief, Red Mage, Black Mage, Knight, Ninja, Ranger, Geomancer, Dragoon, Bard, Summoner, Berserker, Samurai, Time Mage, Chemist, Dancer, Blue Mage, Mystic Knight, Beastmaster, Mime |  |
| Mythril Knife | knife | 10 | 23 | FFV's Mythril Knife (merged) | 640 | 450 | Thief, Red Mage, Black Mage, Knight, Ninja, Ranger, Geomancer, Dragoon, Bard, Summoner, Berserker, Samurai, Time Mage, Chemist, Dancer, Blue Mage, Mystic Knight, Beastmaster, Mime |  |
| Cat Claws | knife | 22 | 60 | Assassin's Dagger | 52000 | 52000 | Red Mage, Black Mage, Knight, Ninja, Ranger, Geomancer, Dragoon, Bard, Summoner, Berserker, Samurai, Time Mage, Chemist, Dancer, Blue Mage, Mystic Knight, Beastmaster, Mime |  |
| Rapier | sword | 9 | 23 | Broadsword | 8 | 8 | Thief, Red Mage, Knight, Blue Mage, Mystic Knight |  |
| Saber | sword | 13 | 37 | Mythril Sword | 360 | 360 | Thief, Red Mage, Knight, Blue Mage, Mystic Knight |  |
| Broadsword | sword | 15 | 41 | Coral Sword | 450 | 450 | Red Mage, Knight, Blue Mage, Mystic Knight |  |
| Werebuster | sword | 18 | 48 | Ancient Sword | 6000 | 6000 | Red Mage, Knight, Blue Mage, Mystic Knight | slays beasts and sea monsters |
| Rune Blade | sword | 18 | 48 | Ancient Sword | 5000 | 5000 | Thief, Red Mage, Knight, Blue Mage, Mystic Knight | slays humans and mages |
| Wyrmkiller | sword | 19 | 51 | Rune Blade | 8000 | 8000 | Thief, Red Mage, Knight, Blue Mage, Mystic Knight | slays dragons |
| Coral Sword | sword | 19 | 51 | Rune Blade | 8000 | 8000 | Thief, Red Mage, Knight, Blue Mage, Mystic Knight | slays beasts and sea monsters |
| Longsword | sword | 20 | 54 | Great Sword | 1200 | 1200 | Red Mage, Knight, Blue Mage, Mystic Knight |  |
| Great Sword | sword | 21 | 56 | Flametongue | 8000 | 8000 | Red Mage, Knight, Blue Mage, Mystic Knight | slays humans and mages |
| Razer | sword | 22 | 60 | Icebrand | 60000 | 60000 | Red Mage, Knight | casts Scourge |
| Mythril Sword | sword | 23 | 66 | Icebrand | 3200 | 3200 | Red Mage, Knight, Blue Mage, Mystic Knight |  |
| Vorpal Sword | sword | 24 | 71 | Defender | 30000 | 30000 | Red Mage, Knight |  |
| Flame Sword | sword | 26 | 84 | Enhancer | 10000 | 10000 | Red Mage, Knight, Blue Mage, Mystic Knight | fire |
| Ice Brand | sword | 29 | 98 | Excalibur | 15000 | 15000 | Red Mage, Knight | ice |
| Defender | sword | 30 | 101 | Excalibur | 40000 | 40000 | Red Mage, Knight | casts Blink |
| Sun Blade | sword | 32 | 108 | Ragnarok | 20000 | 20000 | Red Mage, Knight, Blue Mage, Mystic Knight | slays undead |
| Excalibur | sword | 45 | 118 | Brave Blade | 60000 | 60000 | Knight | slays humans and mages/beasts and sea monsters/dragons/undead |
| Scimitar | sword | 10 | 25 | Long Sword | 160 | 160 | Thief, Red Mage, Knight, Blue Mage, Mystic Knight |  |
| Falchion | sword | 15 | 41 | Coral Sword | 360 | 360 | Thief, Red Mage, Knight, Blue Mage, Mystic Knight |  |
| Sasuke's Blade | katana | 33 | 111 | Masamune | 60000 | 60000 | Ninja |  |
| Masamune | katana | 56 | 150 | Murakumo | 60000 | 60000 | Thief, Monk, Red Mage, White Mage, Black Mage, Knight, Samurai |  |
| Nunchaku | nunchaku | 12 | 32 | Flail | 8 | 8 | Monk |  |
| Iron Nunchaku | nunchaku | 16 | 44 | Flail | 160 | 160 | Monk |  |
| Battle Axe | axe | 16 | 44 | War Hammer | 450 | 450 | Knight, Berserker |  |
| Great Axe | axe | 22 | 60 | Gaia Hammer | 1600 | 1600 | Knight, Berserker |  |
| Mythril Axe | axe | 25 | 80 | Thor's Hammer | 3600 | 3600 | Knight, Berserker |  |
| Light Axe | axe | 28 | 91 | Titan's Axe | 10000 | 10000 | Knight, Berserker | slays undead, casts Diara |
| Hammer | hammer | 9 | 23 | Battle Axe | 8 | 8 | White Mage, Knight, Berserker, Time Mage, Chemist, Mime |  |
| Mythril Hammer | hammer | 12 | 28 | FFV's Mythril Hammer (merged) | 2000 | 1050 | White Mage, Knight, Berserker |  |
| Thor's Hammer | hammer | 18 | 48 | Death Sickle | 40000 | 40000 | White Mage, Knight, Berserker | casts Thundara |
| Staff | staff | 6 | 9 | FFV's Staff (merged) | 4 | 200 | Monk, Red Mage, White Mage, Black Mage, Knight, Time Mage, Chemist, Mime |  |
| Healing Staff | staff | 6 | 15 | Staff | 25000 | 25000 | White Mage, Time Mage, Chemist, Mime | casts Heal |
| Power Staff | staff | 12 | 32 | Sage's Staff | 12345 | 12345 | Monk, White Mage, Black Mage, Knight, Time Mage, Chemist, Mime |  |
| Mage's Staff | staff | 12 | 32 | Sage's Staff | 25000 | 25000 | Black Mage, Summoner, Time Mage, Blue Mage, Mime | casts Fira |
| Crosier | staff | 14 | 38 | Sage's Staff | 160 | 160 | Monk, Knight, Time Mage, Chemist, Mime |  |
| Wizard's Staff | staff | 15 | 41 | Judgment Staff | 50000 | 50000 | Black Mage, Summoner, Time Mage, Blue Mage, Mime | casts Confuse |

### Armor

| Armor | Slot (kind) | FFI defense | Defense / M.def / evasion | Based on | FFI price | Price | Jobs (besides Freelancer) | Effects |
|---|---|---|---|---|---|---|---|---|
| Clothes | body (body) | 1 | 0 / 1 / 0 | Leather Armor | 8 | 8 | all |  |
| White Robe | body (robe) | 24 | 8 / 10 / 0 | Gaia Gear | 25000 | 25000 | White Mage, Geomancer, Bard, Summoner, Time Mage, Chemist, Dancer, Blue Mage, Mime | ½ fire, blocks death, casts Invisira |
| Black Robe | body (robe) | 24 | 8 / 10 / 0 | Gaia Gear | 25000 | 25000 | Black Mage, Geomancer, Bard, Summoner, Time Mage, Chemist, Dancer, Blue Mage, Mime | ½ ice, blocks slow/stop, casts Blizzara |
| Leather Armor | body | 4 | 1 / 1 / 0 | FFV's Leather Armor (merged) | 40 | 80 | Thief, Monk, Red Mage, Knight, Ninja, Ranger, Geomancer, Dragoon, Bard, Summoner, Berserker, Samurai, Time Mage, Chemist, Dancer, Blue Mage, Mystic Knight, Beastmaster, Mime |  |
| Chain Mail | body (heavy) | 15 | 4 / 2 / 0 | Bronze Armor | 65 | 65 | Red Mage, Knight, Dragoon, Berserker, Samurai, Mystic Knight, Mime |  |
| Mythril Mail | body (heavy) | 18 | 5 / 2 / 0 | Mythril Armor | 6000 | 6000 | Red Mage, Knight, Dragoon, Berserker, Samurai, Mystic Knight, Mime |  |
| Iron Armor | body | 24 | 6 / 2 / 0 | FFV's Iron Armor (merged) | 640 | 500 | Knight, Dragoon, Berserker, Samurai, Mystic Knight, Mime |  |
| Ice Armor | body (heavy) | 34 | 13 / 2 / 0 | Golden Armor | 30000 | 30000 | Knight, Dragoon, Berserker, Samurai, Mystic Knight, Mime | ½ fire |
| Flame Mail | body (heavy) | 34 | 13 / 2 / 0 | Golden Armor | 30000 | 30000 | Knight, Dragoon, Berserker, Samurai, Mystic Knight, Mime | ½ ice |
| Knight's Armor | body (heavy) | 34 | 13 / 2 / 0 | Golden Armor | 36000 | 36000 | Knight, Dragoon, Berserker, Samurai, Mystic Knight, Mime |  |
| Diamond Armor | body (heavy) | 42 | 21 / 2 / 0 | Genji Armor | 60000 | 60000 | Knight, Dragoon, Berserker, Samurai, Mystic Knight, Mime | ½ lightning |
| Dragon Mail | body (heavy) | 42 | 21 / 2 / 0 | Genji Armor | 60000 | 60000 | Knight, Dragoon, Berserker, Samurai, Mystic Knight, Mime | ½ fire, ½ ice, ½ lightning |
| Copper Armlet | body | 4 | 2 / 3 / 0 | FFV's Silver Armlet (merged) | 800 | 500 | Thief, Monk, Red Mage, White Mage, Black Mage, Knight, Ninja, Ranger, Geomancer, Bard, Summoner, Time Mage, Chemist, Dancer, Blue Mage, Beastmaster, Mime |  |
| Silver Armlet | body | 15 | 2 / 3 / 0 | FFV's Silver Armlet (merged) | 4000 | 500 | Thief, Monk, Red Mage, White Mage, Black Mage, Knight, Ninja, Ranger, Geomancer, Bard, Summoner, Time Mage, Chemist, Dancer, Blue Mage, Beastmaster, Mime |  |
| Ruby Armlet | body | 24 | 3 / 0 / 0 | FFV's Power Armlet (merged) | 40000 | 2500 | Thief, Monk, Red Mage, White Mage, Black Mage, Knight, Ninja, Ranger, Geomancer, Bard, Summoner, Time Mage, Chemist, Dancer, Blue Mage, Beastmaster, Mime |  |
| Diamond Armlet | body | 34 | 4 / 5 / 0 | FFV's Diamond Armlet (merged) | 65000 | 4000 | Thief, Monk, Red Mage, White Mage, Black Mage, Knight, Ninja, Ranger, Geomancer, Bard, Summoner, Time Mage, Chemist, Dancer, Blue Mage, Beastmaster, Mime |  |
| Leather Shield | shield | 2 | 0 / 0 / 10 | FFV's Leather Shield (merged) | 12 | 90 | Knight, Dragoon, Berserker, Samurai, Blue Mage, Mystic Knight, Mime |  |
| Buckler | shield (shield) | 2 | 1 / 0 / 15 | Bronze Shield | 2000 | 2000 | Thief, Red Mage, Knight, Dragoon, Berserker, Samurai, Blue Mage, Mystic Knight, Mime |  |
| Iron Shield | shield | 4 | 2 / 0 / 20 | FFV's Iron Shield (merged) | 80 | 390 | Knight, Dragoon, Berserker, Samurai, Blue Mage, Mystic Knight, Mime |  |
| Mythril Shield | shield | 8 | 3 / 0 / 25 | FFV's Mythril Shield (merged) | 2000 | 590 | Knight, Dragoon, Berserker, Samurai, Blue Mage, Mystic Knight, Mime |  |
| Ice Shield | shield (shield) | 12 | 7 / 5 / 40 | Flame Shield | 10000 | 10000 | Knight, Dragoon, Berserker, Samurai, Blue Mage, Mystic Knight, Mime | ½ fire |
| Flame Shield | shield (shield) | 12 | 7 / 5 / 40 | Flame Shield | 10000 | 10000 | Knight, Dragoon, Berserker, Samurai, Blue Mage, Mystic Knight, Mime | ½ ice |
| Diamond Shield | shield (shield) | 16 | 8 / 0 / 45 | Crystal Shield | 15000 | 15000 | Knight, Dragoon, Berserker, Samurai, Blue Mage, Mystic Knight, Mime | ½ lightning |
| Aegis Shield | shield (shield) | 16 | 8 / 0 / 45 | Crystal Shield | 40000 | 40000 | Knight, Dragoon, Berserker, Samurai, Blue Mage, Mystic Knight, Mime | ½ poison, blocks poison/petrify |
| Protect Cloak | shield (cloak) | 8 | 4 / 0 / 30 | Golden Shield | 20000 | 20000 | Thief, Red Mage, White Mage, Black Mage, Knight |  |
| Leather Cap | head | 1 | 1 / 1 / 0 | FFV's Leather Cap (merged) | 65 | 50 | all |  |
| Ribbon | head (cap) | 1 | 12 / 2 / 0 | Ribbon | 2 | 2 | Thief, Monk, Red Mage, White Mage, Black Mage, Knight, Dancer | ½ fire, ½ ice, ½ lightning, ½ earth, ½ poison, blocks death/silence/sleep/paralysis/blind/poison/petrify/confusion/slow/stop |
| Helm | head (helm) | 3 | 2 / 2 / 0 | Bronze Helm | 80 | 80 | Knight, Dragoon, Berserker, Samurai, Mystic Knight, Mime |  |
| Great Helm | head (helm) | 5 | 5 / 2 / 0 | Mythril Helm | 360 | 360 | Knight, Dragoon, Berserker, Samurai, Mystic Knight, Mime |  |
| Healing Helm | head (helm) | 6 | 10 / 2 / 0 | Diamond Helm | 20000 | 20000 | Knight, Dragoon, Berserker, Samurai, Mystic Knight, Mime | casts Heal |
| Mythril Helm | head (helm) | 6 | 10 / 2 / 0 | Diamond Helm | 2000 | 2000 | Knight, Dragoon, Berserker, Samurai, Mystic Knight, Mime |  |
| Diamond Helm | head (helm) | 8 | 15 / 2 / 0 | Genji Helm | 10000 | 10000 | Knight, Dragoon, Berserker, Samurai, Mystic Knight, Mime |  |
| Leather Gloves | hands (glove) | 1 | 1 / 1 / 0 | Leather Shoes | 50 | 50 | all |  |
| Bronze Gloves | hands (gauntlet) | 2 | 3 / 0 / 0 | Mythril Gloves | 160 | 160 | Knight, Dragoon, Berserker, Samurai, Mystic Knight, Mime |  |
| Steel Gloves | hands (gauntlet) | 4 | 5 / 1 / 0 | Gauntlets | 600 | 600 | Knight, Dragoon, Berserker, Samurai, Mystic Knight, Mime |  |
| Gauntlets | hands (gauntlet) | 6 | 8 / 1 / 0 | Titan's Gloves | 15000 | 15000 | Red Mage, Knight, Dragoon, Berserker, Samurai, Mystic Knight, Mime | casts Thundara |
| Giant's Gloves | hands (gauntlet) | 6 | 8 / 1 / 0 | Titan's Gloves | 10000 | 10000 | Red Mage, Knight, Dragoon, Berserker, Samurai, Mystic Knight, Mime | casts Saber |
| Mythril Gloves | hands (gauntlet) | 6 | 8 / 1 / 0 | Titan's Gloves | 2000 | 2000 | Red Mage, Knight, Dragoon, Berserker, Samurai, Mystic Knight, Mime |  |
| Diamond Gloves | hands (gauntlet) | 8 | 12 / 1 / 0 | Genji Gloves | 20000 | 20000 | Knight, Dragoon, Berserker, Samurai, Mystic Knight, Mime |  |
| Protect Ring | hands (glove) | 8 | 10 / 10 / 0 | Protect Ring | 16000 | 16000 | all | blocks death |

### Items

| Item | Row | FFI price | Price |
|---|---|---|---|
| Potion | FFV's own row | 40 | 40 (FFV: 40) |
| Hi-Potion | FFV's own row | 150 | 150 (FFV: 360) |
| X-Potion | new, copy of Hi-Potion | 0 | 0 |
| Ether | FFV's own row | 150 | 150 (FFV: 1500) |
| Dry Ether | new, copy of Ether | 0 | 0 |
| Elixir | FFV's own row | 0 | 50000 (FFV: 50000) |
| Phoenix Down | FFV's own row | 500 | 500 (FFV: 1000) |
| Antidote | FFV's own row | 50 | 50 (FFV: 30) |
| Eye Drops | FFV's own row | 50 | 50 (FFV: 20) |
| Echo Grass | new, copy of Eye Drops | 50 | 50 |
| Gold Needle | FFV's own row | 500 | 500 (FFV: 150) |
| Remedy | new, copy of Eye Drops | 1500 | 1500 |
| Sleeping Bag | new, copy of Tent | 50 | 50 |
| Tent | FFV's own row | 160 | 160 (FFV: 250) |
| Cottage | FFV's own row | 2000 | 2000 (FFV: 600) |
| Giant's Tonic | new, copy of Goliath Tonic | 1500 | 1500 |
| Strength Tonic | new, copy of Power Drink | 1000 | 1000 |
| Protect Drink | new, copy of Iron Draft | 1000 | 1000 |
| Speed Drink | new, copy of Speed Shake | 1000 | 1000 |
| Lute | new, copy of Canal Key | 0 | 0 |
| Crown | new, copy of Canal Key | 0 | 0 |
| Crystal Eye | new, copy of Canal Key | 0 | 0 |
| Jolt Tonic | new, copy of Canal Key | 0 | 0 |
| Mystic Key | new, copy of Canal Key | 0 | 0 |
| Nitro Powder | new, copy of Canal Key | 0 | 0 |
| Adamantite | new, copy of Canal Key | 0 | 0 |
| Rosetta Stone | new, copy of Canal Key | 0 | 0 |
| Star Ruby | new, copy of Canal Key | 0 | 0 |
| Earth Rod | new, copy of Canal Key | 0 | 0 |
| Levistone | new, copy of Canal Key | 0 | 0 |
| Chime | new, copy of Canal Key | 0 | 0 |
| Rat's Tail | new, copy of Canal Key | 0 | 0 |
| Warp Cube | new, copy of Canal Key | 0 | 0 |
| Bottled Faerie | new, copy of Canal Key | 40000 | 40000 |
| Oxyale | new, copy of Canal Key | 0 | 0 |
| Canoe | new, copy of Canal Key | 0 | 0 |

### Chest weapons per job

Weapons each job can equip among FFI's chest weapons, and with the FFV-only pieces in gil chests.

| Job | FFI chests | With the swaps |
|---|---|---|
| Thief | 8 | 8 |
| Monk | 4 | 4 |
| Red Mage | 20 | 22 |
| White Mage | 7 | 7 |
| Black Mage | 8 | 10 |
| Knight | 27 | 27 |
| Ninja | 4 | 4 |
| Ranger | 2 | 5 |
| Geomancer | 2 | 4 |
| Dragoon | 2 | 5 |
| Bard | 2 | 3 |
| Summoner | 4 | 6 |
| Berserker | 8 | 8 |
| Samurai | 3 | 6 |
| Time Mage | 8 | 10 |
| Chemist | 6 | 6 |
| Dancer | 2 | 2 |
| Blue Mage | 14 | 16 |
| Mystic Knight | 12 | 12 |
| Beastmaster | 2 | 5 |
| Mime | 8 | 10 |

### Gil chests that hold an FFV-only piece

| Dungeon | Map | Chest | Was | Now |
|---|---|---|---|---|
| Cavern of Ice | Map_30061_1 | 9 | 10000 gil | Dragon Fang |
| Cavern of Ice | Map_30061_5 | 11 | 12350 gil | Elven Bow |
| Citadel of Trials | Map_30071_3 | 8 | 7340 gil | Beast Killer |
| Dragon Caves | Map_20121_1 | 21 | 9500 gil | Kikuichimonji |
| Flying Fortress | Map_30111_1 | 9 | 9900 gil | Artemis's Bow |
| Flying Fortress | Map_30111_1 | 12 | 7900 gil | Fuma Shuriken |
| Flying Fortress | Map_30111_1 | 15 | 6720 gil | Dark Matter |
| Flying Fortress | Map_30111_2 | 7 | 13000 gil | Dragon Lance |
| Flying Fortress | Map_30111_3 | 17 | 9500 gil | Tinklebell |
| Flying Fortress | Map_30111_3 | 10 | 9000 gil | Dragon's Whisker |
| Flying Fortress | Map_30111_3 | 16 | 8135 gil | Murakumo |
| Mirage Tower | Map_30101_1 | 7 | 18010 gil | Apollo's Harp |
| Mirage Tower | Map_30101_2 | 7 | 13000 gil | Murasame |
| Mirage Tower | Map_30101_2 | 5 | 12350 gil | Red Slippers |
| Mount Gulg | Map_30051_2 | 8 | 4150 gil | Lilith Rod |
| Mount Gulg | Map_30051_5 | 14 | 7340 gil | Partisan |
| Sunken Shrine | Map_30081_2 | 10 | 9900 gil | Magus Rod |
| Sunken Shrine | Map_30081_6 | 16 | 12350 gil | Holy Lance |
| Sunken Shrine | Map_30081_8 | 38 | 10000 gil | Rune Chime |
| Waterfall Cavern | Map_30091_1 | 4 | 13450 gil | Yoichi's Bow |
| Waterfall Cavern | Map_30091_1 | 5 | 6400 gil | Fire Lash |
| Waterfall Cavern | Map_30091_1 | 6 | 5000 gil | Rainbow Dress |

### FFV-only pieces in shops

| For | Pravoka | Elfheim | Melmond | Crescent Lake | Gaia |
|---|---|---|---|---|---|
| Dragoon (spears) |  | Spear, Mythril Spear | Trident, Wind Spear | Heavy Lance | Twin Lance |
| Ranger (bows) |  |  | Silver Bow | Flame Bow, Frost Bow, Thunder Bow | Killer Bow |
| Bard (harps) |  |  | Silver Harp | Dream Harp | Lamia's Harp |
| Geomancer (bells) |  |  |  | Diamond Bell | Gaia Bell |
| Beastmaster (whips) |  |  | Whip | Blitz Whip | Chain Whip |
| Samurai (katanas) |  |  | Ashura | Osafune | Kotetsu |
| rod casters (rods) |  |  | Rod | Flame Rod, Frost Rod, Thunder Rod | Poison Rod |
| Ninja (Throw) |  |  | Flame Scroll, Water Scroll, Lightning Scroll |  | Shuriken |
| Chemist (Mix) |  |  | Maiden's Kiss, Holy Water | Turtle Shell |  |
| Dancer (dancer gear) |  |  |  |  |  |
| light-armor classes (robes) |  | Cotton Robe | Silk Robe | Sage's Surplice | Gaia Gear, Luminous Robe |
| light armor | Copper Cuirass | Kenpo Gi | Silver Plate | Ninja Suit, Power Sash | Diamond Plate |

Robe classes (FFV's robes besides FFV's own robe wearers): White Mage, Black Mage.

### FFV pieces with FFI-mode permissions

| Piece | FFV's jobs | In this mod |
|---|---|---|
| Coral Sword | Red Mage, Knight, Blue Mage, Mystic Knight | Thief, Red Mage, Knight, Blue Mage, Mystic Knight |
| Rune Blade | Red Mage, Knight, Blue Mage, Mystic Knight | Thief, Red Mage, Knight, Blue Mage, Mystic Knight |
| Icebrand | Knight | Red Mage, Knight |
| Defender | Knight | Red Mage, Knight |
| Battle Axe | Berserker | Knight, Berserker |
| Mythril Hammer | Berserker | White Mage, Knight, Berserker |
| Thor's Hammer | Berserker | White Mage, Knight, Berserker |
| Masamune | Samurai | Thief, Monk, Red Mage, White Mage, Black Mage, Knight, Samurai |
| Staff | Red Mage, White Mage, Time Mage, Chemist, Mime | Monk, Red Mage, White Mage, Black Mage, Knight, Time Mage, Chemist, Mime |
| Healing Staff | Red Mage, White Mage, Time Mage, Chemist, Mime | White Mage, Time Mage, Chemist, Mime |
| Power Staff | Red Mage, White Mage, Time Mage, Chemist, Mime | Monk, White Mage, Black Mage, Knight, Time Mage, Chemist, Mime |
| Ribbon | Dancer | Thief, Monk, Red Mage, White Mage, Black Mage, Knight, Dancer |
| Leather Armor | all | Thief, Monk, Red Mage, Knight, Ninja, Ranger, Geomancer, Dragoon, Bard, Summoner, Berserker, Samurai, Time Mage, Chemist, Dancer, Blue Mage, Mystic Knight, Beastmaster, Mime |
| Cotton Robe | Red Mage, White Mage, Black Mage, Geomancer, Bard, Summoner, Time Mage, Chemist, Dancer, Blue Mage, Mime | White Mage, Black Mage, Geomancer, Bard, Summoner, Time Mage, Chemist, Dancer, Blue Mage, Mime |
| Silk Robe | Red Mage, White Mage, Black Mage, Geomancer, Bard, Summoner, Time Mage, Chemist, Dancer, Blue Mage, Mime | White Mage, Black Mage, Geomancer, Bard, Summoner, Time Mage, Chemist, Dancer, Blue Mage, Mime |
| Sage's Surplice | Red Mage, White Mage, Black Mage, Geomancer, Bard, Summoner, Time Mage, Chemist, Dancer, Blue Mage, Mime | White Mage, Black Mage, Geomancer, Bard, Summoner, Time Mage, Chemist, Dancer, Blue Mage, Mime |
| Gaia Gear | Red Mage, White Mage, Black Mage, Geomancer, Bard, Summoner, Time Mage, Chemist, Dancer, Blue Mage, Mime | White Mage, Black Mage, Geomancer, Bard, Summoner, Time Mage, Chemist, Dancer, Blue Mage, Mime |
| Luminous Robe | Red Mage, White Mage, Black Mage, Geomancer, Bard, Summoner, Time Mage, Chemist, Dancer, Blue Mage, Mime | White Mage, Black Mage, Geomancer, Bard, Summoner, Time Mage, Chemist, Dancer, Blue Mage, Mime |
| Black Robe | Red Mage, White Mage, Black Mage, Geomancer, Bard, Summoner, Time Mage, Chemist, Dancer, Blue Mage, Mime | Black Mage, Geomancer, Bard, Summoner, Time Mage, Chemist, Dancer, Blue Mage, Mime |
| White Robe | Red Mage, White Mage, Black Mage, Geomancer, Bard, Summoner, Time Mage, Chemist, Dancer, Blue Mage, Mime | White Mage, Geomancer, Bard, Summoner, Time Mage, Chemist, Dancer, Blue Mage, Mime |
| Mythril Gloves | Knight, Dragoon, Berserker, Samurai, Mystic Knight, Mime | Red Mage, Knight, Dragoon, Berserker, Samurai, Mystic Knight, Mime |
| Gauntlets | Knight, Dragoon, Berserker, Samurai, Mystic Knight, Mime | Red Mage, Knight, Dragoon, Berserker, Samurai, Mystic Knight, Mime |
| Silver Armlet | Thief, Monk, Red Mage, White Mage, Black Mage, Ninja, Ranger, Geomancer, Bard, Summoner, Time Mage, Chemist, Dancer, Blue Mage, Beastmaster, Mime | Thief, Monk, Red Mage, White Mage, Black Mage, Knight, Ninja, Ranger, Geomancer, Bard, Summoner, Time Mage, Chemist, Dancer, Blue Mage, Beastmaster, Mime |
| Power Armlet | Thief, Monk, Red Mage, White Mage, Black Mage, Ninja, Ranger, Geomancer, Bard, Summoner, Time Mage, Chemist, Dancer, Blue Mage, Beastmaster, Mime | Thief, Monk, Red Mage, White Mage, Black Mage, Knight, Ninja, Ranger, Geomancer, Bard, Summoner, Time Mage, Chemist, Dancer, Blue Mage, Beastmaster, Mime |
| Diamond Armlet | Thief, Monk, Red Mage, White Mage, Black Mage, Ninja, Ranger, Geomancer, Bard, Summoner, Time Mage, Chemist, Dancer, Blue Mage, Beastmaster, Mime | Thief, Monk, Red Mage, White Mage, Black Mage, Knight, Ninja, Ranger, Geomancer, Bard, Summoner, Time Mage, Chemist, Dancer, Blue Mage, Beastmaster, Mime |

### Spell prices

| Spell | FFV's price | In this mod | Why |
|---|---|---|---|
| Blink | 3000 | 50 | FFI's price |
| Cure | 180 | 50 | FFI's price |
| Dia | - | 50 | FFI's price |
| Fire | 150 | 50 | FFI's price |
| Focus | - | 50 | FFI's price |
| Protect | 280 | 50 | FFI's price |
| Sleep | 300 | 50 | FFI's price |
| Thunder | 150 | 50 | FFI's price |
| Blindna | - | 250 | FFI's price |
| Blizzard | 150 | 250 | FFI's price |
| Dark | - | 250 | FFI's price |
| Invis | - | 250 | FFI's price |
| NulShock | - | 250 | FFI's price |
| Silence | 280 | 250 | FFI's price |
| Slow | 80 | 250 | FFI's price |
| Temper | - | 250 | FFI's price |
| Chocobo | 300 | 1000 | FFV only, level 1 |
| Cura | 620 | 1000 | FFI's price |
| Diara | - | 1000 | FFI's price |
| Fira | 600 | 1000 | FFI's price |
| Focara | - | 1000 | FFI's price |
| Heal | - | 1000 | FFI's price |
| Hold | - | 1000 | FFI's price |
| NulBlaze | - | 1000 | FFI's price |
| Regen | 100 | 1000 | FFV only, level 1 |
| Remora | 250 | 1000 | FFV only, level 1 |
| Sinewy Etude | - | 1000 | FFV only |
| Speed | 30 | 1000 | FFV only, level 1 |
| Swift Song | - | 1000 | FFV only |
| Sylph | 350 | 1000 | FFV only, level 1 |
| Thundara | 600 | 1000 | FFI's price |
| Blizzara | 600 | 2500 | FFI's price |
| Confuse | 650 | 2500 | FFI's price |
| Fear | - | 2500 | FFI's price |
| Float | 300 | 2500 | FFV only, level 2 |
| Haste | 320 | 2500 | FFI's price |
| Ifrit | - | 2500 | FFV only |
| Mana's Paean | - | 2500 | FFV only |
| Mighty March | - | 2500 | FFV only |
| Mute | 320 | 2500 | FFV only, level 2 |
| NulFrost | - | 2500 | FFI's price |
| Poisona | 90 | 2500 | FFI's price |
| Ramuh | - | 2500 | FFV only |
| Shiva | - | 2500 | FFV only |
| Sleepra | - | 2500 | FFI's price |
| Vox | - | 2500 | FFI's price |
| Catoblepas | - | 4000 | FFV only |
| Curaga | 6000 | 4000 | FFI's price |
| Diaga | - | 4000 | FFI's price |
| Firaga | 6000 | 4000 | FFI's price |
| Golem | - | 4000 | FFV only |
| Gravity | 620 | 4000 | FFV only, level 3 |
| Healara | - | 4000 | FFI's price |
| Hero's Rime | - | 4000 | FFV only |
| Raise | 700 | 4000 | FFI's price |
| Scourge | - | 4000 | FFI's price |
| Slowra | - | 4000 | FFI's price |
| Teleport | 600 | 4000 | FFI's price |
| Titan | - | 4000 | FFV only |
| Comet | 3000 | 13000 | FFV only, level 4 |
| Death | 10000 | 13000 | FFI's price |
| Invisira | - | 13000 | FFI's price |
| Protera | - | 13000 | FFI's price |
| Quake | - | 13000 | FFI's price |
| Requiem | - | 13000 | FFV only |
| Return | 3000 | 13000 | FFV only, level 4 |
| Slowga | 3000 | 13000 | FFV only, level 4 |
| Stona | - | 13000 | FFI's price |
| Stun | - | 13000 | FFI's price |
| Thundaga | 6000 | 13000 | FFI's price |
| Blind | - | 30000 | FFI's price |
| Blizzaga | 6000 | 30000 | FFI's price |
| Break | 3000 | 30000 | FFI's price |
| Curaja | - | 30000 | FFI's price |
| Diaja | - | 30000 | FFI's price |
| Graviga | 6000 | 30000 | FFV only, level 5 |
| Hastega | 6000 | 30000 | FFV only, level 5 |
| Healaga | - | 30000 | FFI's price |
| NulDeath | - | 30000 | FFI's price |
| Old | 6000 | 30000 | FFV only, level 5 |
| Romeo's Ballad | - | 30000 | FFV only |
| Saber | - | 30000 | FFI's price |
| Alluring Air | - | 40000 | FFV only |
| Arise | 10000 | 40000 | FFI's price |
| Banish | 10000 | 40000 | FFI's price |
| Dispel | 10000 | 40000 | FFI's price |
| Flare | 10000 | 40000 | FFI's price |
| Holy | 10000 | 40000 | FFI's price |
| Kill | - | 40000 | FFI's price |
| Meteor | 10000 | 40000 | FFV only, level 6 |
| NulAll | - | 40000 | FFI's price |
| Quick | 10000 | 40000 | FFV only, level 6 |
| Stop | 580 | 40000 | FFI's price |

### FFV pieces with FFI-mode prices

Merged pieces cost FFI's price; FFV-only pieces cost what an FFI piece of their power costs, x1.3 when special (element, status, stats, ability).

| Piece | FFV's price | In this mod | Why |
|---|---|---|---|
| Ashura | 5800 | 300 | power 42 |
| Blitz Whip | 2200 | 320 | power 42, within Crescent Lake's 320-3600 |
| Chain Whip | 3300 | 26000 | power 52, within Gaia's 26000-52000 |
| Copper Cuirass | 350 | 280 | power 3 |
| Cotton Robe | 300 | 210 | power 2 |
| Dagger | 300 | 140 | FFI's price (merged) |
| Diamond Armlet | 4000 | 2000 | armlet: half FFV's price |
| Diamond Bell | 500 | 320 | power 24, within Crescent Lake's 320-3600 |
| Diamond Plate | 6000 | 21000 | power 13, within Gaia's 8000-16000, special |
| Dream Harp | 1600 | 320 | power 25, within Crescent Lake's 320-3600 |
| Flame Bow | 2500 | 3200 | power 39, within Crescent Lake's 320-3600, special, at least Crescent Lake's middle plain price 3200 |
| Flame Rod | 750 | 3200 | power 16, within Crescent Lake's 320-3600, special, at least Crescent Lake's middle plain price 3200 |
| Frost Bow | 2500 | 3200 | power 39, within Crescent Lake's 320-3600, special, at least Crescent Lake's middle plain price 3200 |
| Frost Rod | 750 | 3200 | power 16, within Crescent Lake's 320-3600, special, at least Crescent Lake's middle plain price 3200 |
| Gaia Bell | 9000 | 26000 | power 35, within Gaia's 26000-52000 |
| Gaia Gear | 2000 | 8000 | power 8, within Gaia's 8000-16000 |
| Heavy Lance | 8100 | 1200 | power 54 |
| Iron Armor | 500 | 640 | FFI's price (merged) |
| Iron Shield | 390 | 80 | FFI's price (merged) |
| Kenpo Gi | 450 | 600 | power 5 |
| Killer Bow | 5000 | 26000 | power 49, within Gaia's 26000-52000 |
| Knife | 150 | 4 | FFI's price (merged) |
| Kotetsu | 11800 | 26000 | power 58, within Gaia's 26000-52000 |
| Lamia's Harp | 3200 | 26000 | power 35, within Gaia's 26000-52000 |
| Leather Armor | 80 | 40 | FFI's price (merged) |
| Leather Cap | 50 | 65 | FFI's price (merged) |
| Leather Shield | 90 | 12 | FFI's price (merged) |
| Luminous Robe | 4000 | 8000 | power 11, within Gaia's 8000-16000 |
| Mythril Hammer | 1050 | 2000 | FFI's price (merged) |
| Mythril Knife | 450 | 640 | FFI's price (merged) |
| Mythril Shield | 590 | 2000 | FFI's price (merged) |
| Mythril Spear | 790 | 210 | power 30 |
| Ninja Suit | 3000 | 2000 | power 9 |
| Osafune | 8800 | 890 | power 51 |
| Poison Rod | 1500 | 52000 | power 32, within Gaia's 26000-52000, special, at least Gaia's middle plain price 52000 |
| Power Armlet | 2500 | 1250 | armlet: half FFV's price |
| Power Sash | 4500 | 6800 | power 11, special |
| Rod | 200 | 80 | power 8, within Melmond's 80-1200 |
| Sage's Surplice | 1000 | 2600 | power 6, special |
| Silk Robe | 500 | 360 | power 4 |
| Silver Armlet | 500 | 250 | armlet: half FFV's price |
| Silver Bow | 1500 | 250 | power 38 |
| Silver Harp | 800 | 80 | power 15, within Melmond's 80-1200 |
| Silver Plate | 600 | 2000 | power 7 |
| Spear | 100 | 110 | power 25 |
| Staff | 200 | 4 | FFI's price (merged) |
| Thunder Bow | 2500 | 3200 | power 39, within Crescent Lake's 320-3600, special, at least Crescent Lake's middle plain price 3200 |
| Thunder Rod | 750 | 3200 | power 16, within Crescent Lake's 320-3600, special, at least Crescent Lake's middle plain price 3200 |
| Trident | 2700 | 360 | power 38, special, at least Melmond's middle plain price 360 |
| Twin Lance | 10800 | 26000 | power 61, within Gaia's 26000-52000 |
| Whip | 1100 | 150 | power 26 |
| Wind Spear | 5400 | 590 | power 44, special |

### Shops

FFI's lists with our rows. From Melmond on, Time spells are sold by a magus in the Black Magic shop, songs by
a bard in the White Magic shop and summons by an old wizard in the church (Melmond: the White Magic shop).
Spellblades are not sold: each comes with its spell. FFV's White / Black spells FFI
never sold are not sold (decision 7); then the FFV-only ladders.

| Town | Shop | Group | Sells |
|---|---|---|---|
| Corneria | Weapons | 1001 | Nunchaku, Knife, Staff, Rapier, Hammer |
| Corneria | Armor | 1002 | Clothes, Leather Armor, Chain Mail |
| Corneria | Items | 1003 | Potion, Hi-Potion, Ether, Phoenix Down, Antidote, Eye Drops, Echo Grass, Gold Needle, Remedy, Sleeping Bag, Tent, Cottage |
| Corneria | White Magic | 1004 | Cure, Dia, Protect |
| Corneria | Black Magic | 1005 | Fire, Thunder, Sleep, Focus |
| Pravoka | Weapons | 1006 | Hammer, Broadsword Ⅰ, Battle Axe Ⅰ, Scimitar |
| Pravoka | Armor | 1007 | Leather Armor, Chain Mail, Iron Armor, Leather Shield, Leather Gloves, Copper Cuirass |
| Pravoka | Items | 1008 | Potion, Hi-Potion, Ether, Phoenix Down, Antidote, Eye Drops, Echo Grass, Gold Needle, Remedy, Sleeping Bag, Tent, Cottage |
| Pravoka | White Magic | 1009 | Invis, Blindna, Silence, NulShock |
| Pravoka | Black Magic | 1010 | Blizzard, Dark |
| Elfheim | Weapons | 1011 | Iron Nunchaku, Dagger, Crosier, Saber, Spear, Mythril Spear |
| Elfheim | Armor | 1012 | Iron Armor, Silver Armlet, Iron Shield, Leather Cap, Helm, Cotton Robe, Kenpo Gi |
| Elfheim | Items | 1013 | Potion, Hi-Potion, Ether, Phoenix Down, Antidote, Eye Drops, Echo Grass, Gold Needle, Remedy, Sleeping Bag, Tent, Cottage |
| Elfheim | White Magic | 1014 | Cura, Diara, NulBlaze, Heal, Confuse |
| Elfheim | White Magic | 1015 | Poisona, Vox, NulFrost |
| Elfheim | Black Magic | 1016 | Fira, Thundara, Focara |
| Elfheim | Black Magic | 1017 | Sleepra, Blizzara |
| Melmond | Weapons | 1018 | Crosier, Saber, Longsword Ⅰ, Falchion, Trident, Wind Spear, Silver Bow, Silver Harp, Whip, Ashura, Rod, Flame Scroll, Water Scroll, Lightning Scroll, Maiden's Kiss, Holy Water |
| Melmond | Armor | 1019 | Knight's Armor, Great Helm, Bronze Gloves, Steel Gloves, Silk Robe, Silver Plate |
| Melmond | White Magic | 1020 | Raise, Curaga, Diaga, Healara |
| Melmond | Black Magic | 1021 | Firaga, Scourge |
| Crescent Lake | Weapons | 1022 | Mythril Knife, Mythril Sword Ⅰ, Mythril Hammer, Mythril Axe, Heavy Lance, Flame Bow, Frost Bow, Thunder Bow, Dream Harp, Diamond Bell, Blitz Whip, Osafune, Flame Rod, Frost Rod, Thunder Rod |
| Crescent Lake | Armor | 1023 | Mythril Mail, Mythril Shield, Buckler, Mythril Helm Ⅰ, Mythril Gloves Ⅰ, Sage's Surplice, Ninja Suit, Power Sash |
| Crescent Lake | Items | 1024 | Potion, Hi-Potion, Ether, Phoenix Down, Antidote, Eye Drops, Echo Grass, Gold Needle, Remedy, Sleeping Bag, Tent, Cottage, Turtle Shell |
| Crescent Lake | White Magic | 1025 | Stona, Protera, Blink, Invisira |
| Crescent Lake | Black Magic | 1026 | Quake, Thundaga, Death |
| Onrac | Items | 1027 | Potion, Hi-Potion, Ether, Phoenix Down, Antidote, Eye Drops, Echo Grass, Gold Needle, Remedy, Sleeping Bag, Tent, Cottage |
| Onrac | White Magic | 1028 | NulDeath, Healaga |
| Onrac | Black Magic | 1029 | Blind |
| Gaia | Weapons | 1030 | Cat Claws, Twin Lance, Killer Bow, Lamia's Harp, Gaia Bell, Chain Whip, Kotetsu, Poison Rod, Shuriken |
| Gaia | Armor | 1031 | Power Armlet, Protect Ring Ⅰ, Gaia Gear, Luminous Robe, Diamond Plate |
| Gaia | Items | 1032 | Potion, Hi-Potion, Ether, Phoenix Down, Antidote, Eye Drops, Echo Grass, Gold Needle, Remedy, Sleeping Bag, Tent, Cottage |
| Gaia | White Magic | 1033 | Curaja, Diaja |
| Gaia | Black Magic | 1034 | Break, Blizzaga |
| Lufenia | White Magic | 1035 | Arise |
| Lufenia | Black Magic | 1036 | Flare |
| Caravan | Caravan | 1037 | Bottled Faerie |
| Caravan | Caravan | 1038 | Strength Tonic, Giant's Tonic, Protect Drink, Speed Drink |
| Gaia | White Magic | 1039 | Holy, NulAll, Dispel |
| Gaia | Black Magic | 1040 | Kill |
|  | Inn | 1101 | 30 gil |
|  | Inn | 1102 | 50 gil |
|  | Inn | 1103 | 100 gil |
|  | Inn | 1104 | 100 gil |
|  | Inn | 1105 | 200 gil |
|  | Inn | 1106 | 300 gil |
|  | Inn | 1107 | 500 gil |
|  | Church | 1201 | 10 gil |
|  | Church | 1202 | 10 gil |
|  | Church | 1203 | 10 gil |
|  | Church | 1204 | 10 gil |
|  | Church | 1205 | 10 gil |
|  | Church | 1206 | 10 gil |
| Melmond | Time Magic (Black Magic shop) | 1304 | Speed, Slow, Regen, Mute, Haste, Float, Temper, Hold, Teleport, Slowra |
| Crescent Lake | Time Magic (Black Magic shop) | 1305 | Gravity, Comet, Slowga, Return, Stun |
| Onrac | Time Magic (Black Magic shop) | 1306 | Graviga, Hastega, Old, Saber, Fear |
| Gaia | Time Magic (Black Magic shop) | 1307 | Stop, Meteor, Quick, Banish |
| Melmond | Songs (White Magic shop) | 1504 | Sinewy Etude, Swift Song, Mighty March, Mana's Paean |
| Crescent Lake | Songs (White Magic shop) | 1505 | Hero's Rime, Requiem |
| Onrac | Songs (White Magic shop) | 1506 | Romeo's Ballad |
| Gaia | Songs (White Magic shop) | 1507 | Alluring Air |
| Melmond | Summons (White Magic shop) | 1604 | Chocobo, Sylph, Remora, Shiva, Ramuh, Ifrit |
| Crescent Lake | Summons (church) | 1605 | Titan, Golem, Catoblepas |

<!-- /gen:items -->
