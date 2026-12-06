# Dedicated match server preparation

This project has an opt-in Fusion dedicated-server startup path. The normal player-hosted match flow remains the default. The server path and reward settlement are not deployed or verified.

## Current prerequisites

- PlayFab Multiplayer Servers must be enabled for this title before cloud hosting. Microsoft states that enabling it requires a payment method and applicable billing mode, even when evaluation capacity is available. Do not assume the title's free Core Services tier alone includes an operational server.
- Install Unity's Linux Build Support and Dedicated Server modules. The current editor reports that Linux Standalone support is not installed.
- Integrate the PlayFab Game Server SDK (GSDK) lifecycle and server allocation. The project does not currently contain the GSDK.
- Enforce and verify Photon custom authentication and confirm that Fusion's server-side player user ID is the authenticated PlayFab ID. Never trust the client-supplied character/roster token as proof of identity.
- Create an appropriate PlayFab server service account for Photon authentication. Its custom ID is supplied at runtime, and the code does not create the account.
- Review and configure the legacy statistics in the draft settlement handler, including their aggregation and daily reset policies. Review failure reconciliation before enabling rewards.

## Build

The editor menu `Office Clash > Build Linux Dedicated Server` is prepared but has not been run. It builds the Office scene first, followed by MainMenu, with the server API define. It requires the relevant Unity modules.

## Runtime configuration

The dedicated server code is compiled only for server builds and is activated with `OFFICE_CLASH_DEDICATED_SERVER=1`. Supply `OFFICE_CLASH_SERVER_CUSTOM_ID` securely for the service-account login. The server uses Photon custom authentication and joins the `OfficeQuickMatchV2` lobby.

Reward settlement is separately disabled unless `OFFICE_CLASH_TRUSTED_MATCH_REPORTING=1` and `OFFICE_CLASH_PHOTON_AUTH_ENFORCED=1` are set, and the PlayFab developer secret and settlement secret are provided as `OFFICE_CLASH_PLAYFAB_SECRET` and `OFFICE_CLASH_SETTLEMENT_SECRET`. These flags are declarations by the operator, not proof that Photon authentication is correctly configured. Keep secrets out of the project, builds, logs, and client devices.

The draft CloudScript requires the same settlement secret in PlayFab internal title data and `MatchRewardsEnabled=true`. It has not been deployed or tested against live PlayFab. Its legacy gold, progression, and statistics writes are separate operations; uncertain results retain locks and need an operator reconciliation process.

The optional `useDedicatedServer` setting in MainMenu forces client-only matchmaking and PlayFab authentication, avoiding fallback to a player-hosted session. It is off by default. Do not enable it until the server, region routing, authentication, and matchmaking have been verified.

## Remaining work

Implement GSDK allocation/heartbeat/shutdown, an allocation service and session/region routing, client and server authentication checks, durable settlement reconciliation and recovery, dashboard configuration, server deployment, and end-to-end verification. An initial opt-in Fusion server startup and 20-second roster/bot flow exist, but have not been compiled as a dedicated server or run. Do not claim rewards are connected until those steps are complete.
