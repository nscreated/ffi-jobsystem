"""Where each monster is met and what kind of monster it is: the judgment calls behind match.py. Edit here.

Positions are scene + fraction (0 = the scene's start, 1 = its end). FFV's acts are its three worlds.
"""

ARCH = {   # code: (name, what it means)
    "F": ("Fodder", "Weak plain attacker, usually met in groups"),
    "B": ("Bruiser", "No magic; HP and attack do the work"),
    "T": ("Armored tank", "High defense; wants magic or heavy weapons"),
    "S": ("Weapon-proof slime", "Little HP, but weapons barely scratch it: meant for magic"),
    "G": ("Glass cannon", "Hits far above its HP: kill it first"),
    "M": ("Multi-hitter", "Many weaker blows: armor matters more than HP"),
    "E": ("Evasive", "Hard to hit: spirits, flyers, quick beasts"),
    "C": ("Status toucher", "Ordinary body; its blows poison, paralyze, blind or put to sleep"),
    "D": ("Deadly special", "The danger is one skill: petrify, KO, gaze"),
    "K": ("Caster", "Black or status magic; weak blows"),
    "H": ("Support caster", "Heals or buffs its side"),
    "P": ("Pack skill user", "Small monsters in groups that each have a breath or party-wide skill"),
    "X": ("Breath / skill user", "Large monster that mixes blows with a breath or quake"),
    "R": ("Dragon", "Top of its area: several times the usual HP"),
    "L": ("Rare elite", "Uncommon, usually alone, well above its area"),
    "O": ("Boss", "Story boss or guard, matched to a named FFV boss"),
    "Z": ("Superboss", "Optional, harder than the story around it"),
    "Q": ("Gimmick", "Built around a trick (1 HP, 99% evasion, always flees): not used for ranges"),
}

FFV_SCENES = [("1.1", "Wind Shrine to North Mountain"), ("1.2", "Walse to the Library of the Ancients"),
              ("1.3", "Desert, meteorites, Ronka Ruins"), ("2.1", "Big Bridge to Drakenvale"),
              ("2.2", "Zeza's fleet, Barrier Tower, Forest of Moore"), ("2.3", "Castle Exdeath"),
              ("3.1", "Merged world, Ghido's Cave, Pyramid of Moore"), ("3.2", "Island Shrine, Fork Tower, Trench, Istory"),
              ("3.3", "Interdimensional Rift")]
# FFV's monster ids run in story order: the ids of each scene, in that order
r = lambda a, b: list(range(a, b + 1))
FFV_ORDER = [r(1, 11) + r(13, 27), r(28, 32) + r(34, 44) + r(46, 53), r(55, 64) + r(218, 220) + r(65, 74),
             [78, 79] + r(75, 77) + r(80, 92) + r(94, 103), r(105, 114) + r(116, 120), r(121, 132),
             r(133, 138) + [140, 141] + r(143, 150) + r(152, 154), r(155, 161) + r(163, 166) + r(168, 183), r(187, 216)]
FFV_GIMMICK = {12, 36, 45, 93, 102, 104, 139}
FFV_FREAK = {62, 87, 88}                         # far above their area (Prototype, Sandcrawler, Shield Dragon): no range uses them
# archetypes of FFV's World 1 and 2 monsters (one monster may serve as a model for several); World 3 goes by rule
FFV_ARCH = {
    "F": [1, 2, 3, 4, 5, 6, 8, 13, 14, 15, 16, 17, 20, 21, 38, 41, 48, 78, 79, 218],
    "B": [18, 32, 46, 49, 58, 65, 66, 68, 76, 77, 81, 91, 94, 98, 114, 118, 121, 128, 129],
    "T": [27, 37, 39, 43, 56, 60, 69, 90, 107, 111, 113, 127],
    "S": [24, 52, 75, 83, 89],
    "G": [55, 58, 100, 105, 119, 122],
    "M": [32, 37, 66, 98, 100, 113, 118, 122],
    "E": [25, 26, 42, 59, 106, 108, 220],
    "C": [7, 9, 23, 28, 34, 64, 71, 72, 75, 84, 95, 96, 101],
    "D": [22, 26, 51, 60, 108, 109, 126],
    "K": [11, 29, 30, 47, 50, 51, 67, 70, 116, 124, 126],
    "H": [70, 82, 97, 112, 123],
    "P": [10, 31, 44, 57, 59, 86, 99, 219],
    "X": [31, 57, 63, 80, 92, 103, 110],
    "R": [39, 61, 73, 74, 103, 120, 125, 130, 131, 132],
    "L": [19, 35, 53, 61, 73, 85],
}

FFI_SCENES = [("1.1", "Corneria, Chaos Shrine, Pravoka"), ("1.2", "The sea, Elfheim, Marsh Cave, Astos"),
              ("1.3", "Melmond, Cavern of Earth"), ("2.1", "Crescent Lake, rivers, Mount Gulg"),
              ("2.2", "Cavern of Ice, Citadel of Trials"), ("2.3", "Sunken Shrine"),
              ("3.1", "Airship lands, Waterfall, Mirage Tower"), ("3.2", "Flying Fortress"),
              ("3.3", "Chaos Shrine, 2000 years ago")]
# FFI scene -> (start, end) on FFV's scale, where 0 = start of FFV 1.1 and 6 = end of 2.3
TO_FFV = [(0, 1), (1, 2), (2, 3), (3, 3.5), (3.5, 4), (4, 4.5), (4.5, 5), (5, 5.5), (5.5, 6)]

# FFI id: (archetype, scene, fraction, why)
FFI = {
    1: ("F", "1.1", .02, "First enemy of the game"), 2: ("F", "1.1", .25, "A sturdier Goblin"),
    3: ("F", "1.1", .2, "Quick pack animal, no skill"), 4: ("F", "1.2", .15, "Wolf pack one area later"),
    5: ("C", "1.2", .35, "Plain body, poisonous blows"), 6: ("P", "2.2", .1, "Packs whose every member can cast Icestorm"),
    7: ("B", "1.2", .4, "FFI's twin of the Ogre; first met alone near Pravoka"), 8: ("X", "2.1", .65, "Two blows or Blaze"),
    9: ("D", "3.1", .2, "The gaze is the threat, not the bite"), 10: ("B", "1.3", .7, "Textbook magicless giant"),
    11: ("B", "2.2", .4, "Hill Gigas, colder and stronger"), 12: ("B", "2.1", .8, "Strongest blow on Mount Gulg"),
    13: ("F", "1.2", .05, "Common sea enemy"), 14: ("F", "1.2", .3, "Leads Sahagin at sea"),
    15: ("B", "2.3", .45, "Front-line fighter of the Sunken Shrine"), 16: ("F", "1.1", .85, "Nine at once in one story fight: must be weak"),
    17: ("F", "1.2", .12, "A Pirate at sea, met in groups"), 18: ("B", "1.2", .6, "The sea's big body"),
    19: ("B", "2.3", .6, "Large, plain, high HP"), 20: ("E", "1.2", .05, "10 HP and hard to hit; its gaze paralyzes"),
    21: ("D", "2.3", .65, "Gaze and Flash matter more than its blows"), 22: ("F", "1.1", .05, "Starter undead"),
    23: ("B", "1.2", .85, "Skeleton grown into a fighter"), 24: ("F", "1.1", .7, "Plain worm"),
    25: ("M", "1.2", .6, "Eight feeble blows that each may paralyze"), 26: ("F", "1.3", .3, "Pack beast without a skill"),
    27: ("P", "2.1", .6, "Packs that breathe Blaze"), 28: ("B", "1.2", .4, "Your example of the magicless bruiser"),
    29: ("B", "1.3", .15, "A stronger Ogre, first met later"), 30: ("K", "2.1", .25, "An Ogre that casts sleep, hold and ice"),
    31: ("C", "1.2", .3, "Weak bite, poison"), 32: ("B", "1.3", .2, "The big snake: no poison, harder bite"),
    33: ("F", "2.3", .15, "Large shoals of plain biters"), 34: ("C", "1.2", .65, "Poison sting, two blows"),
    35: ("M", "2.3", .3, "Three blows, poison"), 36: ("B", "1.3", .5, "Plain heavy hitter"),
    37: ("B", "2.2", .65, "Minotaur raised as undead"), 38: ("M", "1.3", .6, "Claw, claw, bite, and it regenerates"),
    39: ("B", "2.3", .4, "Troll with one big blow instead of three"), 40: ("E", "1.2", .45, "Spirit: blinds, modest attack"),
    41: ("E", "1.3", .4, "Spirit: paralyzes, hard to hit"), 42: ("E", "2.2", .2, "The evasive spirit of the Ice Cavern"),
    43: ("G", "2.3", .5, "FFI's highest attack for its HP in the Shrine"), 44: ("F", "1.1", .35, "Slow starter undead"),
    45: ("C", "1.2", .45, "Paralysis is the danger, not the damage"), 46: ("C", "1.3", .3, "A faster Ghoul"),
    47: ("C", "1.3", .4, "Harder blow than the Ghast, same paralysis"), 48: ("L", "3.3", .2, "Huge, rare, no tricks"),
    49: ("X", "3.1", .35, "Earthquake hits everyone"), 50: ("T", "2.1", .8, "Armored, never dodges"),
    51: ("O", "2.2", .95, "Guards the Levistone; also a random enemy later"), 52: ("O", "3.3", .9, "Rare guard of the last floor: Death and Break"),
    53: ("D", "2.2", .75, "Gaze first, poison second"), 54: ("D", "3.2", .4, "Gaze, plus ten weak paralyzing snake bites"),
    55: ("C", "3.1", .4, "Two blows, poison"), 56: ("K", "2.2", .75, "Low-tier black and status magic"),
    57: ("T", "2.1", .2, "Armored insect"), 58: ("L", "2.2", .75, "Rare, usually alone, hits like a dragon"),
    59: ("M", "1.3", .6, "Two quick blows"), 60: ("M", "3.1", .4, "Lesser Tiger, two areas on"),
    61: ("D", "3.1", .6, "Paralysis, gaze and drain"), 62: ("K", "3.2", .5, "A Vampire with -ara spells"),
    63: ("M", "1.2", .65, "Four light blows"), 64: ("K", "2.1", .3, "Fire, Fira, Hold; armored"),
    65: ("B", "1.3", .95, "Heavy fists on Lich's floor"), 66: ("B", "2.1", .5, "Heavy fists, fire-proof"),
    67: ("R", "2.2", .55, "Icestorm, evasive"), 68: ("R", "2.1", .95, "Blaze; top of Mount Gulg"),
    69: ("R", "2.2", .85, "A dragon without breath: HP, armor, paralysis"), 70: ("S", "1.2", .4, "Defense 255 in FFI: the first must-use-magic enemy"),
    71: ("G", "1.2", .65, "Ogre Chief's attack on a small body"), 72: ("G", "1.3", .5, "Gray Ooze, one area on"),
    73: ("S", "3.2", .2, "Defense 255 in FFI: the late must-use-magic enemy"), 74: ("F", "1.1", .75, "Small spider"),
    75: ("C", "1.2", .5, "Weak bite, strong poison"), 76: ("P", "3.1", .5, "Groups with Poison Darts"),
    77: ("M", "2.1", .3, "Three blows, quick and evasive"), 78: ("T", "3.1", .3, "Armored, three blows"),
    79: ("T", "3.1", .75, "Baretta with one crushing blow"), 80: ("C", "1.3", .5, "Puts to sleep by touch"),
    81: ("C", "2.2", .7, "A Mummy with twice the body"), 82: ("D", "1.3", .5, "Harmless blow, but it petrifies"),
    83: ("D", "2.1", .4, "Fire Cockatrice: the gaze is the danger"), 84: ("C", "3.1", .5, "Flying, poisonous tail"),
    85: ("B", "3.1", .6, "A Wyvern without poison, all muscle"), 86: ("L", "3.1", .5, "Rare dinosaur"),
    87: ("L", "3.1", .95, "The strongest wild enemy in FFI"), 88: ("F", "2.1", .05, "River shoals"),
    89: ("F", "2.2", .3, "Bigger river shoals"), 90: ("B", "2.1", .25, "River brute"),
    91: ("B", "2.2", .9, "Northern river brute"), 92: ("M", "2.1", .35, "Three tentacles, poison"),
    93: ("M", "3.1", .55, "An Ochu twice over"), 94: ("M", "2.1", .3, "Three heads, three bites"),
    95: ("X", "2.1", .6, "Hydra that breathes Blaze"), 96: ("T", "3.1", .45, "Armored machine"),
    97: ("T", "3.2", .5, "The heavier machine"), 98: ("B", "2.3", .6, "Heavy fists, water"),
    99: ("E", "3.2", .3, "The elemental you cannot hit"), 100: ("K", "2.3", .75, "Status and lightning magic, feeble blow"),
    101: ("K", "3.2", .55, "Water Naga's stronger sister"), 102: ("X", "3.1", .5, "Four blows or Blaze"),
    103: ("X", "3.3", .25, "Chimera with Stone Gas"), 104: ("G", "1.2", .9, "Guards the Crown: two hard blows, little HP"),
    105: ("D", "2.2", .45, "KO by touch and Mind Blast: run or kill it first"), 106: ("O", "1.1", .4, "First boss"),
    107: ("R", "3.1", .15, "Poison Gas over the whole party"), 108: ("R", "3.1", .85, "Thunderbolt; top of the Mirage Tower"),
    109: ("B", "3.1", .1, "Little armor in FFI, so a bruiser"), 110: ("T", "3.2", .4, "Slow, heavy stone"),
    111: ("T", "3.3", .6, "FFI's best-armored machine that weapons can still hurt"), 112: ("T", "3.1", .3, "Plate armor, two blows"),
    113: ("K", "3.2", .6, "Armored, but Flare and Kill are the point"), 114: ("O", "1.2", .97, "Caster boss"),
    115: ("K", "2.2", .5, "-aga spells early: FFI's classic party killer"), 116: ("H", "3.2", .6, "Cures and shields its group"),
    117: ("F", "1.1", .8, "Plain plains animal"), 118: ("E", "3.1", .3, "Fast and evasive; Snort blinds"),
    119: ("Z", "3.2", .95, "Optional, rare encounter in the last corridor"), 120: ("O", "1.3", .98, "Fiend of Earth"),
    121: ("O", "3.3", .5, "Rematch 1 of 4"), 122: ("O", "2.1", .98, "Fiend of Fire"), 123: ("O", "3.3", .6, "Rematch 2 of 4"),
    124: ("O", "2.3", .98, "Fiend of Water"), 125: ("O", "3.3", .7, "Rematch 3 of 4"), 126: ("O", "3.2", .98, "Fiend of Wind"),
    127: ("O", "3.3", .8, "Rematch 4 of 4"), 128: ("O", "3.3", 1., "Final boss"), 129: ("O", "1.3", .55, "Mid-boss on B3"),
}

# FFI boss -> FFV model: an id, or (id, changed stats), and why. The rematches lie between two models (see match.py).
SEAL_GUARDIAN, ATOMOS, EXDEATH = 328, 327, 335
BOSS = {
    106: (281, {}, "Wing Raptor: FFV's first boss"),
    114: (290, {}, "Liquid Flame: FFV's caster boss at the same point. Byblos (30 x 15) would kill mages in one blow"),
    129: (306, {}, "Chimera Brain, the hardest meteorite boss"),
    120: (301, {"hp": 8900, "defense": 18, "magic_defense": 18}, "Archeoaevis, Ronka's boss: HP of its five forms together, middle defenses"),
    122: (310, {}, "Gilgamesh, first fight: plain, steady attacker"),
    51: (318, {}, "Abductor, second fight: a guard, not a fiend; kept low because it is also a random enemy later"),
    124: (325, {"hp": 12888}, "Gilgamesh and Enkidu: HP of both together"),
    126: (SEAL_GUARDIAN, {"hp": 15554}, "Guardians of the Seal, the four-element fight: HP of two of the four"),
    128: (EXDEATH, {}, "Exdeath at the end of World 2, as agreed"),
    52: (115, {}, "Catoblepas: a rare gazing beast with a killing stare"),
    119: (88, {}, "Shield Dragon, the World 2 random encounter far above its area. Gil Turtle (115 x 13) would kill a member per blow"),
}
REMATCH = {121: .2, 123: .4, 125: .6, 127: .8}      # share of the way from Atomos (HP) / the Guardians (rest) to Exdeath

# families that must keep FFI's order in HP and attack x hits
FAMILIES = [(1, 2), (3, 4), (28, 29), (13, 14, 15), (18, 19), (36, 37), (41, 42), (45, 46), (80, 81), (59, 60), (92, 93),
            (84, 85), (102, 103), (74, 75), (23, 22)[::-1], (10, 11), (88, 89), (90, 91), (71, 72), (120, 121), (122, 123), (124, 125),
            (126, 127), (127, 128)]

WEAPON_PROOF = {70: .75, 73: .9}     # FFI's defense 255: defense as a share of the best weapon of that point
