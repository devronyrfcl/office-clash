# Repository Guidelines

## Project Structure & Module Organization

Office Clash is a Unity mobile multiplayer game using Photon Fusion and PlayFab. Gameplay and UI code lives in `Assets/Scripts/`, grouped by feature (`Network/`, `Items/`, `UI/`, and others). Editor utilities are in `Assets/Editor/`; scenes are in `Assets/Scenes/`, prefabs in `Assets/Prefab/`, and runtime-loaded assets in `Assets/Resources/`. Third-party SDKs and art packages also live under `Assets/`. PlayFab legacy CloudScript is in `Backend/PlayFab/`. Unity dependencies and project settings are tracked in `Packages/` and `ProjectSettings/`.

## Build, Test, and Development

- Open the repository in Unity Hub with editor **6000.5.7f1** (see `ProjectSettings/ProjectVersion.txt`). Open `Assets/Scenes/MainMenu.unity` and press Play to run locally.
- Use Unity's **Build Profiles** to build the enabled scenes; their order is recorded in `ProjectSettings/EditorBuildSettings.asset`.
- Run tests through **Window > General > Test Runner**, selecting Edit Mode or Play Mode as appropriate.
- For a Linux dedicated server, use **Office Clash > Build Linux Dedicated Server**. Read `Backend/PlayFab/TRUSTED_SERVER_SETUP.md` first for required modules and incomplete integration steps.

## Coding Style & Naming

Follow the surrounding code: use four-space indentation in C# and JavaScript, PascalCase for C# types and public members, and camelCase for local variables and JavaScript functions. Match C# filenames to their primary class, such as `MatchRewardRules.cs`. Keep feature code in its existing module and avoid modifying third-party packages unnecessarily. Preserve Unity `.meta` files when adding, moving, or deleting assets.

## Testing Guidelines

The Unity Test Framework is installed, but there is no established first-party automated test suite or coverage target. Add focused Edit Mode or Play Mode tests for behavior that warrants them; name test classes and files after the feature, for example `MatchRewardRulesTests.cs`. Also exercise affected scenes in Play mode, including multiplayer or device behavior when relevant, and report what was actually verified.

## Commits, Pull Requests & Configuration

Recent history favors short, descriptive, imperative subjects such as `Add playable Corporate Area and Apartment maps with menu selection`. Describe the change and validation in pull requests, link relevant issues, and include screenshots or video for visual changes. Do not commit credentials or secrets. Treat CloudScript deployment and trusted server configuration as separate operational steps; preserve existing live handlers and consult the backend setup guide.
