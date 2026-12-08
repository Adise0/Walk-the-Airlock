# Development and builds

## Requirements

- Windows, with Git Bash to run the scripts in `Scripts/`.
- The Unity editor version in `ProjectSettings/ProjectVersion.txt`, installed through Unity Hub with these modules:
  - **Windows Build Support (Mono)**
  - **Windows Dedicated Server Build Support**
- Two build profiles, created once in **File > Build Profiles**:

  | Profile | Platform | Save as |
  |---|---|---|
  | Server | Windows Server | `Assets/Settings/Build Profiles/Server.asset` |
  | Client | Windows | `Assets/Settings/Build Profiles/Client.asset` |

  Each profile can have its own scene list and scripting defines. If a profile has no scene list of its own, it uses the one in Build Settings.

## Where builds go

The version comes from **Project Settings > Player > Version** (`x.y.z`). The name is the **Product Name** with spaces removed.

```
Builds/
  0.1.0/
    dev/
      Name-server/     dev server, rebuilt as you work
    Name-server/       release server
    Name-client/       release client
```

Dev builds only ever write to `dev/`, so they can't overwrite a finished release, even if you forget to bump the version.

## Day-to-day development

1. In a terminal at the project root, start the dev server supervisor and leave it running:

   ```bash
   Scripts/dev-server.sh
   ```

2. Work in the Unity editor and press **Play** as usual. Each time, the editor:
   - asks you to save any modified scenes. Builds use the scenes saved on disk; **Don't Save** builds without your unsaved changes, and **Cancel** cancels Play.
   - rebuilds the dev server if there isn't one for the current version, or if any asset, script, project setting or package has changed since the last build. Unity is busy while it builds.
   - has the supervisor start the server, or restart it after a rebuild, then enters Play mode.

   If nothing changed and the server is already running, Play starts immediately.

The terminal shows build progress, errors and the server's log. The server's log is also written to `Logs/dev-server.log`.

If a build fails, the editor stays out of Play mode and shows the errors in both the Unity console and the terminal. The dev server is stopped before each rebuild (Windows locks a running exe), so after a failed build no server runs until the next successful one.

### Options

| Command | What it does |
|---|---|
| `Scripts/dev-server.sh -v` | Also streams the editor's full log while a build runs |
| `Scripts/dev-server.sh -- -arg value` | Passes extra command-line arguments to the server |
| Ctrl+C in the terminal | Stops the supervisor and the server |

### Editor menu: Tools > Dev Server

- **Build Before Play** turns the whole Play hook on or off. It's saved per machine.
- **Rebuild Now** rebuilds the dev server and restarts it without entering Play mode.

If the supervisor isn't running, Play still rebuilds the server when needed, but no server starts. The Unity console warns you when this happens.

## Releasing a version

```bash
Scripts/release.sh            # build server + client for the current version, then bump the patch version
Scripts/release.sh -n         # build without bumping, e.g. to set a minor or major version yourself next
Scripts/release.sh --force    # rebuild a version that already has release builds (replaces them)
Scripts/release.sh -v         # also stream the full Unity log
```

A release:

1. Refuses to start if `Builds/x.y.z/` already has release builds, unless you pass `--force`.
2. Builds the server, then the client, both from a clean build cache.
3. Bumps the patch version in Player Settings (`0.1.0` → `0.1.1`), unless you pass `-n`. If either build fails, the version is left unchanged.

If the editor has the project open, the release runs inside it: finish compiling, exit Play mode and close any dialogs first. If the editor is closed, the release runs in batch mode and writes Unity's log to `Logs/release-unity.log`.

You can also release from **Tools > Build > Release (bump patch)** or **Release (keep version)** in the editor.

To change the minor or major version, edit **Project Settings > Player > Version** before you release (with `-n` if you've already set the version you want), or right after a release.

After a release, the next dev build goes to the new version's `dev/` folder. The clean release builds also clear the build cache, so that first dev build takes longer.

## Troubleshooting

- **"No build profile at …"**: create the profiles listed under Requirements, at those exact paths.
- **Server build fails straight away**: check that Windows Dedicated Server Build Support is installed for this editor version in Unity Hub.
- **"Unity editor not found"** (release in batch mode): set `UNITY_EXE=/c/path/to/Unity.exe` if the editor isn't installed in Unity Hub's default folder.
- **Play keeps rebuilding**: something keeps changing project files, such as a tool that writes into `Assets/` or `ProjectSettings/`. Run `Scripts/dev-server.sh -v` to see what the build logs.
