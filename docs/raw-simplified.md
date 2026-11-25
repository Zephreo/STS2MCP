# API Quick Reference

HTTP API on `localhost:15526`. No authentication.

- `GET /api/v1/singleplayer` — read game state
- `POST /api/v1/singleplayer` — perform action
- `GET /api/v1/multiplayer` — read multiplayer state
- `POST /api/v1/multiplayer` — perform multiplayer action
- `GET /api/v1/mapdrawings` — read saved map strokes and live node anchors
- `GET /api/v1/profile` — read current profile progress
- `GET /api/v1/compendium` — read Compendium-shaped profile progress
- `GET /api/v1/wiki` — fuzzy-search, or list, card/relic wiki entries
- `GET /api/v1/cardpools` — every unlocked card pool in roll order (static per run)
- `GET /api/v1/profiles` — list profile slots
- `POST /api/v1/profiles` — switch or delete profile slots

Singleplayer and multiplayer endpoints are mutually exclusive (HTTP 409 if mismatched).

## GET — Query Parameters

| Parameter | Values             | Default   | Description     |
|-----------|--------------------|-----------|-----------------|
| `format`  | `json`, `markdown` | `json`    | Response format |
| `detail`  | `summary`, `full`  | `summary` | Multiplayer only. `full` expands the top-level player roster with every player's master deck, relics, potions, status, stable IDs, and player RNG. |
| `values`  | `powered`, `unpowered` | `powered` | Whether card descriptions and enemy intent labels arrive with the player's standing powers and relics baked into their numbers; unknown values return HTTP 400. |

`values=unpowered` strips the player's standing powers and relics back out of card descriptions and enemy intent labels, leaving base + enchantment, and marks each card `"text_baked": false` and each rebuilt intent `"unbaked": true`. Keywords (including relic-removed Exhaust), enchantment text, energy cost and orb values are identical in both modes. See raw-full.md for the full contract.

Combat player objects include `play_pile` and `play_pile_count`, also for remote players. Play contains executing cards and reserved autoplays in the game's pile order; cards remain there through repeated plays and blocking selections. These are normal pile card objects, including `combat_card_id` and `target_type`. The pile reports physical cards, not their remaining execution commands.

Pael's Tooth includes `relics[].runtime.return_cards`: full card records in saved
order, rendered with their pending upgrade applied. Each entry also reports its
original `stored_upgrade_level`. Reading the list changes no cards or RNG.

## GET — State Types

Every JSON response includes:
- `game_version` — the game's own release version (e.g. `"0.108.2"`), from its `release_info.json`; omitted when the build has none
- `state_type` — which screen the game is on (see below)
- `run` — `{ act, floor, ascension }` (absent for `menu`)
- `player` — full player state: character, HP, gold, relics, potions, `max_potion_slots` (belt capacity, grows with relics), and during combat: energy, hand, piles, orbs (absent for `menu`)

| `state_type` | Screen | Available Actions |
|---|---|---|
| `menu` | Main menu, menu submenu (incl. multiplayer host/join/load lobby), character select, or a blocking FTUE/tutorial/popup that can also appear mid-run | `menu_select` |
| `unknown` | Unrecognized room or null state | None |
| `monster` / `elite` / `boss` | In combat | `play_card`, `use_potion`, `end_turn` |
| `hand_select` | In-combat card selection (exhaust, discard, upgrade) | `combat_select_card`, `combat_confirm_selection` |
| `rewards` | Rewards screen (post-combat or event-triggered) | `claim_reward`, `proceed` |
| `card_reward` | Pick a card to add to deck | `select_card_reward`, `skip_card_reward` |
| `map` | Map navigation and annotation | `choose_map_node`, `map_draw`, `map_clear_drawings` |
| `event` | Event or Ancient encounter | `choose_event_option`, `advance_dialogue` |
| `rest_site` | Rest site | `choose_rest_option`, `proceed` |
| `shop` | Shop | `shop_open`, `shop_purchase`, `proceed` |
| `fake_merchant` | Fake Merchant event (relic-only shop) | `shop_open`, `shop_purchase`, `proceed` |
| `treasure` | Treasure room (auto-opens chest) | `claim_treasure_relic`, `proceed` |
| `card_select` | Deck card selection overlay (transform, upgrade, remove, choose-a-card) | `select_card`, `confirm_selection`, `cancel_selection` |
| `bundle_select` | Card bundle choice overlay | `select_bundle`, `confirm_bundle_selection`, `cancel_bundle_selection` |
| `relic_select` | Relic choice overlay (boss relics) | `select_relic`, `skip_relic_selection` |
| `crystal_sphere` | Crystal Sphere minigame | `crystal_sphere_set_tool`, `crystal_sphere_click_cell`, `crystal_sphere_proceed` |
| `game_over` | Run ended | `menu_select` with `main_menu` |
| `overlay` | Unhandled overlay (catch-all, prevents soft-lock) | None (manual interaction needed) |

**Note:** `use_potion` and `discard_potion` work during any state where potions are accessible (combat, map, events, etc.).

## POST — Actions

All POST requests use JSON body with `"action"` field. All responses include `{ "status": "ok" | "error", "message": "..." }`.

### Menu / Game Over

| Action | Parameters | When to Use |
|---|---|---|
| `menu_select` | `option`: string, `seed`?: string | Choose an advertised menu option. Options are case-insensitive. Submenus include `back` where visible, including `profile_select` options `profile_1`, `profile_2`, `profile_3`, and `back`. Blocking popups expose normalized button labels such as `ignore` or `back`. `game_over` supports `main_menu` only; `continue` returns an error. Supplying `seed` in unsupported contexts such as standard singleplayer character select returns an error and does not start a run — a seeded run must go through `custom` (`main` -> `singleplayer` -> `custom` -> character ID -> `embark` with `seed`), whose screen is reported as `custom_run`. If Timeline has pending obtained epochs that require manual reveal, it may appear in `blocked_options`; selecting `timeline` returns `manual_action_required: true` with `pending_epoch_ids` instead of opening Timeline. Multiplayer flow: on `multiplayer_join` use `refresh` / `back` / `join_<index>` / `join_<player_id>`. On `multiplayer_load_lobby` use `confirm` (or `embark`) to ready up, `unready` to retract, `back` to leave. On `character_select` while in MP, an additional `unready` option becomes available after readying, plus a `lobby` block in state lists ascension, all_ready, and per-player roster. |

### Profiles

`GET /api/v1/profile` returns persistent progress for the active profile, including character stats, discoveries, achievements, epochs, and global run totals.

`GET /api/v1/compendium` returns the active profile grouped like the in-game Compendium:

When a run is active, the response includes `current_run.run_id` in `{save_scope}:profile{profile_id}:{start_time}` format. This identifies the specific run attempt, while `seed` identifies the generated run content.

| Section | Status |
|---|---|
| `card_library` | Discovered cards plus pick/skip/win/loss stats. Card rules text is supplied by game state when cards are visible in a run. |
| `relic_collection` | Discovered relic IDs. Profile data does not expose a typed per-relic description or obtained-count catalog. |
| `potion_lab` | Discovered potion IDs. Profile data does not expose a typed per-potion rules text or lab metadata catalog. |
| `bestiary` | Encounter/enemy profile fight stats. The game UI marks Bestiary as future/locked, so this is stats-only rather than a full enemy catalog. |
| `character_stats` | Per-character and global totals. |
| `run_history` | Summaries of the active profile's saved `saves/history/*.run` files, capped to the 20 most recent entries. |

Run history is resolved from the active Steam account's profile save root. `current_run.run_id` identifies one concrete attempt; `seed` identifies generated run content and can repeat across attempts.

`GET /api/v1/wiki?query=<text>&item_type=<all|card|relic>&limit=<n>&scope=<discovered|all>` searches or lists card and relic entries. With a `query` it fuzzy-ranks matches; with no query it LISTS everything in scope in name order (a higher internal limit applies). `item_type` defaults to `all`; `limit` defaults to 10 when searching and to the whole list otherwise. `scope` defaults to `discovered` (the active profile's own progress); `scope=all` covers every card and relic the game defines and is for tooling — a card catalog needs it, because an undiscovered card still has a fully resolved description. Card results include both `base` and `upgraded` objects when the card can be upgraded.

Example searches:

- `/api/v1/wiki?query=ironclad%20perfect%20strike&item_type=card`
- `/api/v1/wiki?query=silver%20spoon&item_type=relic&limit=5`
- `/api/v1/wiki?scope=all&item_type=card` (whole card list, discovery gate off)

`GET /api/v1/cardpools` returns every unlocked card pool (all five characters plus the shared Colorless, Curse, Deprecated, Event, Quest, Status and Token pools), each card carrying `id`, `name`, `type`, `rarity`, its own `pool` and `can_be_generated_in_combat`. Added in 0.5.0, replacing the five per-state `combat_*_pool` fields. **Card order is load-bearing** — the game's `Rng.NextItem` indexes straight into these lists — so never sort them. The payload is static for a run but not across runs (multiplayer unlock state is the union over all players), so fetch it at each run start.

`GET /api/v1/potionpools` returns every unlocked potion pool, each potion carrying `id`, `name`, `rarity` and `can_be_generated_in_combat`, plus a `characters` map (character title -> its pool id) and `shared_pool`.

Added in 0.5.5. **Order is load-bearing** — `PotionFactory.CreateRandomPotion` does `rng.NextItem(list.Where(rarity))` over the unlocked pool — so never sort them. `GetPotionOptions` concatenates the character's own pool with the shared one **in that order**, which is why both the per-character mapping and the shared pool id are exported: a client has to rebuild the same list to index into it.

Static for a run but not across runs (multiplayer unlock state is the union over all players), so fetch it at each run start — the same lifecycle as `/api/v1/cardpools`, unlike the mutating `/api/v1/relicbag`.


`GET /api/v1/relicbag` returns each player's **relic grab bag**: the ordered deques (`common` / `uncommon` / `rare` / `shop`, plus `mp_fallback`) used by individual reward factories and merchants. The separate `shared` snapshot contains treasure deques, original refresh order, `refresh_allowed`, the current `TreasureRoomRelics` RNG, player count, and the first-profile tutorial condition. Its RNG and deques are observed together. The `mp_fallback` list is always present, including when empty; an unreadable queue or identity refuses the bag export.

```json
{"relic_bag_generation": 42,
 "players": [{"net_id": 0, "slot_index": 0, "is_me": true,
              "deques": {"common": ["AKABEKO", "ANCHOR"], "rare": ["..."], "shop": ["..."]}}]}
```

Added in 0.5.5. **Order is load-bearing, and so is both ends of it**: reward sources take the FRONT (`RelicFactory.PullNextRelicFromFront` — elites, chests, events, ancients) while a merchant takes the BACK (`MerchantRelicEntry` → `PullNextRelicFromBack`, filtered to `IsAllowedInShops`). Never sort them.

Deliberately not called `relicpools`, for all that it sits beside `/api/v1/cardpools`: a card pool is static for a run and is fetched once, while this is a **bag** that shrinks every time a relic leaves it. Do not cache across rooms — fetch it when planning a route and again when a shop opens.

The bag is per **player** (each draws from their own deques, which is what multiplayer needs). `RunState.SharedRelicGrabBag` is deliberately not exported: every use of it in the game is a `Remove()` and nothing ever pulls from it, so it is a de-duplication ledger rather than a source. A relic that was pulled and then *declined* is gone from these lists without ever appearing in `player.relics`, which is why the lists are exported rather than inferred from what the player holds.

For a consistent multiplayer planning snapshot, request
`/api/v1/multiplayer?format=json&detail=full`, then `/api/v1/relicbag`.
Both responses carry `relic_bag_generation`; join by `slot_index` and retry if
the generations differ. Reading the generation is constant-time and the main
multiplayer endpoint never serializes or hashes relic bags.


`GET /api/v1/profiles` returns the three profile slots:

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

`POST /api/v1/profiles` supports:

| Action | Parameters | When to Use |
|---|---|---|
| `switch` | `profile_id`: 1-3 | Switch through the game profile UI. Empty slots can be used for fresh-profile testing. Cannot be used during a run. |
| `delete` | `profile_id`: 1-3 | Delete an inactive profile slot. The active profile is rejected. |

### Combat

Card objects include `deck_card_index`: the current zero-based master-deck index of the card itself (in the Deck pile) or its `DeckVersion` (in combat). It is `null` when no current deck entry exists. This position can change after deck edits; it is not a permanent ID. `has_deck_version` separately reports whether a parent pointer exists, including a parent removed from the deck.

Guilty card objects include `combats_seen`, its saved completed-fight counter (normally 0 through 4). `AfterCombatEnd` increments this field only for the master card in the Deck pile, removing it at 5. Combat copies retain their own saved value. The description shows `5 - combats_seen`, with singular `combat` at one remaining fight.

Dowsing card objects include `rooms_entered`, its saved `RoomsEntered` counter (normally 0 through 4). `BeforeRoomEntered` increments it only for the copy in the Deck pile, and only on a room's first entry at an Unknown (`?`) map point; at 5 it completes the quest and transforms into Abundance. The description's Rooms value is display-only, so read this field for the exact count.

A `monster` / `elite` / `boss` state carries `battle` only while the fight is
live. `combat_starting: true` (no `battle`) means the room is entered but the
fight has not started yet — poll, don't act. `"Combat ended. Waiting for
rewards..."` (no `battle`) is the corresponding tail end.

| Action | Parameters | When to Use |
|---|---|---|
| `play_card` | `card_index`: int, `target`?: string | Play a card from hand. `target` is an `entity_id` (e.g. `"JAW_WORM_0"`), required for `AnyEnemy` cards. MP `AnyAlly` cards take an optional teammate id (`players[].entity_id`, e.g. `"player_1"`; never self; defaults to lowest-HP living teammate). |
| `use_potion` | `slot`: int, `target`?: string | Use a potion. `target` required for enemy-targeting potions; optional player id for `AnyPlayer` potions (defaults to self — pass a teammate id to throw it to them). Works outside combat for non-combat-only potions. |
| `discard_potion` | `slot`: int | Discard a potion to free up the slot. Use when slots are full and you need room for incoming potions. |
| `end_turn` | _(none)_ | End the player's turn. |

### In-Combat Hand Selection (`hand_select`)

| Action | Parameters | When to Use |
|---|---|---|
| `combat_select_card` | `card_index`: int | Select/deselect a card during "choose a card to exhaust/discard" prompts. |
| `combat_confirm_selection` | _(none)_ | Confirm the hand card selection. |

### Rewards (`rewards`)

| Action | Parameters | When to Use |
|---|---|---|
| `claim_reward` | `index`: int | Claim a reward. Card rewards open the `card_reward` screen. |
| `proceed` | _(none)_ | Leave the rewards screen. |

### Card Reward (`card_reward`)

| Action | Parameters | When to Use |
|---|---|---|
| `select_card_reward` | `card_index`: int | Pick a card to add to deck. |
| `skip_card_reward` | _(none)_ | Skip the card reward (if allowed). |

### Map (`map`)

`map.boss` includes the upcoming boss coordinate plus stable `id` and readable `name` fields when the run map exposes boss identity. `map.bosses` contains all boss entries for maps with more than one boss.

`map.point_history` lists the current act's visited points with the rooms they resolved into — the only place a `?` reports what it actually became. The top-level `act` block carries the act's pre-rolled encounter and event queues, boss identity, and consumed counters, so a client can name every fight or event behind a map node; `run.visited_event_ids` and `profile.number_of_runs` are the extra inputs needed to replay the game's event skip and its first-run `?` override.

`profile.first_run_ironclad_present` reports whether any party Ironclad has zero completed runs, using each player's own unlock state. Lasting Candy eligibility reads this fact; multiplayer `profile.number_of_runs` is the shared maximum and cannot substitute for it.

Every entry in `map.nodes` includes a live `draw_position` in the documented
`map.drawing_coordinate_space`. These positions include the map's random visual
jitter. Existing strokes are deliberately excluded from game state; use
`GET /api/v1/mapdrawings`, which returns strokes grouped by player plus the same
live node anchors.

| Action | Parameters | When to Use |
|---|---|---|
| `choose_map_node` | `index`: int | Travel to a node from `next_options`. Empty (and rejected) while the current room is unfinished or a travel is already resolving — see `map.travel_enabled` / `map.travel_in_flight`. |
| `map_draw` | `strokes`: array | Add native drawing/eraser polylines. Points may be normalized `{x,y}` values or live node references `{col,row}`. Saved and broadcast in multiplayer. |
| `map_clear_drawings` | _(none)_ | Clear only the local player's drawings; broadcast reliably in multiplayer. |

### Event (`event`)

| Action | Parameters | When to Use |
|---|---|---|
| `choose_event_option` | `index`: int | Choose an event option by index from state. Also used for "Proceed" options. Locked options error; so do options that are already `was_chosen`, not `is_enabled`, or picked while a room transition is resolving — poll for the next state rather than retrying. |
| `advance_dialogue` | _(none)_ | Click through Ancient dialogue until `in_dialogue` is false. |

### Rest Site (`rest_site`)

| Action | Parameters | When to Use |
|---|---|---|
| `choose_rest_option` | `index`: int | Choose rest, smith, or other option. |
| `proceed` | _(none)_ | Leave the rest site. |

### Shop (`shop`)

Card entries report `is_upgraded`, `enchantment`, and `enchantment_state` alongside
their card text and costs. These describe the offered card after relic effects;
refresh the state after a purchase because those effects can update the inventory.

| Action | Parameters | When to Use |
|---|---|---|
| `shop_open` | _(none)_ | Open the inventory. State queries never open it automatically. |
| `shop_purchase` | `index`: int | Buy an item by its index after opening the inventory. Must be stocked and affordable. |
| `proceed` | _(none)_ | Leave the shop. |

### Treasure (`treasure`)

| Action | Parameters | When to Use |
|---|---|---|
| `claim_treasure_relic` | `index`: int | Claim a relic from the opened chest. |
| `proceed` | _(none)_ | Leave the treasure room. |

### Card Selection Overlay (`card_select`)

In combat, the payload includes the full top-level `battle` snapshot. The overlay also reports `selection_effect`,
`selection_surface`, `source_pile`, origin metadata, selection bounds, and a stable `combat_card_id` on cards. Clients
can therefore model the actual continuation (move, exhaust, transform, copy, retain, and so on) instead of inferring
it from localized prompt text. Unknown continuations are reported as `origin_specific`.

| Action | Parameters | When to Use |
|---|---|---|
| `select_card` | `index`: int | Grid screens: toggle card selection. Choose-a-card: pick immediately. |
| `confirm_selection` | _(none)_ | Confirm (for grid screens with preview). Not needed for choose-a-card. |
| `cancel_selection` | _(none)_ | Cancel preview, skip (choose-a-card), or close screen. |

### Bundle Selection Overlay (`bundle_select`)

| Action | Parameters | When to Use |
|---|---|---|
| `select_bundle` | `index`: int | Open a bundle preview. |
| `confirm_bundle_selection` | _(none)_ | Confirm the previewed bundle. |
| `cancel_bundle_selection` | _(none)_ | Cancel the bundle preview. |

### Relic Selection Overlay (`relic_select`)

| Action | Parameters | When to Use |
|---|---|---|
| `select_relic` | `index`: int | Pick a relic (immediate). |
| `skip_relic_selection` | _(none)_ | Skip the relic choice. |

### Crystal Sphere (`crystal_sphere`)

| Action | Parameters | When to Use |
|---|---|---|
| `crystal_sphere_set_tool` | `tool`: `"big"` or `"small"` | Switch divination tool. |
| `crystal_sphere_click_cell` | `x`: int, `y`: int | Reveal a cell. |
| `crystal_sphere_proceed` | _(none)_ | Finish the minigame. |

## Multiplayer Additions

`GET /api/v1/multiplayer?detail=full` expands only the top-level `players`
array. Each entry adds `slot_index`, string `net_id`, locale-independent
`character_id`, master `deck`, `relics`, `potions`, `max_potion_slots`,
persistent `status`, and player RNG. Nested room-local player lists stay compact.
The default `detail=summary` retains the normal low-latency response.

`POST /api/v1/multiplayer` supports all singleplayer actions plus:

| Action | Parameters | When to Use |
|---|---|---|
| `end_turn` | _(none)_ | Vote to end turn. Turn ends when all players vote. |
| `undo_end_turn` | _(none)_ | Retract end-turn vote (before all players committed). |

MP battle state additionally exposes the full combat history for ALL players
(lockstep sync makes remote plays visible locally):

- `battle.card_plays` — every card play this combat: `index` (stable
  per-combat sequence for polling dedup), `round`, `player`, `is_local`,
  `card_id`, `card_name`, `target`.
- `battle.player_damage` — per player: `by_round` (unblocked HP damage dealt
  to enemies per round, index 0 = round 1) and `total`.


### Fixed card returns and card object identity

Mutable cards include `card_object_id`, an opaque positive integer stable for that physical object during the mod session. This is separate from the shifting `deck_card_index` and is not an action target. Card references in power `runtime` also include `deck_version`: the complete saved master card or `null`. For Swipe, the removed combat face and its master can have different upgrades or saved properties.

`battle.special_card_rewards` lists pending local-player fixed-card rewards, including cards returned when Hopper dies. Each entry has `type: "special_card"`, `card_reference` (the master's `card_object_id`), `card` (the full master snapshot), and `encounter_source`. Reward-screen items of type `special_card` expose the same fields. A returned card remains outside the deck until `claim_reward` succeeds; repeated entries can refer to the same physical card. This list survives the dead enemy's power cleanup. An empty list means no pending fixed-card rewards.
