# Full API Reference

HTTP API served by the STS2_MCP mod on `localhost:15526`. No authentication. Local use only.

**Endpoints:**
- `GET  /api/v1/singleplayer` — read current game state
- `POST /api/v1/singleplayer` — perform a game action
- `GET  /api/v1/multiplayer` — read multiplayer game state
- `POST /api/v1/multiplayer` — perform a multiplayer action
- `GET  /api/v1/mapdrawings` — read saved map strokes and live node anchors
- `GET  /api/v1/profile` — read current profile progress
- `GET  /api/v1/compendium` — read Compendium-shaped profile progress
- `GET  /api/v1/wiki` — fuzzy-search, or list, card/relic wiki entries
- `GET  /api/v1/cardpools` — every unlocked card pool in roll order (static per run)
- `GET  /api/v1/profiles` — list profile slots
- `POST /api/v1/profiles` — switch or delete profile slots

The endpoints are mutually exclusive: calling singleplayer during a multiplayer run (or vice versa) returns HTTP 409.

---

## GET — Read Game State

### Query Parameters

| Parameter | Values             | Default   | Description     |
|-----------|--------------------|-----------|-----------------|
| `format`  | `json`, `markdown` | `json`    | Response format |
| `detail`  | `summary`, `full`  | `summary` | Multiplayer only. `full` adds every player's master deck, relics, potions, status, stable IDs, and player RNG to the top-level `players`; unknown values return HTTP 400. |
| `values`  | `powered`, `unpowered` | `powered` | Whether card descriptions and enemy intent labels arrive with the player's standing powers and relics baked into their numbers; unknown values return HTTP 400. |

`detail=full` is opt-in so ordinary multiplayer polling keeps the compact
response and its existing latency. Room-local `map.players`, `event.players`,
and `treasure.players` arrays remain summaries even in a full response; only
the top-level `players` array expands.

### Powered vs unpowered values

The game renders a card's description through its damage/block pipeline, so a
live card's printed numbers already carry the player's standing Strength,
Dexterity, Vigor, Focus and Weak plus every additive relic bonus. Enemy intent
`label` strings are baked the same way, and additionally carry target Vulnerable
and the Back Attack x1.5 multiplier. A consumer that then applies those
modifiers itself double-counts them.

`values=unpowered` renders the numbers at **base + enchantment** instead:

- Each card gains `"text_baked": false`. The key is absent in `powered` mode, so
  an existing consumer sees a byte-identical payload by default.
- Each enemy intent whose label was actually rebuilt gains `"unbaked": true`. If
  the label could not be rebuilt the game's own powered label is kept and the
  marker is **not** emitted, so the flag never over-promises.
- The response echoes `"values"` at the top level.

An enchantment counts as part of the card, exactly as the game treats it, so
enchanted values stay applied in both modes.

Unaffected by this parameter, because none of it comes from the description's
value pipeline:

- `keywords` / `keyword_ids`, including single-turn Retain and Sly grants and
  keywords a relic or upgrade adds or removes (a relic that strips Exhaust still
  strips it).
- The enchantment and affliction text lines, and the replay-count line.
- `cost` / `star_cost`, which stay hook-modified: a relic that makes a card free
  still reports `0`.
- Orb `passive_val` / `evoke_val`, which use the orb model's current Focus and
  relic hooks. Glass also exports its stored `base_passive_val` before those hooks.
- Intent `title` / `description` hover text, which still carries the powered
  damage number in its wording.

`values=unpowered` also makes non-hand piles deterministic. A card's value set is
shared UI state that only the card node writes, so in `powered` mode a draw-pile,
shop or reward card reports whatever the last on-screen render happened to leave
there. The unpowered path sets the values explicitly before rendering.

### Common Top-Level Fields

State responses, including `menu`, carry the game's version and commit when available in `release_info.json`.

```jsonc
{
  "game_version": "v0.113.0",
  "game_commit": "16ac0fe3"
}
```

Every response (except `menu`) includes these top-level fields alongside the state-specific data:

```jsonc
{
  "state_type": "...",      // Screen identifier (see sections below)
  "run": {
    "act": 1,               // Current act (1-indexed)
    "floor": 3,             // Total floors visited
    "ascension": 0,         // Ascension level
    "visited_event_ids": ["WELLSPRING"]  // Events already seen this run;
                            // RoomSet.EnsureNextEventIsValid skips past these
  },
  "act": {                  // The act's pre-rolled room queues (ActModel._rooms)
    "index": 0,             // 0-based act index
    "id": "OVERGROWTH",
    "rooms_total": 15,
    "floors_total": 17,
    "encounters": {
      // Consumed in order: PullNextEncounter is list[visited % count], so these
      // name the exact fight behind every Monster and Elite node on the map.
      "normal": ["NIBBITS_WEAK", "SLIMES_WEAK", "MAWLER_NORMAL"],
      "normal_visited": 1,
      "elite": ["BYRDONIS_ELITE", "PHROG_PARASITE_ELITE"],
      "elite_visited": 0,
      // NOT already skip-adjusted: replay EnsureNextEventIsValid yourself using
      // run.visited_event_ids, since doing it here would mutate run state.
      "events": ["SAPPHIRE_SEED", "WELLSPRING"],
      "events_visited": 0,
      "boss": "THE_KIN_BOSS",
      "second_boss": null, // Present only when the act has a second boss
      "boss_visited": 0
    }
  },
  "profile": {
    // UnknownMapPointOdds.Roll forces the first three "?" rooms on a profile
    // that has never finished a run, consuming no RNG while it does.
    "number_of_runs": 42,
    // True if any party Ironclad has UnlockState.NumberOfRuns == 0.
    // Lasting Candy uses this per-player fact, not the shared party maximum.
    "first_run_ironclad_present": false
  },
  "player": { ... },        // Full player state (see Player Object below)
  // ... state-specific fields
}
```

### Player Object

Always present at the top level (except `menu`). Contains everything about the local player.

```jsonc
{
  "character": "The Ironclad",
  "turn_phase": "Play",   // None, Start, AutoPrePlay, Play, AutoPostPlay, End (per player).
  "block_gains_this_turn": [], // Owner Move Block history: CardPlay identity per entry, null for no CardPlay.
  "effect_depth": 0,       // Active card/potion bodies, including suspended and nested executions.
                            // Read is_resolving for the surrounding animation/settlement window as well.
  "hp": 72,
  "max_hp": 80,
  "block": 0,
  "gold": 99,

  // --- Combat-only fields (present only when CombatManager.IsInProgress) ---
  "energy": 3,
  "max_energy": 3,
  "turn_number": 4,         // This player's turn count, extra turns included (battle.round only counts normal side switches).
                            //   Use it as the "a new player turn began" edge: is_play_phase alone is unreliable, since with
                            //   Instant Mode the enemy phase can start and finish between two polls.
  "stars": 2,               // Regent only; omitted if 0 and character doesn't always show stars
  "hand": [ /* Card Objects */ ],
  "draw_pile_count": 15,
  "discard_pile_count": 3,
  "exhaust_pile_count": 1,
  "play_pile_count": 0,
  "attacks_played_this_turn": 2,   // Attack cards this player finished playing this turn (Finisher-style counters)
  "stars_gained_this_turn": 2,     // Stars GAINED this turn (Radiate). The positive StarsModifiedEntry sum - neither the
                                   //   current "stars" total nor the Stars spent, since a turn can gain and spend the same Star.
                                   //   Added in 0.5.4; omitted by older builds, which clients should read as 0.
  "unblocked_hits_taken_this_combat": 3,  // Times this player took unblocked damage THIS COMBAT (Tear Asunder). A count of
                                   //   events, not HP lost; a fully blocked hit does not count. Added in 0.5.4.
  "damage_not_fully_blocked_this_owner_turn": true,  // Whether this player received damage that was NOT fully blocked
                                   //   during their current owner turn, enemy side included (Emotion Chip's
                                   //   HappenedLastPlayerTurn query at the next turn start). Unlike lost_hp_this_turn it is
                                   //   true when Buffer, Tungsten Rod or Osty prevented the HP loss, and for unblockable
                                   //   damage. Also on teammate entries in "players". Omitted when the history is unavailable.
  "exhausted_this_turn": true,     // true if any of this player's cards exhausted this turn (Forgotten Ritual)
  "hand_will_flush": true,         // whether the end-of-turn flush will run at all. A hook can suppress it, in which
                                   //   case the WHOLE hand is kept and no card left in it is headed for the discard pile.
  "draw_pile": [ /* Pile Card Objects, in true order (index 0 = next draw; valid until the next shuffle event) */ ],
  "discard_pile": [ /* Pile Card Objects */ ],
  "exhaust_pile": [ /* Pile Card Objects */ ],
  "play_pile": [ /* Pile Card Objects, in Play-pile order: executing cards and reserved autoplays */ ],
  "orbs": [ /* Orb Objects */ ],   // Defect only; omitted if orb capacity is 0
  "orb_slots": 3,
  "orb_empty_slots": 1,
  "pets": [                        // Necrobinder only; omitted if no pets
    {
      "id": "OSTY",
      "name": "Otsy",
      "alive": true,
      "hp": 12,
      "max_hp": 12,
      "block": 0,
      "status": [ /* Power Objects */ ]
    }
  ],

  // --- Always present ---
  "status": [ /* Power Objects */ ],
  "relics": [
    {
      "id": "BURNING_BLOOD",
      "name": "Burning Blood",
      "description": "At the end of combat, heal 6 HP.",
      "counter": null,       // Number if relic shows a counter, null otherwise
      "keywords": [ /* Keyword Objects */ ]
    }
  ],
  "potions": [
    {
      "id": "SWIFT_POTION",
      "name": "Swift Potion",
      "description": "Draw 3 cards.",
      "slot": 0,             // Potion slot index (use this for use_potion action)
      "can_use_in_combat": true,
      "target_type": "None", // None, Self, AnyEnemy, AnyAlly, AnyPlayer, etc.
      "keywords": [ /* Keyword Objects */ ]
    }
  ],
  "max_potion_slots": 3      // Belt capacity. Default 3, grows with belt-expanding relics (e.g. Potion Belt: +2). Use to detect a full belt: len(potions) >= max_potion_slots.
}
```

Pael's Tooth exposes `relics[].runtime.return_cards` in saved-list order. Each
entry is a full card record rendered after its pending upgrade, with
`stored_upgrade_level` preserving the original saved upgrade level. The list
replaces the opaque `_serializableCards` field; reading it does not add cards,
run global upgrade hooks, or consume RNG. `values=unpowered` applies to these
records too. A hidden counter and an empty list mean there are no cards left.

### Card Object (in hand)

```jsonc
{
  "index": 0,
  "id": "STRIKE_R",
  "name": "Strike",
  "type": "Attack",          // Attack, Skill, Power, Status, Curse
  "cost": "1",               // Energy cost as string ("X" for X-cost)
  "star_cost": null,         // Regent star cost as string, null if N/A
  "description": "Deal 6 damage.",
  "target_type": "AnyEnemy", // None, Self, AnyEnemy, AllEnemies, etc.
  "can_play": true,
  "unplayable_reason": null, // e.g. "NotEnoughEnergy", "Unplayable", null if playable
  "is_upgraded": false,
  "keywords": [ /* Keyword Objects */ ],   // localized hover tips — DISPLAY TEXT, don't match on it
  "keyword_ids": ["Exhaust"],              // machine-readable CardKeyword names; use these
  "combat_card_id": 12,      // stable physical identity for the fight; tells two copies of Strike apart
  "has_retain_keyword": false,      // exact Keywords.Contains(Retain); survives turn cleanup
  "has_single_turn_retain": false,  // private single-turn grant; cleared after the hand flush
  "should_retain_this_turn": false, // OR of those two fields, for the current flush
  "has_sly_keyword": false,        // exact permanent/combat keyword membership
  "has_single_turn_sly": false,    // Hand Trick grant; cleared after the hand flush
  "is_sly_this_turn": false,       // OR of the two Sly sources
  "exhaust_on_next_play": false    // one-shot flag, separate from the Exhaust keyword
}
```

### Pile Card Object (draw/discard/exhaust piles)

```jsonc
{
  "id": "STRIKE_R",
  "name": "Strike",
  "type": "Attack",          // Attack, Skill, Power, Status, Curse
  "cost": "1",               // Energy cost as string ("X" for X-cost)
  "star_cost": null,         // Regent star cost as string, null if N/A
  "description": "Deal 6 damage.",
  "rarity": "Common",
  "is_upgraded": false,
  "target_type": "AnyEnemy", // None, Self, AnyEnemy, AllEnemies, etc.
  "keywords": [ /* Keyword Objects */ ],   // localized hover tips — DISPLAY TEXT, don't match on it
  "keyword_ids": ["Exhaust"],              // machine-readable CardKeyword names; use these
  "combat_card_id": 12,      // stable physical identity for the fight
  "has_retain_keyword": false,
  "has_single_turn_retain": false,
  "should_retain_this_turn": false,
  "has_sly_keyword": false,
  "has_single_turn_sly": false,
  "is_sly_this_turn": false,
  "exhaust_on_next_play": false // common card fields, present in every pile
}
```

### Orb Object

`passive_val` and `evoke_val` include current Focus and relic modifiers. Glass
also includes `base_passive_val`, its stored passive amount before Focus. This
field preserves the value hidden when negative Focus clamps the preview to zero.

```jsonc
{
  "id": "LIGHTNING",
  "name": "Lightning",
  "description": "Passive: Deal 3 damage to a random enemy. Evoke: Deal 8 damage.",
  "passive_val": 3,
  "evoke_val": 8,
  "keywords": [ /* Keyword Objects */ ]
}
```

### Power Object (status effects)

Used for both player `status` and enemy `status`.

```jsonc
{
  "id": "STRENGTH",
  "name": "Strength",
  "amount": 3,
  "type": "Buff",            // "Buff" or "Debuff"
  "description": "Increases attack damage by 3.",
  "keywords": [ /* Keyword Objects */ ]
}
```

### Keyword Object

```jsonc
{
  "name": "Vulnerable",
  "description": "Takes 50% more damage from attacks."
}
```

---

## State Types

### `menu`

No run in progress.

```jsonc
{
  "state_type": "menu",
  "message": "No run in progress. Player is in the main menu.",
  "menu_screen": "main",
  "options": ["continue", "singleplayer", "multiplayer", "compendium", "timeline", "settings", "quit"]
}
```

Use `menu_select` with one of the advertised options. Options are accepted case-insensitively.
If a visible option is intentionally withheld from automation, the state may also include `blocked_options` with a reason. For example, Timeline can be blocked while obtained epochs still need manual reveal because opening that game state through automation can trigger invalid unlock-state errors.

Menu sub-screens expose their own options:

- `singleplayer`: `standard`, `daily`, `custom`, `back`
- `multiplayer`: `host`, `join`, `load`, `abandon`, `back`
- `multiplayer_host`: `standard`, `daily`, `custom`, `back`
- `multiplayer_join`: `refresh`, `back`, `join_<index>`, `join_<player_id>`
- `multiplayer_load_lobby`: `confirm` / `embark`, `unready`, `back`
- `profile_select`: `profile_1`, `profile_2`, `profile_3`, `back`
- `character_select`: character IDs/names, `back`, `confirm` / `embark`, `unready` (MP, after readying)
- `custom_run`: character IDs/names, `back`, `confirm` / `embark` (accepts `seed`), `unready` (MP, after readying)
- `tutorial_prompt`: `no`, `yes`
- `popup`: advertised popup button labels, normalized to lowercase words such as `ignore` or `back`
- `timeline`: `advance`, `back`

The `multiplayer` submenu is gated on whether a multiplayer save exists: with no save, `host` is shown and `load` / `abandon` are hidden; with a save, those are shown and `host` is hidden. `abandon` opens a vertical popup — the next state turn surfaces the popup's `confirm` / `cancel` options, not a transition.

#### `multiplayer_join` — Friend list / FastMP

```jsonc
{
  "state_type": "menu",
  "menu_screen": "multiplayer_join",
  "message": "Pick a friend to join, or 'refresh' to update the list.",
  "fast_mp": false,             // true when --fastmp / Steam not initialized; auto-joins 127.0.0.1:33771
  "loading": false,             // true while refreshing or while a join handshake is in flight
  "no_friends": false,          // true when refresh returned an empty list
  "friends": [
    { "index": 0, "name": "Bob", "player_id": "76561198000000000", "enabled": true }
  ],
  "options": [
    { "name": "join_0",  "enabled": true },
    { "name": "refresh", "enabled": true },
    { "name": "back",    "enabled": true }
  ]
}
```

`menu_select` accepts either `join_<index>` (e.g. `join_0`) or `join_<player_id>` (e.g. `join_76561198000000000`) — both click the same button. With `fast_mp: true`, the screen auto-joins localhost on open; you typically won't need to issue a join action in that mode.

#### `multiplayer_load_lobby` — Resume saved MP run

Reached via the `multiplayer` submenu's `load` option (host) or by joining a host that already loaded a save (client). Mirrors the standard MP character-select ready/unready flow but on a fixed (saved) party.

```jsonc
{
  "state_type": "menu",
  "menu_screen": "multiplayer_load_lobby",
  "message": "Multiplayer load lobby. Confirm to ready up; ...",
  "lobby": {
    "type": "host",                // or "client"
    "game_mode": "standard",       // or "daily" / "custom"
    "ascension": 0,
    "act": 2,
    "floor": 13,
    "character_id": "REGENT",      // local player's saved character
    "current_hp": 64,
    "max_hp": 80,
    "gold": 240,
    "expected_player_count": 3,
    "connected_player_count": 2,
    "players": [
      {
        "id": "76561198000000000",
        "is_local": true,
        "character_id": "REGENT",
        "is_connected": true,
        "is_ready": false,
        "platform_name": "Alice"
      }
    ]
  },
  "options": [
    { "name": "confirm", "enabled": true },
    { "name": "embark",  "enabled": true },   // alias of confirm
    { "name": "back",    "enabled": true },
    { "name": "unready", "enabled": false }   // becomes enabled after confirm/embark
  ]
}
```

#### Setting ascension

On `character_select` and `custom_run`, select the character first, then post
`{"action":"set_ascension","level":5}` before embarking. Singleplayer and host
lobbies report `ascension` and `max_ascension`. For singleplayer Random,
`random_max_ascension` is the highest level every possible character can play.
The game clamps higher selections after rolling the character.

#### `custom_run` — Custom run setup (seeded runs)

Reached from the `singleplayer` (or `multiplayer_host`) submenu via `custom`. This is
a different screen from `character_select`: it owns the seed field, the ascension
panel and the modifier tickboxes, and it carries its own character buttons.

It is the **only** way to start a run on a chosen seed. Standard singleplayer
character select has no lobby behind it, so a seeded `embark` there is rejected.

```jsonc
{
  "state_type": "menu",
  "menu_screen": "custom_run",
  "message": "Custom run setup. Select a character, then 'embark' (pass 'seed' to fix the run).",
  "characters": [ /* same shape as character_select */ ],
  "selected_character": "IRONCLAD",  // the screen auto-selects the first button on open
  "selection_busy": false,
  "seed": "0",                       // the lobby's seed (what the run will actually use)
  "seed_input": "0",                 // the on-screen text field
  "ascension": 0,
  "max_ascension": 0,
  "modifiers": [],                   // ticked custom modifiers, empty for a clean run
  "lobby": { /* present only in MP host/client */ },
  "options": [
    { "name": "IRONCLAD", "enabled": true },
    { "name": "confirm",  "enabled": true },
    { "name": "embark",   "enabled": true },   // alias of confirm
    { "name": "back",     "enabled": true },
    { "name": "unready",  "enabled": false }   // MP only; enabled after confirm/embark
  ]
}
```

`menu_select` with `confirm`/`embark` and a `seed` applies the seed to the lobby
before clicking, so the run starts on it. The seed is canonicalized by the game
(upper-cased, `O` -> `0`, `I` -> `1`).

#### `character_select` — extended for MP

The same screen drives SP, MP host, and MP client. In MP, an additional `lobby` block appears, and the `unready` option becomes available after the local player has hit `confirm`/`embark`:

```jsonc
{
  "state_type": "menu",
  "menu_screen": "character_select",
  "message": "Select a character.",
  "characters": [ /* same shape as SP */ ],
  "lobby": {                       // present only in MP
    "type": "host",                // "host" | "client" | "singleplayer"
    "game_mode": "standard",       // "standard" | "daily" | "custom"
    "max_players": 4,              // private on beta v0.111+, still read; absent only if renamed
    "ascension": 0,
    "max_ascension": 5,            // min across all lobby members' MaxMultiplayerAscension
    "all_ready": false,
    "is_about_to_begin": false,    // mirrors StartRunLobby.IsAboutToBeginGame()
    "is_local_ready": false,
    "local_player_id": "76561198000000000",
    "player_count": 2,
    "seed": "...",                 // optional, present only for daily/custom
    "players": [
      {
        "id": "76561198000000000",
        "slot_id": 0,
        "is_local": true,
        "is_host": true,           // only positively true for self when hosting; otherwise false
        "character": "The Regent",
        "character_id": "REGENT",
        "is_ready": false,
        "platform_name": "Alice"
      }
    ]
  },
  "options": [
    { "name": "REGENT",  "enabled": true },
    { "name": "IRONCLAD","enabled": true },
    /* ... other characters and lockable RANDOM ... */
    { "name": "confirm", "enabled": true },
    { "name": "embark",  "enabled": true },
    { "name": "back",    "enabled": true },
    { "name": "unready", "enabled": false }
  ]
}
```

In SP the `lobby` field is omitted, and `unready` does not appear (the unready button is only enabled after MP ready).

### `unknown`

Run state or room type not recognized.

```jsonc
{
  "state_type": "unknown",
  "room_type": "SomeUnknownRoom"  // May be present
}
```

### `monster` / `elite` / `boss` — Combat

A combat room reports its room type as `state_type` for its whole lifetime, so
the payload says which phase it is in. `battle` is only present once the fight
has actually started:

| Payload | Meaning | What to do |
|---------|---------|------------|
| `battle` present | Combat is live | Act normally (respect `is_play_phase`) |
| `combat_starting: true`, no `battle` | The room is entered but the fight has not started (asset load, deck shuffle, spawn-ins, combat-start banner). Covers combats reached from the map *and* from an event's "Fight" option | Poll again; do not send actions. Lasts about a second |
| `message: "Combat ended. Waiting for rewards..."`, no `battle` | The fight is over and rewards are on the way | Poll again until the rewards overlay or the map appears |

```jsonc
{
  "state_type": "monster",  // or "elite", "boss"
  "battle": {
    "round": 1,
    "turn": "player",       // "player" or "enemy"
    "is_play_phase": true,
    "enemies": [
      {
        "entity_id": "JAW_WORM_0",    // Synthesized ID for targeting
        "combat_id": 42,               // Internal combat ID
        "name": "Jaw Worm",
        "hp": 44,
        "max_hp": 44,
        "block": 0,
        "status": [ /* Power Objects */ ],
        "intents": [
          {
            "type": "Attack",          // Attack, Defend, Buff, Debuff, Sleep, etc.
            "label": "11",             // Damage number or short label
            "damage": 11,              // Attack/DeathBlow only: exact per-hit damage
            "hits": 1,                 //   (from the intent's DamageCalc/Repeats)
            "card_count": 2,           // StatusCard only: cards shuffled in
            "title": "Attack",         // Hover tip title
            "description": "Deals 11 damage."  // Hover tip description
          }
        ],
        "move_id": "SEA_KICK",         // Stable id of the current move state
        // What the current move ACTUALLY does, statically read from the move
        // lambda's IL (PowerCmd.Apply<XxxPower> / CreatureCmd.GainBlock /
        // CardPileCmd.AddToCombatAndPreview<Card> callsites). "target" is
        // "self" (the monster) or "player". "amount" may be null when the
        // value couldn't be resolved. Omitted when the move has no such
        // effects or the scan failed.
        "move_effects": {
          "applies": [ { "power": "StrengthPower", "target": "self", "amount": 2 } ],
          "block": 5,                  // block the move grants its owner
          "heal": 4,                   // HP the move restores
          "status_card": "Slimed"      // card class shuffled into player piles
        },                             //   (count = the StatusCard intent's card_count)
        // Numeric design stats declared on the concrete monster class.
        // Names are "<MoveIdCamelCase><Effect>" (BUBBLE -> BubbleBlock,
        // BubbleStr), so a Buff/Defend/Heal move's real amounts are joinable
        // from its move_id when move_effects is absent.
        "model_stats": { "SeaKickDamage": 8, "BubbleBlock": 9, "BubbleStr": 3 },
        // Complete monster intent state machine. Move nodes include the same
        // intent/effect shapes as the current move. Random branches retain the
        // game's weight, repeat, max-repeat, and cooldown rules. Conditional
        // branches are ordered; condition is a re-evaluable expression over
        // simulated HP, powers, living allies, monster deaths, and move
        // history. enabled preserves the live closure result for diagnostics.
        // Unknown modded closures use {op:"snapshot"} and set the top-level
        // snapshot flag. rng_seed/rng_counter (stable) or
        // rng_state/rng_counter (beta) identify the shared MonsterAi
        // xoshiro256** stream used by all enemies in slot order. A beta state
        // is already at the reported counter and must not be advanced again.
        // Omitted when reflection fails or no machine exists.
        "intent_machine": {
          "initial_state": "BUBBLE",
          "current_state": "SEA_KICK",
          "state_log": ["BUBBLE", "SEA_KICK"],
          "rng_seed": 12345,
          "rng_counter": 7,
          "conditional_values_are_snapshots": true,
          "random_weights_are_snapshots": false,
          "states": [
            { "id": "SEA_KICK", "kind": "move", "follow_up": "CHOICE",
              "intents": [ { "type": "Attack", "label": "8" } ] },
            { "id": "CHOICE", "kind": "random", "branches": [
              { "state": "BUBBLE", "weight": 1.0, "repeat": "CannotRepeat",
                "max_repeats": 0, "cooldown": 0 }
            ] },
            { "id": "PHASE", "kind": "conditional", "branches": [
              { "state": "BUBBLE", "enabled": true,
                "condition": { "op": "owner_hp_fraction", "cmp": "ge",
                  "numerator": 1, "denominator": 2 } },
              { "state": "SPINNING_KICK", "enabled": false,
                "condition": { "op": "owner_hp_fraction", "cmp": "lt",
                  "numerator": 1, "denominator": 2 } }
            ] }
          ]
        }
      }
    ],
    // Run RNG stream coordinates (singleplayer and multiplayer battle states).
    // Each stream is an independent xoshiro256** generator seeded once per run
    // (seed = run seed + hash(snake_case(stream name))); counter = values
    // consumed so far. Reconstructing the stream at counter and rolling it
    // forward predicts future random results exactly: "shuffle" drives
    // reshuffle order (StableShuffle: sort by (card id, upgrade level) then
    // Fisher-Yates downward, count-1 rolls) plus random-position inserts and
    // Beat Down/Catastrophe/Uproar-style pile picks; "combat_targets" drives
    // random-target attacks and orb targeting (one NextInt(0, n) roll per
    // pick over hittable enemies in slot order). In MP the host-synced
    // RunRngSet is shared by all players in lockstep. Streams are read via
    // reflection; a renamed stream is omitted. Absent if reflection fails.
    // Identical to `run.rng` — see the "Run RNG" section below for the full
    // stream list, the run seed and the odds accumulators.
    "rng_streams": { "...": "same block as run.rng" }
  },
  "run": { ... },   // Carries "rng" on every screen, in and out of combat
  "player": { ... } // Includes hand, energy, piles, orbs during combat, plus
                    // that player's own "rng" (rewards/shops/transformations)
}
```

### Run RNG — `run.rng` / `battle.rng_streams` / `player.rng` / enemy `rng`

Every deterministic generator the game holds is exported. Each is an independent
xoshiro256** stream with `counter` = values consumed so far. Stable builds expose
the constructor `seed`; reconstruct it and advance by `counter`. Beta v0.110+
instead exposes the four-word current `state`, which is already advanced to the
reported counter and must be used directly. Nothing here ever advances a live
stream.

Streams are read via reflection: a renamed stream is omitted rather than
crashing, and a stream added by a game update is picked up automatically (under
its snake-cased type name if it has no property accessor).

**`run.rng`** — the run-wide `RunRngSet`, present on every screen (not just in
combat, since map layout, `?`-node contents and the encounter order are all
rolled outside a battle). `battle.rng_streams` carries the same block during
combat, for backwards compatibility.

```jsonc
"rng": {
  "run_seed": 3054346721,       // uint hash of the seed string; the map LAYOUT is
                                // a fresh `new Rng(run_seed, "act_N_map")`, so it
                                // is reconstructible from this alone
  "run_string_seed": "ABC123",  // the seed as typed/displayed

  "up_front":                { "seed": 771209812, "counter": 12 },  // monster/elite order, event pool, relic offers
  "shuffle":                 { "seed": 3054346721, "counter": 42 }, // reshuffles (StableShuffle: sort by (card id,
                                                                    // upgrade level) then Fisher-Yates downward,
                                                                    // count-1 rolls), random-position inserts,
                                                                    // Beat Down/Catastrophe/Uproar pile picks
  "unknown_map_point":       { "seed": 118273645, "counter": 4 },   // the room type a "?" node rolls into
  "combat_card_generation":  { "seed": 77120981,  "counter": 0 },
  "combat_potion_generation":{ "seed": 5523187,   "counter": 0 },
  "combat_card_selection":   { "seed": 445910227, "counter": 1 },   // True Grit-style random card picks
  "combat_energy_costs":     { "seed": 8912345,   "counter": 0 },   // Confusion / Snecko Eye
  "combat_targets":          { "seed": 1938475601,"counter": 3 },   // random-target attacks and orb targeting
                                                                    // (one NextInt(0, n) per pick, hittable
                                                                    // enemies in slot order)
  "monster_ai":              { "seed": 12345,     "counter": 7 },
  "niche":                   { "seed": 992134,    "counter": 9 },   // CursedRun, and SPAWNED MONSTER HP:
                                                                    // CombatState.CreateCreature calls
                                                                    // Creature.SetUniqueMonsterHpValue(niche),
                                                                    // so mid-combat summons (Infested wrigglers,
                                                                    // Surprise gremlins) are predictable
  "combat_orb_generation":   { "seed": 190283345, "counter": 0 },   // Chaos
  "treasure_room_relics":    { "seed": 44120983,  "counter": 0 },   // MP tie-break on duplicate relic picks

  // Stateful odds the rolls are compared against. A counter alone cannot
  // predict a "?" node without the running odds value.
  "odds": {
    "unknown_map_point": {
      "current_value": 0.0,
      "monster_odds": 0.1, "elite_odds": -1.0,   // negative = never rolled
      "treasure_odds": 0.02, "shop_odds": 0.03
    }
  }
}
```

The stream entries above (and in `player.rng` below) are written
`{ "seed": …, "counter": … }` for brevity. Since game v0.110 the seed is
unrecoverable, so the mod sends each stream's live generator state instead.
All four values are unsigned 64-bit integers:

```jsonc
"shuffle": {
  "state": [13720838825685603483, 2398916695208396998,
            17770384849984869256, 891717726879801395],
  "counter": 42
}
```

**`player.rng`** (and `players[i].rng` in multiplayer) — the per-player
`PlayerRngSet`, seeded from the run seed plus the player's **slot** index.

```jsonc
"rng": {
  "seed": 3054346799,
  "slot_index": 0,              // also needed to rebuild ad-hoc content RNGs,
                                // which seed from run seed + slot + content id
  "rewards":         { "seed": 1122334, "counter": 6 },  // card + potion rewards, and
                                                         // whether a potion drops at all
  "shops":           { "seed": 5566778, "counter": 2 },
  "transformations": { "seed": 9900112, "counter": 0 },
  "odds": {
    "card_rarity":   { "current_value": 0.0 },
    "potion_reward": { "current_value": 0.4 }
  }
}
```

**Enemy `rng`** — each enemy in `battle.enemies[]` carries its own monster-local
stream, assigned in `CombatState.CreateCreature` from the run seed and the
current map coordinate. Omitted for canonical (non-mutable) models, whose getter
returns the non-deterministic `Rng.Chaotic`.

```jsonc
"rng": { "seed": 3054346722, "counter": 3 } // stable
// beta: { "state": [s0, s1, s2, s3], "counter": 3 }
```

### `hand_select` — In-Combat Card Selection

Appears when a card effect prompts "Select a card to exhaust/discard/upgrade". **Not** an overlay — happens within the combat hand.

```jsonc
{
  "state_type": "hand_select",
  "hand_select": {
    "mode": "simple_select",     // "simple_select" or "upgrade_select"
    "prompt": "Select a card to Exhaust.",
    "cards": [
      {
        "index": 0,
        "id": "STRIKE_R",
        "name": "Strike",
        "type": "Attack",
        "cost": "1",
        "star_cost": null,       // Regent star cost as string, null if N/A
        "description": "Deal 6 damage.",
        "is_upgraded": false,
        "keywords": [ /* Keyword Objects */ ]
      }
    ],
    "selected_cards": [          // Only present if cards have been selected
      { "index": 0, "hand_index": 2, "id": "DEFEND", "name": "Defend", "is_upgraded": false /* full Card State */ }
    ],
    "can_confirm": false
  },
  "battle": { ... },  // Full battle state included for context
  "run": { ... },
  "player": { ... }
}
```

### `rewards` — Rewards Screen

Appears after combat ends or when triggered by events (e.g. TheFutureOfPotions, Draft).

```jsonc
{
  "state_type": "rewards",
  "rewards": {
    "items": [
      {
        "index": 0,
        "type": "gold",              // gold, potion, relic, card, special_card, card_removal
        "description": "Obtain 25 gold.",
        "gold_amount": 25            // Only for gold rewards
      },
      {
        "index": 1,
        "type": "potion",
        "description": "Obtain a potion.",
        "potion_id": "SWIFT_POTION", // Only for potion rewards
        "potion_name": "Swift Potion"
      },
      {
        "index": 2,
        "type": "card",
        "description": "Add a card to your deck."
        // Card rewards open the card_reward screen when claimed
      }
    ],
    "can_proceed": true
  },
  "run": { ... },
  "player": { ... }
}
```

### `card_reward` — Card Reward Selection

Pick one card to add to your deck. Appears after claiming a card reward, or directly during events (e.g. Draft modifier at Neow).

```jsonc
{
  "state_type": "card_reward",
  "card_reward": {
    "cards": [
      {
        "index": 0,
        "id": "UPPERCUT",
        "name": "Uppercut",
        "type": "Attack",
        "cost": "2",
        "star_cost": null,
        "description": "Deal 13 damage. Apply 1 Weak. Apply 1 Vulnerable.",
        "rarity": "Uncommon",
        "is_upgraded": false,
        "keywords": [ /* Keyword Objects */ ]
      }
    ],
    "can_skip": true
  },
  "run": { ... },
  "player": { ... }
}
```

### `map` — Map Navigation

```jsonc
{
  "state_type": "map",
  "map": {
    "current_position": {
      "col": 3, "row": 2, "type": "Monster"
    },
    "visited": [
      { "col": 3, "row": 0, "type": "Start" },
      { "col": 3, "row": 1, "type": "Monster" },
      { "col": 3, "row": 2, "type": "Monster" }
    ],
    // Current act only. `visited` above carries the map-point TYPE; this is the
    // only place a "?" reports the room it actually became, and which encounter
    // or event was served there. Also the input to
    // RunManager.BuildRoomTypeBlacklist (no Shop straight after a Shop).
    "point_history": [
      {
        "map_point_type": "Unknown",
        "rooms": [
          { "room_type": "Monster", "model_id": "MAWLER_NORMAL",
            "monster_ids": ["MAWLER"] }
        ]
      }
    ],
    "next_options": [
      {
        "index": 0,
        "col": 2, "row": 3,
        "type": "RestSite",
        "leads_to": [            // 1-level lookahead (children)
          { "col": 1, "row": 4, "type": "Elite" },
          { "col": 3, "row": 4, "type": "Shop" }
        ]
      }
    ],
    "travel_enabled": true,      // false while the current room is unfinished
    "travel_in_flight": false,   // true between picking a node and the room loading
    "transition_in_flight": false, // true while an act change is still resolving behind this map
    "screen_open": false,          // NMapScreen.IsOpen — the map was deliberately opened
    "screen_visible": true,        // the map node is on screen, which includes Close()'s animate-out
    "drawing_coordinate_space": {
      "name": "map_normalized",
      "x_min": -3, "x_max": 3,
      "y_min": -2, "y_max": 2
    },
    "nodes": [                   // Full map DAG
      {
        "col": 3, "row": 0,
        "type": "Start",
        // Live visual anchor after the map's per-run random jitter. Accepted
        // directly as an x/y point by map_draw.
        "draw_position": { "x": -0.08, "y": 0.83 },
        "children": [ [2, 1], [3, 1], [4, 1] ]  // [col, row] pairs
      }
    ],
    "boss": {
      "col": 3,
      "row": 15,
      "id": "ENCOUNTER.VANTOM_BOSS",
      "name": "Vantom"
    },
    "bosses": [
      { "col": 3, "row": 15, "id": "ENCOUNTER.VANTOM_BOSS", "name": "Vantom" }
    ]
  },
  "run": { ... },
  "player": { ... }
}
```

Existing drawing strokes are intentionally not included in game state. Read
them from the dedicated `GET /api/v1/mapdrawings` endpoint.

### `event` — Event / Ancient Encounter

```jsonc
{
  "state_type": "event",
  "event": {
    "event_id": "NEOW",
    "event_name": "Neow",
    "is_ancient": true,
    "in_dialogue": false,        // true = click to advance dialogue first
    "body": "Event description text...",
    // A room transition is resolving (entering this room, or an option body
    // still running). choose_event_option refuses every option while it is
    // true, and every option reports is_enabled: false to match — wait, don't
    // retry. Notably non-zero with Instant Mode, which draws the interactive
    // event well before the game's own room fade finishes.
    "transition_in_flight": false,
    "options": [
      {
        "index": 0,
        // EventOption.TextKey: a stable, language-independent option id. Match
        // on this rather than on the localized title/description, which change
        // with rewording and translation.
        "option_key": "NEOW.pages.INITIAL.options.DRAFT",
        "title": "Draft",
        "description": "Choose 10 card rewards to replace your starting deck.",
        "is_locked": false,
        "is_proceed": false,
        "was_chosen": false,
        "is_enabled": true,                  // false while a choice is executing or a transition is resolving
        "relic_id": "RELIC_ID",             // Only if option has a relic
        "relic_name": "Relic Name",         // Only if option has a relic
        "relic_description": "Relic desc.",  // Only if option has a relic
        // Configured gameplay input, using the same shape as held relics.
        "relic": {"id":"RELIC_ID", "counter":null,
                  "is_used_up":false, "is_wax":false, "is_melted":false,
                  "runtime":{ /* Relic-specific saved fields */ }},
        "keywords": [ /* Keyword Objects */ ]
      }
    ]
  },
  "run": { ... },
  "player": { ... }
}
```

For Dusty Tome, `option.relic.runtime.ancient_card_id` contains its already
selected stable card ID, such as `CORRUPTION`. Creating the offer spends the
Rewards draw even when another relic is chosen; taking Tome performs no new draw.

### `rest_site` — Rest Site

```jsonc
{
  "state_type": "rest_site",
  "rest_site": {
    "room_open": true,          // false while the room UI is still loading
    "options": [
      {
        "index": 0,
        "id": "rest",
        "name": "Rest",
        "description": "Heal 30% of max HP.",
        "is_enabled": true
      }
    ],
    "can_proceed": false
  },
  "run": { ... },
  "player": { ... }
}
```

### `shop` — Shop

State queries do not open the inventory. Use `shop_open` when ready to buy;
this permits out-of-combat actions such as throwing Foul Potion first.

Card entries include `is_upgraded`, `enchantment`, and `enchantment_state` from
the offered card. These use the same fields as deck and reward cards, including
relic effects applied when the inventory is created or updated after a purchase.

```jsonc
{
  "state_type": "shop",
  "shop": {
    "inventory_open": false,
    "items": [
      // Card entry
      {
        "index": 0,
        "category": "card",
        "price": 75,               // Gold price in the shop
        "is_stocked": true,
        "can_afford": true,
        "on_sale": false,
        "card_id": "OFFERING",
        "card_name": "Offering",
        "card_type": "Skill",
        "card_cost": "1",          // Energy cost as string ("X" for X-cost)
        "card_star_cost": null,    // Regent star cost as string, null if N/A
        "card_rarity": "Rare",
        "card_description": "Lose 6 HP. Gain 2 Energy. Draw 3 cards.",
        "is_upgraded": false,
        "enchantment": null,
        "enchantment_state": null,
        "keywords": [ /* Keyword Objects */ ]
      },
      // Relic entry
      {
        "index": 5,
        "category": "relic",
        "price": 150,
        "is_stocked": true,
        "can_afford": false,
        "relic_id": "VAJRA",
        "relic_name": "Vajra",
        "relic_description": "At the start of each combat, gain 1 Strength.",
        "keywords": [ /* Keyword Objects */ ]
      },
      // Potion entry
      {
        "index": 8,
        "category": "potion",
        "price": 50,
        "is_stocked": true,
        "can_afford": true,
        "potion_id": "FIRE_POTION",
        "potion_name": "Fire Potion",
        "potion_description": "Deal 20 damage to target enemy.",
        "keywords": [ /* Keyword Objects */ ]
      },
      // Card removal entry
      {
        "index": 10,
        "category": "card_removal",
        "price": 75,
        "is_stocked": true,
        "can_afford": true
      }
    ],
    "can_proceed": true,
    "error": "..."             // Only present if inventory isn't ready; retry in a moment
  },
  "run": { ... },
  "player": { ... }
}
```

### `fake_merchant` — Fake Merchant Event

A relic-only shop disguised as an event. Uses `shop_open`, `shop_purchase`, and
`proceed` actions (same as a regular shop). If the player triggers a fight, the
merchant disappears.

```jsonc
{
  "state_type": "fake_merchant",
  "fake_merchant": {
    "event_id": "FAKE_MERCHANT",
    "event_name": "Fake Merchant",
    "started_fight": false,         // true after triggering the foul potion fight
    "shop": {
      "inventory_open": false,
      "items": [
        {
          "index": 0,
          "category": "relic",
          "cost": 150,
          "is_stocked": true,
          "can_afford": true,
          "relic_id": "VAJRA",
          "relic_name": "Vajra",
          "relic_description": "At the start of each combat, gain 1 Strength.",
          "keywords": [ /* Keyword Objects */ ]
        }
      ],
      "can_proceed": true
    },
    // After fight:
    // "started_fight": true,
    // "shop": { "items": [], "can_proceed": true },
    // "message": "The fake merchant has been defeated. Proceed to map."
  },
  "run": { ... },
  "player": { ... }
}
```

**Note:** The fake merchant only sells relics — no cards, potions, or card removal. Its shop actions work the same as for a regular shop.

### `treasure` — Treasure Room

Chest is auto-opened on first state query.

```jsonc
{
  "state_type": "treasure",
  "treasure": {
    "message": "Opening chest...",  // Transitional state; query again
    // OR, once opened:
    "relics": [
      {
        "index": 0,
        "id": "LANTERN",
        "name": "Lantern",
        "description": "Gain 1 Energy on the first turn of each combat.",
        "rarity": "Uncommon",
        "keywords": [ /* Keyword Objects */ ]
      }
    ],
    "can_proceed": true
  },
  "run": { ... },
  "player": { ... }
}
```

### `card_select` — Card Selection Overlay

Covers deck transforms, upgrades, removals, and choose-a-card effects. Appears on top of any room. During combat the
top-level payload also contains the full `battle` snapshot, so a client can evaluate the selection in its combat
context rather than applying a deck-only heuristic.

```jsonc
{
  "state_type": "card_select",
  "card_select": {
    "screen_type": "transform",  // transform, upgrade, select, simple_select, choose
    "prompt": "Choose 2 cards to Transform.",
    "selection_id": 17,          // monotonic identity of the command that opened the overlay
    "selection_entry_point": "FromCombatPile",
    "selection_surface": "combat_pile", // hand, combat_pile, generated_choice, generated_bundle, deck, simple_grid
    "selection_effect": "discard_to_draw_top", // canonical post-selection continuation; origin_specific if unknown
    "source_pile": "discard",   // present for combat-pile selectors
    "origin_id": "HEADBUTT",    // source model when the command receives one
    "origin_type": "Headbutt",  // decompiled caller/model type
    "origin_kind": "card",      // card, potion, power, relic, monster, event, or model
    "min_select": 1,
    "max_select": 1,
    "manual_confirmation": false,
    "cancelable": false,
    "cards": [
      {
        "index": 0,
        "combat_card_id": 23,   // stable physical-card identity; combat piles only
        "id": "STRIKE_R",
        "name": "Strike",
        "type": "Attack",
        "cost": "1",
        "star_cost": null,       // Regent star cost as string, null if N/A
        "description": "Deal 6 damage.",
        "rarity": "Common",
        "is_upgraded": false,
        "keywords": [ /* Keyword Objects */ ]
      }
    ],
    "preview_showing": false,    // true when selection is complete and preview is displayed
    "can_confirm": false,        // true when confirm button is available
    "can_cancel": true           // true when close/cancel button is available

    // For "choose" type: picking is immediate (no confirm needed).
    // can_skip indicates if a skip button exists.
  },
  "battle": { ... },            // present when this overlay is inside a live combat
  "run": { ... },
  "player": { ... }
}
```

### `bundle_select` — Card Bundle Selection Overlay

Choose between bundles of cards (e.g. from Scroll Boxes relic).

```jsonc
{
  "state_type": "bundle_select",
  "bundle_select": {
    "screen_type": "bundle",
    "prompt": "Choose a bundle.",
    "bundles": [
      {
        "index": 0,
        "card_count": 3,
        "cards": [
          {
            "index": 0,
            "id": "UPPERCUT",
            "name": "Uppercut",
            "type": "Attack",
            "cost": "2",
            "star_cost": null,   // Regent star cost as string, null if N/A
            "description": "Deal 13 damage. Apply 1 Weak. Apply 1 Vulnerable.",
            "rarity": "Uncommon",
            "is_upgraded": false,
            "keywords": [ /* Keyword Objects */ ]
          }
        ]
      }
    ],
    "preview_showing": false,
    "preview_cards": [ /* Card Objects — shown when a bundle is selected */ ],
    "can_cancel": false,
    "can_confirm": false
  },
  "run": { ... },
  "player": { ... }
}
```

### `relic_select` — Relic Choice Overlay

Boss relic selection. Pick is immediate.

```jsonc
{
  "state_type": "relic_select",
  "relic_select": {
    "prompt": "Choose a relic.",
    "relics": [
      {
        "index": 0,
        "id": "BLACK_STAR",
        "name": "Black Star",
        "description": "Elites drop an additional relic.",
        "rarity": "Rare",
        "keywords": [ /* Keyword Objects */ ]
      }
    ],
    "can_skip": true
  },
  "run": { ... },
  "player": { ... }
}
```

### `crystal_sphere` — Crystal Sphere Minigame

```jsonc
{
  "state_type": "crystal_sphere",
  "crystal_sphere": {
    "instructions_title": "Crystal Sphere",
    "instructions_description": "Use divination tools to reveal cells...",
    "grid_width": 11,
    "grid_height": 11,
    "cells": [
      {
        "x": 0, "y": 0,
        "is_hidden": true,       // true = unrevealed
        "is_clickable": true,    // true = can be clicked to reveal
        "is_highlighted": false,
        "is_hovered": false,
        "item_type": "CrystalSphereGold",  // Only on revealed cells
        "is_good": true                     // Only on revealed cells
      }
    ],
    "clickable_cells": [
      { "x": 4, "y": 7 }       // Convenience list of clickable cells
    ],
    "revealed_items": [
      {
        "item_type": "CrystalSphereGold",
        "x": 2, "y": 3,
        "width": 1, "height": 1,
        "is_good": true
      }
    ],
    "tool": "big",               // "big", "small", or "none"
    "can_use_big_tool": true,
    "can_use_small_tool": true,
    "divinations_left_text": "3 divinations remaining",
    "can_proceed": false,
    "minigame": {
      "rng_at_start": { "seed": 1234567, "counter": 1 },  // beta builds: { "state": [..4..], "counter": 1 }
      "divinations_left": 2,
      "clicks": [ { "tool": "big", "x": 5, "y": 5 } ],
      "click_in_flight": false,   // a click is still resolving (a curse reveal awaits a ~2s preview)
      "trace_complete": true
    }
  },
  "run": { ... },
  "player": { ... }
}
```

### `game_over`

Run has ended.

```jsonc
{
  "state_type": "game_over",
  "game_over": {
    "message": "Run ended.",
    "victory": false,   // true when the run was won (mod 0.5.17+); the screen shows for wins too
    "options": ["main_menu"]
  },
  "run": { ... },
  "player": { ... }
}
```

Reported by both the singleplayer and multiplayer endpoints. Use `menu_select` with `main_menu` to return to the main menu. `continue` is not advertised because it is not an actionable game-over option.

### `overlay` — Unhandled Overlay (catch-all)

Prevents soft-locks when an unrecognized overlay is active.

```jsonc
{
  "state_type": "overlay",
  "overlay": {
    "screen_type": "NSomeUnknownScreen",
    "message": "An overlay (NSomeUnknownScreen) is active. It may require manual interaction in-game."
  },
  "run": { ... },
  "player": { ... }
}
```

---

## Map Drawings

### `GET /api/v1/mapdrawings`

Returns saved drawing/eraser polylines through a dedicated endpoint. Drawing
data is never embedded in the normal singleplayer or multiplayer state payload.
The endpoint works for either run mode and also reports live node anchors.

```jsonc
{
  "status": "ok",
  "coordinate_space": {
    "name": "map_normalized",
    "x_min": -3, "x_max": 3,
    "y_min": -2, "y_max": 2,
    "description": "Resolution-independent coordinates used by the game's saved and multiplayer map drawings"
  },
  "nodes": [
    { "col": 2, "row": 3, "position": { "x": -0.18, "y": 0.63 } }
  ],
  "players": [
    {
      "player_id": "76561198000000000",
      "is_local": true,
      "lines": [
        {
          "mode": "draw",
          "points": [
            { "x": -0.18, "y": 0.63 },
            { "x": 0.02, "y": 0.51 }
          ]
        }
      ]
    }
  ]
}
```

The node positions reflect the current live map's random visual jitter and
canvas scroll transform. They use the game's native map-network coordinate
space accepted by `map_draw`.

---

## Profiles

Profile endpoints are independent of the singleplayer and multiplayer run endpoints.

### `GET /api/v1/profile`

Returns the active profile's persistent progress summary, including character stats, card stats, encounter stats, discovered content, achievements, epochs, and global totals.

### `GET /api/v1/compendium`

Returns the active profile's progress grouped by the in-game Compendium cards:

- `current_run`: present while a run is active. Includes a derived `run_id` in `{save_scope}:profile{profile_id}:{start_time}` format, plus `start_time`, `seed`, `save_time`, `run_time`, and run metadata read from `current_run.save`.
- `card_library`: discovered card IDs and card pick/skip/win/loss stats. This endpoint intentionally reports profile-level progress; card rules text remains available through game state when cards are visible in a run.
- `relic_collection`: discovered relic IDs. The profile save exposes discovery, but not a typed per-relic description or obtained-count catalog.
- `potion_lab`: discovered potion IDs. The profile save exposes discovery, but not a typed per-potion rules text or lab metadata catalog.
- `bestiary`: profile encounter/enemy fight stats. The in-game Bestiary card is currently marked future/locked, so this section is stats-only and does not expose a full enemy metadata catalog.
- `character_stats`: per-character and global profile totals.
- `run_history`: summaries of the active profile's saved `saves/history/*.run` files. If more than 20 files exist, the response includes the 20 most recent entries and the local `history_path`.

The response is built from `SaveManager.Progress`, the active profile's `progress.save` path, and local run-history files under the same active Steam account. It does not scan every Steam account under the save root. Run-history parsing is bounded to the 20 most recent `.run` files in the response so profile pages with many saved runs do not return unbounded payloads.

`current_run.run_id` is derived from save scope, profile id, and run `start_time`. Use it to identify one concrete run attempt. Use `seed` separately when grouping runs by generated content, because multiple attempts can share the same seed.

```jsonc
{
  "profile_id": 1,
  "current_run": {
    "is_in_progress": true,
    "profile_id": 1,
    "save_scope": "modded",
    "run_id": "modded:profile1:1778295706",
    "start_time": 1778295706,
    "seed": "2450ZAR9EF",
    "run_time": 137
  },
  "sections": {
    "card_library": { "status": "exposed", "discovered_ids": ["BASH"], "stats": [] },
    "relic_collection": { "status": "partially_exposed", "discovered_ids": ["BURNING_BLOOD"] },
    "potion_lab": { "status": "partially_exposed", "discovered_ids": [] },
    "bestiary": { "status": "locked_in_ui", "encounter_stats": [], "enemy_stats": [] },
    "character_stats": { "status": "exposed", "characters": [], "global": {} },
    "run_history": {
      "status": "exposed",
      "entry_count": 10,
      "entries": [
        {
          "id": "1774869148",
          "run_id": "modded:profile1:1774869148",
          "players": [{ "id": 1, "character": "CHARACTER.IRONCLAD" }],
          "ascension": 0,
          "win": false,
          "run_time": 6541
        }
      ]
    }
  }
}
```

### `GET /api/v1/wiki`

Searches or lists wiki-style card and relic entries. With a query the endpoint fuzzy-ranks the matches and returns a bounded result set; **with no query it lists everything in scope**, in name order, which is what a tool building a static catalog wants. By default both modes are filtered to the active profile's discovered card and relic IDs.

Query parameters:

| Parameter | Values | Default | Description |
|---|---|---|---|
| `query` or `q` | text | *(none)* | Fuzzy search text, such as `ironclad perfect strike` or `silver spoon`. Omit it to list rather than search. |
| `item_type` or `type` | `all`, `card`, `relic` | `all` | Restricts the search to one wiki kind. |
| `limit` | integer | `10` searching, whole list otherwise | Maximum returned entries. The mod clamps values below 1 and above its internal maximum, which is higher for a listing than for a search. |
| `scope` | `discovered`, `all` | `discovered` | `all` ignores the profile's discovery progress and covers every card and relic the game defines. Tooling only — it spoils content the profile has not met. |

The response carries `mode` (`search` or `list`), `scope`, `truncated` (the limit cut the result short), and a `counts` block.

**`scope=all` is what a card catalog needs.** The discovery gate is a spoiler gate, not a data one: an undiscovered card still has a fully resolved description, and a tool that cannot see it writes a catalog entry with no text at all. Added in mod `0.4.0-fork.8`; an older DLL ignores the parameter and silently returns the discovered subset.

```http
GET /api/v1/wiki?scope=all&item_type=card
```

Card results include both `base` and `upgraded` variants when the card can be upgraded. The upgraded variant is built from a cloned preview, so the catalog model is not mutated.

```http
GET /api/v1/wiki?query=ironclad%20perfect%20strike&item_type=card&limit=3
```

```jsonc
{
  "status": "ok",
  "profile_id": 1,
  "query": "ironclad perfect strike",
  "item_type": "card",
  "limit": 3,
  "scope": "active_profile_discovered_cards_and_relics",
  "selection_policy": "Searches only cards and relics discovered by the active profile, then returns the best fuzzy matches instead of exposing the full catalog.",
  "counts": {
    "discovered_cards": 42,
    "discovered_relics": 18,
    "searched": 42,
    "returned": 1
  },
  "results": [
    {
      "item_type": "card",
      "id": "PERFECTED_STRIKE",
      "name": "Perfected Strike",
      "score": 775.123,
      "rarity": "Common",
      "type": "Attack",
      "is_upgradable": true,
      "base": {
        "variant": "base",
        "cost": "2",
        "description": "Deal ... damage.",
        "is_upgraded": false,
        "keywords": []
      },
      "upgraded": {
        "variant": "upgraded",
        "cost": "2",
        "description": "Deal ... damage.",
        "is_upgraded": true,
        "keywords": []
      }
    }
  ]
}
```

Relic searches use the same profile filter and ranking:

```http
GET /api/v1/wiki?query=silver%20spoon&item_type=relic
```

Relic results include `id`, `name`, `rarity`, `description`, and `keywords`.

### `GET /api/v1/cardpools`

Every unlocked card pool, in the order the game rolls them. Added in 0.5.0,
replacing the five per-state `combat_*_pool` fields.

The payload is **static for a run** but not across runs: in multiplayer the
unlock state is the union over all players, and the multiplayer constraint
follows the player count. Fetch it once when a run starts, not per tick.

```json
{
  "source": "run",                     // "run", "profile" (no run loaded), or "none"
  "multiplayer_constraint": "SingleplayerOnly",
  "characters": { "Ironclad": "ironclad" },   // character display name -> pool title
  "character_pool_order": ["ironclad", "silent", "defect", "necrobinder", "regent"],
  "pools": {
    "ironclad": {
      "is_colorless": false,
      "cards": [
        {
          "id": "BASH",
          "name": "Bash",
          "type": "Attack",
          "rarity": "Common",
          "pool": "ironclad",               // the card's OWN pool, which can differ
          "can_be_generated_in_combat": true
        }
      ]
    },
    "colorless": { "...": "..." }, "status": { "...": "..." }, "curse": { "...": "..." }
  }
}
```

Pools cover all five characters plus the shared Colorless, Curse, Deprecated,
Event, Quest, Status and Token pools.

**Card order is load-bearing.** The game's `Rng.NextItem` indexes straight into
these lists, so consumers must preserve the order exactly — sorting them changes
which card a roll produces. Two derived domains follow from this payload:

- *combat generation* (Call of the Void, Creative AI, Hello World, Spectrum
  Shift) — keep `can_be_generated_in_combat`, drop `Basic`/`Ancient`/`Event`;
- *transformation* (Entropy) — draw from the original card's own `pool`, or the
  colorless pool when the original is `Quest` type or `Event`/`Ancient`/`Token`
  rarity; keep only `Common`/`Uncommon`/`Rare` unless the original is `Status`
  or `Curse` (those draw from their whole pool); always exclude the original.

### `GET /api/v1/profiles`

Lists the three profile slots and identifies the active slot.

```json
{
  "current_profile_id": 1,
  "profiles": [
    { "id": 1, "is_current": true, "has_data": true },
    { "id": 2, "is_current": false, "has_data": false },
    { "id": 3, "is_current": false, "has_data": true }
  ]
}
```

### `POST /api/v1/profiles`

Switch to a profile slot through the game's profile UI:

```json
{ "action": "switch", "profile_id": 2 }
```

Delete an inactive profile slot:

```json
{ "action": "delete", "profile_id": 2 }
```

| Parameter | Type | Required | Description |
|---|---|---|---|
| `action` | string | Yes | `switch` or `delete` |
| `profile_id` | int | Yes | Profile slot, from 1 to 3 |

Switching is rejected during a run. Deleting the active profile is rejected; switch away first if you need to remove a slot.

---

## POST — Perform Actions

All POST requests use a JSON body with an `"action"` field and action-specific parameters.

### Success Response

```jsonc
{ "status": "ok", "message": "Playing 'Strike' targeting Jaw Worm" }
```

### Error Response

```jsonc
{ "status": "error", "error": "Card requires a target. Provide 'target' with an entity_id." }
```

---

### `menu_select`

Select an option from the main menu, a menu submenu, profile select, character select, tutorial prompt, blocking popup, timeline screen, or game-over screen.

```json
{ "action": "menu_select", "option": "singleplayer" }
```

```json
{ "action": "menu_select", "option": "main_menu" }
```

| Parameter | Type | Required | Description |
|---|---|---|---|
| `option` | string | Yes | One of the current state's advertised menu options. Matching is case-insensitive. |
| `seed` | string | No | Only supported in menu contexts that expose a real seeded flow. Standard singleplayer character select currently returns an error without starting a run when `seed` is supplied. |

`game_over` advertises only `main_menu`. `continue` is not actionable on that screen and returns an error.
If `timeline` is blocked by pending obtained epochs, `menu_select` returns an error with `manual_action_required: true` and `pending_epoch_ids` instead of opening Timeline.

---

### `play_card`

Play a card from hand during combat.

```json
{ "action": "play_card", "card_index": 0, "target": "JAW_WORM_0" }
```

| Parameter | Type | Required | Description |
|---|---|---|---|
| `card_index` | int | Yes | 0-based index in hand |
| `target` | string | For `AnyEnemy` cards | `entity_id` of the target enemy. For `AnyAlly` cards (multiplayer-only) it is optional and names a teammate — `players[].entity_id` (e.g. `"player_1"`) or its numeric `combat_id`; self is rejected, and if omitted/unresolvable the lowest-HP living teammate is targeted. `AnyPlayer` cards ignore `target` (the engine only accepts a null target for them). |

**Errors:** Not in combat, not play phase, card unplayable, invalid index, missing target, ally-targeting card with self as target or no living teammate.

**Warning:** Playing a card removes it from hand — all higher indices shift left. Play from highest index first, or re-query state between plays.

### `use_potion`

Use a potion from the potion belt.

```json
{ "action": "use_potion", "slot": 0, "target": "JAW_WORM_0" }
```

| Parameter | Type | Required | Description |
|---|---|---|---|
| `slot` | int | Yes | Potion slot index |
| `target` | string | For `AnyEnemy` potions | `entity_id` of the target enemy. For `AnyPlayer` potions it is optional and may name any living player — `players[].entity_id` (e.g. `"player_1"`) or numeric `combat_id`; defaults to self (this is how you throw a potion to a teammate). `AnyAlly` potions require a teammate (never self); default is the lowest-HP living teammate. |

**Errors:** Empty slot, combat-only potion used outside combat, automatic potion, already queued, player dead, unresolvable player target.

### `discard_potion`

Discard a potion to free up the slot. Use when potion slots are full and you need room for incoming potions (rewards, Cauldron, etc.).

```json
{ "action": "discard_potion", "slot": 0 }
```

| Parameter | Type | Required | Description |
|---|---|---|---|
| `slot` | int | Yes | Potion slot index |

**Errors:** Empty slot, out-of-range slot.

### `end_turn`

End the player's combat turn.

```json
{ "action": "end_turn" }
```

**Errors:** Not in combat, not play phase, card mid-play, hand in selection mode.

### `combat_select_card`

Select a card during in-combat hand selection (exhaust, discard, upgrade prompts).

```json
{ "action": "combat_select_card", "card_index": 0 }
```

| Parameter | Type | Required | Description |
|---|---|---|---|
| `card_index` | int | Yes | Index in the selectable hand cards |

### `combat_confirm_selection`

Confirm the in-combat hand card selection.

```json
{ "action": "combat_confirm_selection" }
```

**Errors:** No selection active, confirm button not enabled (select more cards first).

### `claim_reward`

Claim a reward from the rewards screen.

```json
{ "action": "claim_reward", "index": 0 }
```

| Parameter | Type | Required | Description |
|---|---|---|---|
| `index` | int | Yes | 0-based reward index |

Gold, potion, and relic rewards are claimed immediately. Card rewards open the `card_reward` screen.

**Note:** Claiming a reward may change indices of remaining rewards.

### `select_card_reward`

Pick a card from the card reward selection screen.

```json
{ "action": "select_card_reward", "card_index": 1 }
```

| Parameter | Type | Required | Description |
|---|---|---|---|
| `card_index` | int | Yes | 0-based card index |

### `skip_card_reward`

Skip the card reward (if a skip/bowl option is available).

```json
{ "action": "skip_card_reward" }
```

### `proceed`

Leave the current screen and open the map. Works from: rewards, rest site, shop, treasure room.

```json
{ "action": "proceed" }
```

**Note:** Does NOT work for events — use `choose_event_option` with the Proceed option's index instead.

### `choose_event_option`

Choose an event option.

```json
{ "action": "choose_event_option", "index": 0 }
```

| Parameter | Type | Required | Description |
|---|---|---|---|
| `index` | int | Yes | 0-based index matching the option's `index` from state (locked options return an error) |

Works for both regular events and Ancients (after dialogue ends).

An option is rejected once it has been chosen (`was_chosen`), while its button
is disabled (`is_enabled: false`), or while a room transition is resolving.
Options whose body starts a fight run across several frames, so without those
guards a client polling fast enough re-picks the same option and fires it twice,
which wedges the run. Poll until the state changes instead of retrying.

### `advance_dialogue`

Click through Ancient dialogue.

```json
{ "action": "advance_dialogue" }
```

Call repeatedly until `in_dialogue` becomes `false` and event options appear.

### `choose_rest_option`

Choose a rest site option (rest, smith, etc.).

```json
{ "action": "choose_rest_option", "index": 0 }
```

| Parameter | Type | Required | Description |
|---|---|---|---|
| `index` | int | Yes | 0-based index matching the option's `index` from state (disabled options return an error) |

### `shop_open`

Open a regular or fake merchant inventory. Game-state queries do not open it
automatically.

Blitz merchant choices use a separate game mechanic and require manual
interaction. The shop state reports this in `error`.

```json
{ "action": "shop_open" }
```

**Errors:** Not in shop, inventory UI not ready, inventory cannot be opened.

### `shop_purchase`

Purchase a shop item. The inventory must already be open via `shop_open`.

```json
{ "action": "shop_purchase", "index": 0 }
```

| Parameter | Type | Required | Description |
|---|---|---|---|
| `index` | int | Yes | 0-based index in the flat items list |

**Errors:** Not in shop, inventory closed, item sold out, not enough gold, inventory not ready.

### `choose_map_node`

Travel to a map node.

```json
{ "action": "choose_map_node", "index": 0 }
```

| Parameter | Type | Required | Description |
|---|---|---|---|
| `index` | int | Yes | 0-based index from `next_options` |

`next_options` is empty (and this action errors) whenever the current room is
not finished, a travel is already resolving, or an act change is still resolving
— `map.travel_enabled`, `map.travel_in_flight`, `map.transition_in_flight`, and the two halves of the
map-screen test (`map.screen_open` vs `map.screen_visible`; `Close()` clears `IsOpen` and only then
animates out, so open=false with visible=true is the just-arrived-in-a-room window)
say which. Sending a travel during either window wedges the run: a second map
vote lands on top of the one still resolving, and travelling during an act
change kills the tween `RunManager.EnterAct` is awaiting, which strands its
loading handles and disables every later event choice for the session. Both are
rejected rather than forwarded — wait for the flags to clear.

### `map_draw`

Add one or more drawing or eraser strokes to the open map. This calls the
game's native map-drawing methods, so strokes are saved with the run and are
broadcast to multiplayer peers.

```json
{
  "action": "map_draw",
  "strokes": [
    {
      "mode": "draw",
      "points": [
        { "col": 2, "row": 3 },
        { "col": 3, "row": 4 },
        { "x": 0.12, "y": 0.41 }
      ]
    }
  ]
}
```

Each point is either a normalized `{x,y}` coordinate or a live map-node
reference `{col,row}`. Node references resolve through the jittered live UI,
not an approximation from grid coordinates. `mode` is `draw` or `erase` and
defaults to `draw`. A request is limited to 64 strokes and 2,048 total points.

### `map_clear_drawings`

Clear only the local player's map drawings. In multiplayer, the clear is
broadcast using the game's reliable clear message.

```json
{ "action": "map_clear_drawings" }
```

### `select_card`

Select a card in a card selection overlay.

```json
{ "action": "select_card", "index": 0 }
```

| Parameter | Type | Required | Description |
|---|---|---|---|
| `index` | int | Yes | 0-based index in the current `card_select.cards` list |

**Behavior varies by screen type:**
- Grid screens (transform, upgrade, enchant, select): toggles selection. The list includes off-screen cards in grid order. When enough cards are selected, a preview may appear. Use `confirm_selection` or `cancel_selection` while the preview is open.
- Choose-a-card screens (potions, effects): picks the card immediately.

### `confirm_selection`

Confirm card selection (grid screens only).

```json
{ "action": "confirm_selection" }
```

Confirms the visible preview when one is open. Otherwise, presses the enabled main confirm button, which may open a preview. Read the next state and confirm the preview if it opens. Choose-a-card screens complete on selection.

### `cancel_selection`

Cancel or close the card selection overlay.

```json
{ "action": "cancel_selection" }
```

**Behavior:**
- If a preview is showing: cancels back to the selection grid.
- For choose-a-card screens: clicks the skip button (if available).
- Otherwise: closes the selection screen (if cancellation is allowed).

### `select_bundle`

Open a bundle preview in the bundle selection screen.

```json
{ "action": "select_bundle", "index": 0 }
```

| Parameter | Type | Required | Description |
|---|---|---|---|
| `index` | int | Yes | 0-based bundle index |

### `confirm_bundle_selection`

Confirm the currently previewed bundle.

```json
{ "action": "confirm_bundle_selection" }
```

### `cancel_bundle_selection`

Cancel the bundle preview.

```json
{ "action": "cancel_bundle_selection" }
```

### `select_relic`

Pick a relic from the relic choice screen. Selection is immediate.

```json
{ "action": "select_relic", "index": 0 }
```

| Parameter | Type | Required | Description |
|---|---|---|---|
| `index` | int | Yes | 0-based relic index |

### `skip_relic_selection`

Skip the relic choice.

```json
{ "action": "skip_relic_selection" }
```

### `claim_treasure_relic`

Claim a relic from an opened treasure chest.

```json
{ "action": "claim_treasure_relic", "index": 0 }
```

| Parameter | Type | Required | Description |
|---|---|---|---|
| `index` | int | Yes | 0-based relic index |

### `crystal_sphere_set_tool`

Switch divination tool in the Crystal Sphere minigame.

```json
{ "action": "crystal_sphere_set_tool", "tool": "big" }
```

| Parameter | Type | Required | Description |
|---|---|---|---|
| `tool` | string | Yes | `"big"` or `"small"` |

### `crystal_sphere_click_cell`

Reveal a cell in the Crystal Sphere.

```json
{ "action": "crystal_sphere_click_cell", "x": 4, "y": 7 }
```

| Parameter | Type | Required | Description |
|---|---|---|---|
| `x` | int | Yes | Cell x-coordinate |
| `y` | int | Yes | Cell y-coordinate |

### `crystal_sphere_proceed`

Finish the Crystal Sphere minigame.

```json
{ "action": "crystal_sphere_proceed" }
```

---

## Multiplayer Additions

### GET — Additional Top-Level Fields

```jsonc
{
  "game_mode": "multiplayer",
  "detail": "summary",        // `full` when requested
  "net_type": "SteamMultiplayer",
  "player_count": 2,
  "local_player_slot": 0,      // Index of local player in players array
  "players": [                  // Summary of all players
    {
      "entity_id": "player_0",  // Target id for AnyAlly/AnyPlayer cards & potions
      "character": "The Ironclad",
      "hp": 72, "max_hp": 80,
      "gold": 99,
      "is_alive": true,
      "is_local": true
      // In combat also: "combat_id" (numeric, also accepted as a target),
      // "block", "is_ready_to_end_turn", teammate "pets"
      //
      // For TEAMMATES in combat (not the local player) the entry also carries
      // that player's fully revealed combat state — MP combat is lockstep, so
      // every player's combat state is replicated client-side even though the
      // game UI hides teammate hands (cf. STS2-ShowPlayerHandCards). This is
      // enough to forward-model a teammate's turn:
      //   "energy", "max_energy"
      //   "hand": [ { card info: id/name/type/cost/description/... plus
      //              "index" and "target_type" } ]
      //   "draw_pile" / "discard_pile" / "exhaust_pile" / "play_pile": full card lists.
      //      draw_pile is in true order (index 0 = next draw), valid until
      //      that player's next shuffle — same guarantee as the local player.
      //   "draw_pile_count", "discard_pile_count", "exhaust_pile_count", "play_pile_count"
      //   "status": powers/debuffs (same shape as the local player's "status")
      //   "orbs" / "orb_slots" / "orb_empty_slots": Defect orb queue, if any
      //   "relics": same shape as the local player's "relics"
      //   "potions" / "max_potion_slots": same shape as the local player's
      // (omitted if the teammate's combat state is mid-transition)
    }
  ]
}
```

With `detail=full`, every top-level player additionally carries their stable
`slot_index`, string `net_id`, locale-independent `character_id`, complete
master `deck`, `relics` (including counters/runtime state), `potions`,
`max_potion_slots`, persistent `status`, and player-scoped `rng`. The response
also carries `relic_bag_generation`, a process-monotonic integer read in
constant time. Relic deque contents are deliberately not included here.

Fetch those separately from `GET /api/v1/relicbag`. That response carries the
same `relic_bag_generation`; join players by `slot_index` and retry when the two
generation values differ. The counter advances whenever any player's bag is
populated, loaded, pruned, refreshed, pulled from, explicitly removed from, or
moved into the multiplayer fallback deque. It detects bag drift between the two
requests without hashing or traversing bags on the main multiplayer endpoint.

### Relic Grab Bags

`GET /api/v1/relicbag` remains the sole exporter of each player's ordered relic
deques:

```jsonc
{
  "relic_bag_generation": 42,
  "players": [
    {
      "net_id": 123456789,
      "slot_index": 0,
      "is_me": true,
      "deques": {
        "common": ["AKABEKO", "ANCHOR"],
        "uncommon": [],
        "rare": [],
        "shop": [],
        "mp_fallback": []
      }
    }
  ]
}
```

`mp_fallback` is always exported, including an empty list. If its private source queue or any identity cannot be read, the bag export is unavailable rather than claiming exhaustion. After the normal rarity escalation is exhausted, front rewards and filtered merchant back pulls draw from this queue.

The response also includes a separate `shared` object for treasure rooms:

```jsonc
{
  "shared": {
    "deques": {"common": ["ANCHOR"], "uncommon": [], "rare": [], "shop": [], "mp_fallback": []},
    "original": null,
    "refresh_allowed": false,
    "rng": {"seed": 123456, "counter": 3},
    "player_count": 1,
    "tutorial_first_chest": false
  }
}
```

This example is a restored bag, which cannot refresh. A fresh bag exports
`refresh_allowed: true` and the complete original pool grouped by rarity,
retaining its input order before the initial shuffle. Removal never edits
that original pool. `rng` is the current `RunRng.TreasureRoomRelics`, observed
in the same callback as the shared deques; it is independent of player Rewards.
`tutorial_first_chest` records the first-profile Gorget override for the next
treasure. An unreadable shared snapshot is exported as `null`.

Reward sources pull from the front, merchants pull from the back, and declined
relics have already left the lists. Never sort or cache these deques across
rooms.

### Battle State Additions

```jsonc
{
  "battle": {
    "all_players_ready": false,
    // Same shape as singleplayer (round, turn, is_play_phase, enemies).
    // Player state lives in top-level "player" (local) and "players" (all).

    // Every card play this combat, ALL players (MP combat is lockstep, so
    // the local client's history includes remote players' plays).  Appended
    // in play order; "index" is a stable per-combat sequence number, so
    // pollers can dedup with "index > last seen".  Cleared at combat start.
    // NOTE: emitted in SINGLEPLAYER TOO, despite living in this section.
    "card_plays": [
      {
        "index": 0,
        "round": 1,
        "player_turn": 1,             // the OWNER's turn number. Prefer this
                                       // over "round" for grouping plays into
                                       // turns: an extra turn carries the same
                                       // round as the turn before it.
        "player": "The Ironclad",
        "is_local": true,
        "card_id": "STRIKE",
        "card_name": "Strike",
        "combat_card_id": 12,         // physical instance, joins to the pile
                                       // snapshots; null if unavailable
        "result_pile": "Discard",     // where the card went after resolving —
                                       // "Discard" vs "Exhaust" vs "Hand"
        "play_index": 0,              // position in a Replay series
        "play_count": 1,              // total plays in that series
        "is_auto_play": false,        // true = Mayhem-style, not played by hand
        "target": "KIN_PRIEST"        // monster model id, player character
                                       // title for ally-targeted cards, or
                                       // null for untargeted cards
      }
    ],

    // Where every card WENT during the current and previous player turn.
    // "card_plays" answers "what was played"; this answers everything else.
    // Together they reconstruct a whole turn's card churn without diffing pile
    // snapshots across polls — which cannot work on its own, because a card
    // drawn and discarded between two polls is never observed in any pile, and
    // a card mid-resolution sits in a "Play" pile that is not exported.
    //
    // IMPORTANT: the end-of-turn hand flush writes NOTHING here.  The game
    // moves leftover cards with CardPileCmd.Add rather than CardCmd.Discard,
    // and only the latter reaches the combat history.  So every "discarded"
    // row is a MID-TURN discard, and "was this card simply left in hand?" must
    // be answered from the hand itself (see "should_retain_this_turn").
    //
    // Bounded to this turn plus each owner's previous turn, so a long fight
    // does not re-serialize hundreds of rows every poll.  Reading the previous
    // turn is what lets a client wait until a turn is complete — end-of-turn
    // cleanup resolves after the turn ends — before acting on it.
    // Emitted in singleplayer too.  Added in 0.4.0-fork.6.
    "card_history": [
      {
        "index": 0,
        "kind": "drawn",              // played | drawn | discarded |
                                       // exhausted | generated
        "round": 1,
        "player_turn": 1,             // the OWNER's turn number; see above
        "is_local": true,
        "card_id": "STRIKE",
        "card_name": "Strike",
        "is_upgraded": false,
        "combat_card_id": 12,         // physical instance; null if unavailable
        "keyword_ids": ["Sly"]        // machine-readable CardKeyword names
      }
    ],

    // Unblocked (HP) damage dealt TO ENEMIES, per player per round.
    // by_round[i] = damage dealt in round i+1; array length = current round.
    // Pet damage credits the pet's owner.  Dealer-less damage (e.g. some
    // DoTs) is not attributed and therefore not counted.
    "player_damage": [
      {
        "player": "The Ironclad",
        "is_local": true,
        "by_round": [18, 25],
        "total": 43
      }
    ]
  },
  "players": [
    {
      "character": "The Ironclad",
      "hp": 72, "max_hp": 80,
      "gold": 99,
      "is_alive": true,
      "is_local": true,
      "is_ready_to_end_turn": false   // Only present during combat
    },
    {
      "character": "The Necrobinder",
      "hp": 60, "max_hp": 66,
      "gold": 80,
      "is_alive": true,
      "is_local": false,
      "is_ready_to_end_turn": false,
      "pets": [                       // Omitted for local player (pets are under top-level "player")
        {
          "id": "OSTY",
          "name": "Otsy",
          "alive": true,
          "hp": 12, "max_hp": 12,
          "block": 0,
          "status": [ /* Power Objects */ ]
        }
      ]
    }
  ]
}
```

### Map State Additions

```jsonc
{
  "map": {
    "votes": [
      {
        "player": "The Ironclad",
        "is_local": true,
        "voted": true,
        "vote_col": 2, "vote_row": 3
      }
    ],
    "all_voted": false
  }
}
```

### Event State Additions

```jsonc
{
  "event": {
    "is_shared": true,
    "votes": [
      {
        "player": "The Ironclad",
        "is_local": true,
        "voted": true,
        "vote_option": 0
      }
    ],
    "all_voted": false
  }
}
```

### Treasure State Additions

```jsonc
{
  "treasure": {
    "is_bidding_phase": true,
    "bids": [
      {
        "player": "The Ironclad",
        "is_local": true,
        "voted": true,
        "vote_relic_index": 0
      }
    ],
    "all_bid": false
  }
}
```

### Multiplayer-Only Actions

**End turn (vote):**
```json
{ "action": "end_turn" }
```
In multiplayer, this is a vote. The turn ends only when all players submit.

**Undo end turn:**
```json
{ "action": "undo_end_turn" }
```
Retract the end-turn vote before all players have committed.

All other actions work identically to singleplayer.

## Exact card damage variables

Cards with canonical `Damage`, `OstyDamage`, or `CalculatedDamage` variables include a `damage_var` object. Numeric values are invariant decimal strings, independent of localized or rounded descriptions:

```json
{"base":"8.5","enchantment_additive":"0","enchantment_multiplier":"2"}
```

`base` is the canonical value before enchantments and combat hooks. Calculated damage also includes `extra`; calculate `base + extra * current_count` using the card's current state and target. Apply the additive enchantment value, then its multiplier, before global combat modifiers such as Strength and Weak. These enchantment values reflect the current observation.

The field is exported in every shared card context, including Hand, other piles, selections, decks, rewards, and shops. It is present regardless of the description's `values` mode. Cards without these canonical variables omit it.

For Momentum and active Vigorous enchantments, `damage_var.after_play` describes the mutable callback. Momentum exports `{"kind":"Momentum","amount":"3"}` (with its actual amount): increase the additive bonus after the card's own commands resolve. Active Vigorous exports `{"kind":"Vigorous"}`: disable the bonus during its normal `AfterCardPlayed` listener, after owner relic listeners. Disabled Vigorous omits this field and exports zero additive damage. These updates apply between executions of a repeated card.

Corrupted exports `damage_var.after_play` as `{"kind":"Corrupted"}`. After the card's own commands, it deals 2 unblockable, unpowered damage to its owner. Await damage callbacks before recording the completed play or running its post-card listeners; owner death cancels completion. The intrinsic 1.5 damage multiplier remains in `enchantment_multiplier`.

Corrupted cards also export `hp_loss_var`: the card's own canonical `HpLoss` base as an exact decimal string, or null when that variable is absent. This separates intrinsic self-damage (for example Hemokinesis's first hit) from Corrupted's appended `Lose 2 HP.` description line and its later enchantment hit. Native snapshots preserve the parsed intrinsic amount in `native_self_damage`.

## Master-deck card links

Card objects include `deck_card_index`: the current zero-based master-deck index of the card itself (in the Deck pile) or its `DeckVersion` (in combat). It is `null` when no current deck entry exists. This position can change after deck edits; it is not a permanent ID. `has_deck_version` separately reports whether a parent pointer exists, including a parent removed from the deck.

## Saved card counters

Guilty card objects include `combats_seen`, its saved completed-fight counter (normally 0 through 4). `AfterCombatEnd` increments this field only for the master card in the Deck pile, removing it at 5. Combat copies retain their own saved value. The description shows `5 - combats_seen`, with singular `combat` at one remaining fight.

Dowsing card objects include `rooms_entered`, its saved `RoomsEntered` counter (normally 0 through 4). `BeforeRoomEntered` increments it only for the copy in the Deck pile, and only on a room's first entry at an Unknown (`?`) map point; at 5 it completes the quest and transforms into Abundance. The description's Rooms value is display-only, so read this field for the exact count.


### Fixed card returns and card object identity

Mutable cards include `card_object_id`, an opaque positive integer stable for that physical object during the mod session. This is separate from the shifting `deck_card_index` and is not an action target. Card references in power `runtime` also include `deck_version`: the complete saved master card or `null`. For Swipe, the removed combat face and its master can have different upgrades or saved properties.

`battle.special_card_rewards` lists pending local-player fixed-card rewards, including cards returned when Hopper dies. Each entry has `type: "special_card"`, `card_reference` (the master's `card_object_id`), `card` (the full master snapshot), and `encounter_source`. Reward-screen items of type `special_card` expose the same fields. A returned card remains outside the deck until `claim_reward` succeeds; repeated entries can refer to the same physical card. This list survives the dead enemy's power cleanup. An empty list means no pending fixed-card rewards.
