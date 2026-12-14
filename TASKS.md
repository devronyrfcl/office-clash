# Office Clash — completion plan

Updated 2026-11-30. The user reports that the two-phone Quick Match test is complete. This is the working task list; `README.md` contains the earlier design and some details there are now out of date. The immediate goal is to finish a stable, playable first release quickly. The user is using **PlayFab legacy** economy, leaderboards and CloudScript on the free tier; do not silently switch these features to Economy v2 or Azure Functions.

Legend: `[x]` implemented and the specific check noted has passed; `[ ]` unfinished, unverified, or needs a decision. A checked implementation is not a claim that it is production-ready on phones. Dashboard deployment status is not assumed from local code.

## What to do next — in order

1. **Completed — two-phone Quick Match:** the user reports the sign-in, matchmaking, Office, combat, results and return flow has been tested on two phones. Confirm device/OS details when needed; keep investigating any issues found.
2. **Deferred at the user’s request — 10-character stability:** return later to bot tuning, spawn points, grabbing, chair pushing, health bars, aiming and host/client performance.
3. **Next — finish the match-to-lobby loop:** reliable disconnects, clear results, trusted progression/stat writes and rewards. Test against a real PlayFab test title/account.
4. **Finish playing with friends:** named custom rooms, 100 Gold creation fee, invitation delivery and accept/decline, room roster, host start and synchronized settings.
5. **Finish lobby systems and security:** account recovery, leaderboard/stat data, mission claims, daily reward reliability, CloudScript deployment and API permissions.
6. **Polish and ship:** mobile controls/camera/safe areas, audio and visuals, performance, store setup and closed tests. Defer extra modes and optional monetization until the first mode is solid.

## 1. Project foundation and device builds

- [x] `Assets/Scenes/MainMenu.unity` and `Assets/Scenes/Office.unity` are enabled in Build Settings, in that order.
- [x] Office has 10 player `SpawnPoint` objects and item spawn points. Their collision clearance and height have not been verified on devices.
- [ ] Save/reload current Unity scenes and verify prefab references; preserve the user's uncommitted and untracked work. Do not reset or clean the working tree.
- [ ] Choose/confirm final bundle ID, game name, version and signing configuration for Android/iOS.
- [ ] Configure and verify Android build settings: IL2CPP, ARM64, orientation, minimum supported OS and mobile quality.
- [x] Two-phone Quick Match test completed, as reported by the user. Device/OS details and any issues found have not been recorded.
- [ ] Verify Android build settings and inspect device logs for startup/network failures; record devices and OS versions used.
- [ ] Produce an iOS device build using the available Apple developer account, signing certificate and provisioning profile; run it on a phone and prepare internal TestFlight distribution.
- [ ] Add a reliable out-of-bounds volume. Current player code handles falling below a Y threshold; validate damage/respawn and that a player cannot get stuck outside the map.
- [ ] Remove or repurpose unused assets and development test helpers only after verifying they are not needed.

## 2. Core match and networking

- [x] Reduce current matches to five total participants across all maps: update menu/map runner settings, Fusion default capacity, bot-fill clamp and custom-room roster slots. Quick Match uses a new five-player lobby pool to avoid older ten-player sessions. A solo filled match targets one human plus four bots. Saved settings and five visible custom-room slots verified in Edit mode; live matchmaking remains unverified.
- [x] Fusion Quick Match creates or joins a session; the host waits up to 20 seconds or until 10 humans join, fills empty slots with bots and loads Office. A local desktop test reached Playing with two human clients and eight bots; a solo test reached Office with nine bots.
- [x] A scene loading overlay is wired to Fusion scene-load progress; the waiting popup has Cancel. A temporary match result and automatic menu return exist. A local give-up/bot-win test reached the result and returned the editor client to MainMenu.
- [x] MainMenu → matchmaking → loading → Office → combat → result → MainMenu tested on two phones, as reported by the user. Specific host/client and account details have not been recorded.
- [ ] Verify both host and client return without stale runners or duplicate players; test with real accounts and record device details if not already covered.
- [ ] Verify the host and clients see the same player count and match-start countdown; late join, full room, slow load, cancel and retry. Current displayed wait is a local estimate and can differ for later joiners.
- [ ] Test all 10 human slots, distinct spawn points, respawns, item spawning, eliminated-player cleanup and no joining after a round starts.
- [x] Implement a shared session recovery path for connection failure, host departure/migration, cloud disconnect, unexpected shutdown and connection/loading timeouts. Tear down the old runner, invalidate pending matchmaking, clear loading/touch/pause state and return to MainMenu with Lobby enabled and a reason-specific Popup_Notify message. Intentional Cancel/Leave and normal match returns suppress disconnect errors. Scripts compiled; Edit-mode message, callback suppression and notification reference checks passed.
- [ ] Verify session recovery on two devices: host quit during waiting/loading/gameplay, network loss on host/client, background/resume, repeated callbacks, retry after returning, and normal Cancel/Leave/results without false errors. No Play-mode or live network interruption test was run for this change.
- [ ] Finish the result screen design and verify the return path. A return-to-lobby button and countdown are implemented; the host waits for clients. Standard matches have a three-minute timeout and surviving placements use remaining health. No new match test has been run.
- [ ] Decide and implement rules for rounds that stall: match duration, tie/draw, abandoned match and any shrinking-zone mechanic. Do not mark optional map hazards as complete.
- [ ] Authenticate Fusion players using PlayFab/Photon custom authentication and verify identity on the host; do not trust a client-supplied player ID or match result.
- [ ] Enable and test Photon custom authentication on devices and verify player identity on the host. PlayFab's Photon add-on is installed, and an editor test using a PlayFab token successfully joined Fusion and loaded Office with 10 players/bots. The setting is still disabled in the saved MainMenu scene. Custom rooms and invitations still need implementation.

## 3. Combat, physics, controls and AI

- [x] Adapt FeelWheel's smoke/rock particles and animated ground dust into a reusable character prefab with Feel start/stop feedbacks. Attach to all six network characters and drive visuals from grounded replicated movement for local players, remote players and bots; stop on airborne/knockdown/elimination states. Prefab bindings, animations, shader support and absence of added physics/demo audio passed Edit-mode checks. Runtime appearance and performance still need device verification.
- [x] Replace the uniform hit flash with a damage-scaled red material blink for players and bots, driven by replicated host damage. Heavier hits become deeper/brighter red and pulse longer; character textures and original shared materials are preserved and restored. All six character prefabs passed Edit-mode intensity and restoration checks; live multiplayer appearance remains unverified.
- [x] Implement single-use boxing gloves using the Boxing Gloves FBX: three fixed pickups in Office, Corporate Area and Apartment; Grab equips both hands, L/R punches, and Grab followed by L/R throws an opponent. Punches deal 25 damage and throws 40; misses, cancelled grabs and the three-second hold timeout consume the use. Six character prefabs and scene network objects passed Edit-mode configuration checks. Runtime physics and two-device checks remain unverified; no Play-mode test was run at the user's request.
- [x] Networked health, damage, knockdown, get-up, elimination, last-player-standing and spectating exist. Host-side and limited desktop tests have run; full phone/network testing remains.
- [x] Two hand slots, two pockets, grab/drop, L/R throw, charge/aim preview and respawning items are implemented; the pocket buttons are intended at the bottom of the HUD.
- [x] Aim assist is configured for a **10° half-angle** (10° left/right) and 18-unit range. It locks the closest eligible player when charging begins; manual drag aim takes precedence. The latest lock logic needs gameplay validation.
- [x] Local health HUD and other-player/bot world-space health bars with numeric values exist. The user selected `Slider_Icon05` for the local health bar. Verify the current saved scene and UI in play mode.
- [x] Quick Match bots use the player prefab, seek nearby items, grab/throw, pursue and can shove; thrown-item damage tracks the bot object. Bots can win. Local tests showed bots carrying items and damage occurring.
- [x] Bake and save NavMesh navigation for Office, Corporate Area and Apartment; connect all ten spawn points per map. Replace straight-line bot movement with physics-driven path steering, reachable loot/target selection, line-of-sight throws, boxing pickup/use, spacing, stuck recovery and stationary movable-prop carving. Correct bot movement encoding to match the ragdoll motor. Fix the reported runtime constructor exception by initializing native NavMeshPath objects in Awake and before queries. Actual BotNavigation components passed 90 spawn-route queries per map, including lazy initialization before Awake and repeated direct initialization, in Edit mode. Live combat, dynamic carving and device/network performance still need Play-mode/device verification.
- [ ] Run 10-character bot/human matches on target phones; measure host frame rate, network traffic and heat, then optimize ragdolls, physics and rendering.
- [ ] Verify repeat jumping only after landing, for host and client; test floors, platforms, knocked-down state and edge cases.
- [ ] Tune and test large-item grip inertia and player sliding, grab/drop/throw, self-collision handling, held-item visual syncing and knockdown drops. Held props currently ignore the carrier to prevent self-propulsion.
- [ ] Verify chair pushing/impact damage, low-friction movement, push button visibility and both clients' view. The plant remains a physics prop; the Push button is restricted to chairs.
- [ ] Verify L/R held-item artwork, pockets, tap/hold/release, drag aim, closest-target lock and no lock outside 10°, on small and large touch screens.
- [ ] Tune Cinemachine mobile framing, camera follow, safe-area/notches and UI scaling. Test spectating and NEXT with human and bot targets.
- [ ] Decide whether sprint, tackle, healing/power-ups and a shrinking office are required for the first release; implement only the selected scope.

## 4. Accounts, profiles, social and custom games

- [x] PlayFab SDK and email signup/login flows are in the project; remembered login and initial title animations exist. Live end-to-end status and platform credential storage must be verified.
- [x] Forgot Password button requests a PlayFab account recovery email using the entered login email; the scene reference is connected. Actual email delivery and any title email configuration have not been verified.
- [ ] Test signup, email verification/recovery where supported, duplicate names, invalid input, sign-out, remembered login, failed auto-login and app restart on Android and iOS.
- [ ] Test player profile details, avatars and 50-Gold display-name change with live test accounts, including errors, duplicate names, balance changes and network failures. Verify deployed legacy CloudScript revision.
- [ ] Verify character purchases, selected-character persistence and multiplayer ownership enforcement with disposable test accounts. Knight is free; the other five are catalog items priced at 500/750/1000/1250/1500 Gold. The Characters legacy catalog and CloudScript revision 17 are live; the Unity UI, live catalog prices and insufficient-funds path were checked without spending Gold. Purchase transaction success and recovery after an interrupted purchase remain unverified. The host currently trusts a character index sent by clients; this is not anti-cheat enforcement.
- [x] Friends UI can add/list/remove through PlayFab's legacy friends list and view profile data; its relationship is one-way and does not currently use friend-request approval.
- [ ] Test friends and profile reads with two live accounts. Match stats are not yet populated by a trusted match system.
- [ ] Finish and test friend invitations with two live accounts. Draft CloudScript and Unity code send, poll, expire and dismiss invitations and attempt a region-specific room join; test duplicates, offline players, closed/full rooms, cancellation, and service errors. The handlers are not deployed and the feature is disabled.
- [ ] Finish and test private custom room creation/join, host controls and roster. An editor host test created a closed room and started Office with nine bots. Roster name/avatar data is cosmetic and client-supplied; validate two real clients, departures and host loss. Only Office is selectable.
- [ ] Harden and deploy the 100-Gold room fee. Draft code uses an operation lock and flags ambiguous transactions, but legacy calls are not atomic; concurrent spending, app/device changes, payment reconciliation, refunds and deliberate bypass need resolution. PlayFab revision 16 is saved as a draft; revision 15 is live and custom matches are disabled. Revision 16 was briefly live during upload and revision 15 was restored immediately. Revision 16's fee also requires Internal Title Data `CustomMatchPaymentsEnabled=true` and defaults to disabled.
- [ ] Test the custom match bot toggle and 3/5/10-minute timer with two clients. On timeout, highest remaining health wins; equal highest health is a draw. The host controls start; a solo editor test confirmed 3-minute configuration and bot spawning.
- [ ] Decide whether guest accounts, account linking, Apple/Google sign-in, chat, blocking/reporting and clan features are in first-release scope. Campaign and Clan missions are currently locked.

## 5. Progression, missions, rewards and leaderboard

- [x] Lobby UI reads legacy Gold (`GD`), Diamonds (`DM`), display name, level, XP and energy. Legacy CloudScript contains level/XP and energy regeneration logic.
- [x] Daily login calendar uses UTC calendar dates and shows once per day; the current repeating rewards are 100 Gold, 5 Diamonds and 10 Energy. Claim code and Collect UI exist and were checked with mocks, not confirmed live.
- [ ] Complete and deploy the pending legacy CloudScript handlers. Dashboard inspection confirmed revision 17 is live, with `GD` Gold (1,000 starting balance), `DM` Diamond (10 starting balance), the Characters catalog, and legacy leaderboards `Wins` and `Wins_BD`. Revision 16 contains disabled draft custom-room handlers; match statistics still need a trusted source.
- [ ] Make XP awards, energy spending, match rewards, wins, eliminations and damage come from trusted match results. Handle bot/human attribution and prevent duplicate rewards or fabricated match results.
- [ ] Implement the approved match reward balance when trusted settlement is available: 100 Gold and 50 XP for participation, plus 100 Gold and 50 XP for a win. No match rewards are currently granted. Draft handler and dedicated-server-only reporter are prepared; the result UI reads confirmed reward status. Dedicated server hosting and startup, verified Photon-to-PlayFab identity, PlayFab statistics configuration, CloudScript deployment, reconciliation and live verification remain outstanding. Player-hosted matches do not grant rewards.
- [ ] Finish daily mission completion and reward claims for Gold, Diamonds and Energy only. Current daily match/win tracking and mission claims are not fully implemented; Campaign/Clan stay visibly locked.
- [ ] Finish and test the legacy leaderboard against real match results and two accounts, including zero-stat players, ranking, profile display and country availability/privacy.
- [ ] Replace or harden the daily claim's shared-group lock prototype: investigate/resolve uncertain claims, concurrent energy updates, recovery and accumulated locks; verify API access policy and real PlayFab behavior. Current code is not exactly-once or production-ready.
- [ ] Test daily calendar date/month/leap-year rollover, one claim/day, missed days, energy-cap handling, duplicate requests, offline errors and retries on a test account.
- [ ] Review and enforce PlayFab API access rules for currency/statistics and shared group creation without blocking required client calls. Confirm dashboard changes rather than assuming they were deployed.
- [ ] Check progression balancing (starting level, growing XP target, energy maximum and recharge) and ensure the lobby refreshes after changes.

## 6. Menus, settings and audio

- [x] Main menu, sign-in/signup, floating documents, profile, settings, notice, missions, ranking, daily reward and friends screens exist using GUI Pro-CasualGame.
- [x] Pause button opens a local overlay; the network match continues. Continue, Settings and confirmed Give Up are wired. Test across host/client and scene transitions.
- [x] Music/SFX volume sliders and audio manager exist; the 570-clip Hyper Casual Voice and SFX pack is imported. Verify actual source/mixer routing and saved volume across both scenes and device restarts.
- [ ] Assign approved menu/game music and connect useful SFX/voices to UI, grab, throw, impact, knockdown, elimination, countdown and win/loss. Test mute/volume and avoid multiple AudioManagers/listeners.
- [ ] Test all menu and popup open/close paths, loading/errors, button hit areas, scroll views, back/Escape, account-specific data, missing data, and save any pending scene changes.
- [ ] Verify notice content from Primary Title Data keys `NoticeTitle` and `NoticeBody`, including no notice, updates and network failure.
- [ ] Finish only the settings intended for release: sound, music, vibration, language, graphics/camera as selected; disable or explain controls without functionality.

## 7. Security, release and operations

- [ ] Rotate any webhook or other credential exposed in past chat/history; move secrets out of client-accessible files and restrict logging of sensitive data.
- [ ] Audit authoritative damage, currency, stats and matchmaking; validate PlayFab identity through Photon and protect private room/session access.
- [ ] Decide host vs dedicated-server deployment. The earlier design targets Fusion dedicated servers for launch; estimate hosting cost/scale, prove headless build and deployment if retained, and handle host loss for any client-hosted testing.
- [ ] Add analytics, crash/error reporting and a support process; avoid collecting unnecessary personal data.
- [ ] Test Android and iOS performance, memory, battery, heat, reconnects and backgrounding across target devices; fix blockers before public release.
- [ ] Run internal then closed tests, triage crashes and balance reports, and verify full player journeys with fresh accounts.
- [ ] Prepare app store listings, icons, screenshots, privacy policy, account deletion, age rating, data disclosures and other applicable platform requirements; verify current requirements at release time.
- [ ] Plan rollout, monitor backend costs/limits, create backups and rollback procedures, then soft launch before wider release.

## 8. Later or scope decisions

These were discussed in the earlier design but are not prerequisites unless the user chooses them for the first release:

- [ ] Extra modes: team battle, knockout race or survival; additional maps such as Rooftop, server room and break room.
- [ ] Office-worker character model/rig, varied appearances, cosmetic loadouts, extra props and map art.
- [ ] Cosmetics catalog/store, premium purchases, receipt validation and rewarded ads; choose monetization and economy architecture deliberately rather than switching the current legacy implementation implicitly.
- [ ] Clan, campaign/challenges, gamepad support, advanced bot navigation, ragdoll LOD, more VFX, haptics and other polish.
