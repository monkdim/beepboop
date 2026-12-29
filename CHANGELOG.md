# Changes

## 1.0.108.0

- Samurai checks the distance to the enemy's hitbox before switching to Enpi. Moving back into melee immediately drops the ranged suggestion.
- A target swap or a brief gap in the combo display can no longer send an active single-target combo straight back to Hakaze or Gyofu. The last weaponskill sent to the game can bridge one missing step. Live combo information takes priority.
- Level sync stops a higher-level opener from holding back learned attacks. Samurai recordings now include hitbox distance and the game's range check.
- Sage Setup lists all 16 actions by name and purpose. Suggested controller positions are still available in a separate dropdown.

## 1.0.107.0

- Sage has an optional **16-button controller layout** under `/otp` → Setup. The guide keeps Icarus and Sprint on the main bar. The original layout is still the default.
- Diagnosis and Prognosis get dedicated shield sequences. Direct heals can refill with Rhizomata. Soteria can assign Kardia once and then boost the same partner. Pneuma pairs with Zoe and Egeiro pairs with Swiftcast. Each step takes one press.
- Both Sage damage buttons can open with Eukrasia and Toxikon II, then apply the matching damage-over-time spell. Phlegma, Psyche and refreshes use an estimated buff window from seconds 5–25 every two minutes.
- Pneuma stays available for healing unless you enable the separate AoE option. That option checks for another nearby enemy in line with the target. Single-target DPS leaves Pneuma alone.

## 1.0.106.0

- Sage and Scholar now have four healing buttons alongside both damage rotations. Open `/otp` → Setup to see your hotbar actions. Direct heals prefer available abilities. Regen buttons wait on cooldown. Shields, raises and planned mitigation stay manual.
- Sage uses Addersgall before Diagnosis or Prognosis. If Eukrasia is prepared, neither fallback can spend your shield. Soteria boosts your selected Kardia partner and Physis handles group regen. Damage uses Toxikon with Addersting while moving or against packs.
- Scholar uses Lustrate before Physick. Group burst tries Fey Blessing and Indomitability, then Emergency Tactics followed by a converted group heal on the next press. The button waits if the conversion cannot finish in time. The regen buttons protect an active Fey Union.
- Both Scholar damage buttons spend Aetherflow freely on Energy Drain and refill when empty in combat. The last stack can go to damage. Both jobs use single-target damage on a lone selected enemy and can still use point-blank AoE in a pack without a selected enemy.

## 1.0.105.0

- The level 100 Samurai opener retries Senei, Zanshin and Shoha if a cast leaves too little room to weave. Your weave limits and the next weaponskill still take priority.
- Both Samurai buttons plan for party buffs five seconds into each two-minute cycle. They save Kenki for Senei or Guren and Zanshin, and time Tendo, Ogi and their follow-ups around that delay. This uses the pull timer, so late party buffs can still miss.
- At level 100, the slower single-target rotation can spend a spare Meikyo after the main burst when the next minute is covered. Levels 50–75 still use one charge.

## 1.0.104.0

- Samurai's single-target and AoE buttons now aim for one Meikyo Shisui during the first 20 seconds of each combat minute. They finish the current combo and wait for a safe weave. The scripted level 100 opener retains both uses.
- Levels 50–75 use one charge. From 76 onward, an extra charge stays available for the next burst. Switching buttons or using Meikyo manually counts toward the same window.
- Meikyo can take a weave ahead of Zanshin. When finishing a combo would open that weave, Ogi Namikiri can wait unless its timer is running low.
- Each minute starts from the original pull time. If a charge is late, both buttons retry during the window. If the entire window passes, they save it for the next minute. Samurai recordings now include elapsed combat time.

## 1.0.103.0

- Both Samurai buttons can weave Meikyo Shisui after a completed combo even while the combo timer is counting down. Meikyo gets the opening before Senei or Guren, which can also weave during a combo.
- Finish any combo already underway and keep any remaining Meikyo stacks or unspent Tendo. Single target favors missing Gekko and Kasha stamps during Meikyo. AoE still works without a selected target in a pack.
- Samurai recordings now show combo timing, Sen, Kenki and the game's Meikyo readiness and charge count.

## 1.0.102.0

- Samurai's AoE button now uses a nearby eligible enemy for its targeted damage attacks when no valid enemy is selected, including Guren, Shoha, Zanshin and Namikiri/Iaijutsu follow-ups. Each attack is checked against the actual recipient and rechecked at the press.
- Nearby enemies keep the AoE cooldown priorities active without a selected target. A selected enemy retains priority; fallback aiming does not change the selected target.
- Manual abilities, movement actions and the single-target button retain their normal targeting. Dancer keeps its existing fallback behavior.

## 1.0.101.0

- Samurai: level-aware combo branches, Meikyo finisher use and reuse, lower-level Kenki spender fallbacks, AoE Shoha/Namikiri, and Sen carryover recovery.
- AoE uses the learned single-target combo before Fuga, and builds Ka at levels 40–44 before Oka unlocks. Ikishoten avoids AoE Kenki overflow; Enpi is reachable when out of melee range.

## 1.0.100.0

- Extend Dancer's AoE target fallback to all its enemy-targeted damage actions: Fan Dances I/III/IV, Saber Dance, Starfall Dance, Last Dance, Dance of the Dawn, and single-target combo actions used at low levels.
- Targetless AoE priorities can spend the corresponding procs and Esprit instead of holding them. Readiness and the button press both query the specific action against nearby eligible enemies within Windmill range.
- A selected enemy keeps priority. The fallback does not change the player's selected target. Manual actions, partner selection and the single-target button keep their existing targeting.

## 1.0.99.0

- Dancer's AoE button can aim Fan Dance I at the nearest living, targetable hostile within Windmill range when no valid enemy is selected. A selected enemy takes priority, and the player's selected target is not changed.
- Both readiness and the actual button press use the fallback recipient. The recipient is checked again at the press; no extra action or automatic button press is generated.
- The fallback is limited to the armed PvE Dancer AoE button. Manual Fan Dance, single-target buttons, other jobs and PvP retain their existing targeting.

## 1.0.98.0

- Fix Dancer's self-centered AoE rules stalling on selected-target downtime while enemies are nearby. Windmill, Bladeshower and unlocked procs advance without an enemy selected during combat.
- Below level 50 the AoE button uses Fan Dance I with a selected enemy; from level 50 Fan Dance II works without a selected enemy. Before Windmill unlocks, the AoE button uses the learned single-target combo.
- Single-target fallback now requires a selected hostile target, allowing self-centered AoE to continue against a lone enemy when no target is selected.
- Dancer recordings include combo state, selected-target flags, and readiness checks for learned AoE and feather actions.

## 1.0.97.0

- Dancer's Cascade and Windmill buttons cover damage rotations at levels 60–100, including full Standard and Technical dances, Devilment, Flourish, Fan Dances, Saber Dance, Tillana, Starfall Dance, Last Dance, Finishing Move, and Dance of the Dawn as they unlock.
- Devilment follows Technical Finish from level 70. Below 70 it runs independently, and feathers are spent under Devilment rather than waiting for an unavailable Technical buff.
- Dances verify completed steps and use the game's finish form. Damage weaves cannot interrupt a dance. Both buttons support two weaves when they fit; globals-only remains respected.
- Spend Esprit before Tillana would overflow it, pool between bursts, protect Fan Dance procs from being overwritten, and spend Last Dance before generating its replacement.
- AoE enemy counting uses Windmill's five-yalm radius around the player. Dance Partner, movement, healing, mitigation and utility remain manual.
- Dancer recordings include feathers, Esprit and dance progress for live verification.

## 1.0.88.0

- Gunbreaker uses Bloodfest during No Mercy when its cartridges fit, instead of waiting for an empty magazine. This lets the Reign chain start sooner in repeat bursts.
- Gunbreaker respects Bloodfest's temporary cartridge capacity when deciding whether to spend to avoid overflow.
- The Gunbreaker opener prompts for the optional tincture alongside No Mercy, before the first burst weaponskill.

## 1.0.87.0

- Ninja's area button stops botching its own mudras. The opening mudra is forced to Chi by the button, but the second one read the enemy count on its own, so below three targets it answered Chi again and the game turned the pair into Rabbit Medium - every ninjutsu the area button started, which is most of a dungeon pull once the pack thins. Whichever button opened the sequence now finishes it, and the single-target button is guarded the same way against a pack gathering mid-sequence.
- Bard holds a song for its full run instead of burning two in one weave window. All three cooldowns are independent, so the moment two were up the list offered one and then the other six tenths of a second later; a recorded pull spent Mage's Ballad for a single global and then had no song at all from 01:07 to 02:02. The song that is playing now decides the hand-off, at the 3 seconds The Balance gives. Army's Paeon should be cut shorter still, at 12-10, and is not yet: that needs to know which song the gauge's id stands for, so the recorded log now prints it.
- Bard's recorded log carries a gauge line: song id and timer, repertoire, soul voice and coda.
- An opener weave whose own recast is still turning is stepped over however little is left on it. The same Bard pull read "step 16 of 21, gave up: step 16 (Empyreal Arrow) was not usable (#582)" and threw away six steps over about 1.6 seconds.
- Gunbreaker puts Double Down and Sonic Break ahead of starting a fresh Gnashing Fang. Gnashing Fang only needed a cartridge to exist, which is true on nearly every global in No Mercy, so it took both charges and six of the eight globals in the first window while the thousand-potency Double Down sat unused and Sonic Break landed 3.4 seconds after the window closed. In filler it now waits for a capped charge or for No Mercy within 7 seconds.
- Gunbreaker has The Balance's opener. There was none, and the list opened with No Mercy on the second global against an empty magazine.
- Trajectory is no longer offered as damage. It has no potency line at all - it is the gap closer - and it was spending four of the most contested weave slots in the rotation, adding enmity and dragging the tank onto the boss each time.

## 1.0.86.0

- Summoner's two buttons follow demi-summon and primal phases, including elemental attacks and Ifrit's follow-ups.
- White Mage, Scholar, Astrologian and Sage now have single-target and AoE damage buttons.
- Astrologian's two buttons draw and play targeted cards with role-based recipients and eligible backups. Manual healing and card buttons are unchanged.

## 1.0.85.0

- Viper, Ninja and Beastmaster get the second weave their follow-ups need again. 1.0.83.0 made a job's weave minimum advisory, so on the default single-weave setting half of every Twinfang/Twinblood pair was dropped and the rotation read as the main combo and nothing else. "Globals only" still overrides every job, as it always did.
- A recorded log now says when the plugin was switched off, instead of listing every id on the bar as unrecognised. The suggestions are worked out whether or not the master switch is on, so a switched-off pull used to record a healthy-looking log in which not one press was the plugin's - and the footer blamed a level sync for it.

## 1.0.84.0

- Opener follow-ups wait through their existing 750 ms settling period before a missing prerequisite is treated as missing setup.
- Each step gets its own grace period, including Viper's Twinfang Bite and Twinblood Bite after Hunter's Coil.
- Missing prerequisites are not judged while a cast is in flight. Genuinely missing setup still lets the opener continue after settling, and long cooldowns can still be skipped immediately.
- Viper regression checks cover delayed updates, sequential follow-ups, persistent missing prerequisites, casting, the one-weave limit, and unsafe weave windows.
- The welcome screen describes the opener fix.

## 1.0.83.0

- Rotation settings apply to the running session without changing jobs or restarting.
- None, One and Two are input ceilings on every job. Viper no longer raises One to Two.
- None uses the normal global rotation instead of asking for pre-pull opener abilities.
- Settings changes clear held suggestions without forgetting weaves already used.
- Switching the opener off/on, or crossing into/out of globals-only mode, during combat leaves the normal rotation in charge until the next pull.
- A welcome screen explains changes after installation or an update. Once dismissed, it stays closed for that version. It waits until you are logged in and outside combat.
- Use `/otp changelog` to read the welcome screen again.
- A waving robot, peach and mint accents, and rounded update cards give the welcome screen a friendlier look. The robot is drawn directly in the UI, with no external image files.

One weave on Viper may leave some follow-up attacks unused. Choose Two only if comfortable.
