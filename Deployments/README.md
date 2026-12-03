# Yes Chef! deployments

## Windows x64

Download `YesChef-Windows-x64.zip`, extract the entire archive, and run `YesChef.exe`.

The build was produced with Unity 6000.3.19f1 from `Assets/Main.unity` using `YesChef.Editor.ProjectSetup.BuildWindows`.

Keep `YesChef.exe`, `UnityPlayer.dll`, and the `YesChef_Data` directory together after extraction.

## WebGL on GitHub Pages

The Unity browser edition keeps the original game and supports keyboard, gamepad,
and landscape touch. The WebGL template uses repository-relative asset paths and
Unity's decompression fallback, so Pages does not need custom compression headers.

### Automatic build and deployment

1. In **Settings → Pages**, set **Source** to **GitHub Actions**.
2. In **Settings → Secrets and variables → Actions**, configure GameCI's Unity
   activation secrets. For a Personal license, use `UNITY_LICENSE`, `UNITY_EMAIL`
   and `UNITY_PASSWORD`; for supported serial-based licensing, use
   `UNITY_SERIAL`, `UNITY_EMAIL`, and `UNITY_PASSWORD`. Follow the
   [GameCI activation guide](https://game.ci/docs/github/activation/) for the license
   type. Do not commit license files, credentials, or activation output.
3. Run **Yes Chef WebGL Pages** from `main` in Actions (future game changes to
   `main` run it automatically). Follow the deployment URL in the completed job.

### Build locally without storing Unity credentials in GitHub

Install Unity 6000.3.19f1 and its **Web Build Support** module through Unity Hub.
In an activated editor, choose **Yes Chef → Build WebGL for GitHub Pages**.
To publish without CI secrets, configure Pages to publish from a dedicated
branch, copy the *contents* of `Builds/WebGL/` to that branch's root,
including `index.html` and `Build/`, and add an empty `.nojekyll` file.
Do not publish the Windows zip as the browser build.

### Browser release checks

Open the deployed project URL, including its repository-name subpath, and verify:

- The loading overlay finishes without a network or WebGL error.
- Practice starts with repeatable two-item orders, no timer, and no saved score.
- A timed shift starts at 3:00 and preserves ordinary scoring and high scores.
- Prep and complete one order; pause, switch tabs, return to the menu, and replay.
- Rotate a phone to landscape and check independent move, sprint, and use touches.
- Full-screen exit restores the layout; repository link and keyboard focus work.
