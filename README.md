# Yes Chef!

A compact top-down 3D kitchen game built for the Tentworks Interactive developer test.

## Open and play

1. Open this folder with Unity `6000.3.19f1` or another Unity 6000+ editor.
2. Open `Assets/Main.unity`.
3. Enter Play Mode and select **Start Shift**.

Choose **Start Shift** for the original timed challenge, or **Practice**
to learn with repeatable orders and no clock or saved highs. The results
screen now shows your best combo of the shift.

See [deployments](Deployments/README.md) for the Windows download and the
Unity WebGL build/publish instructions.

## Controls

- **WASD / Arrow keys:** Move; hold **Shift** to sprint
- **E:** Interact with the closest station
- **1 / 2 / 3 at refrigerator:** Take vegetables / cheese / meat
- **Escape:** Pause or resume
- **Controller:** Left Stick moves; LB/L1 sprints; A/Cross interacts and confirms menus; X/Square, Y/Triangle, and B/Circle select vegetables, cheese, and meat; RB/R1 calls rush support; Menu pauses. On start, pause, and results screens, B/Circle quits.
- **Mobile:** Landscape touch layout provides a multi-touch D-pad, RUN, USE, context-sensitive ingredient buttons, rush support, pause, and touch-enabled menu controls.

## Design notes

- The scene uses only Unity primitives, colors, built-in IMGUI, and standard Unity systems.
- The camera refits itself to the current aspect ratio so the whole kitchen stays visible in windowed and full-screen play.
- Stations pulse and brighten when they are in interaction range. A persistent objective hint explains the next useful action.
- The first launch shows the complete onboarding screen; later shifts use a shorter start screen. Pause and end-of-shift results are dedicated overlays.
- The title screen uses original Chef Genos splash art stored in `Assets/Resources/ChefGenosSplash.png`.
- Optional anime easter eggs decorate the kitchen: OPM hero branding, a floating psychic cameo, martial-arts prep cooks, and an arcade gamer in the corner. Each window gets one unique animated customer from a rotating 16-character roster: Metal Bat, Atomic Samurai, Iaian, Tanktop Master, Mumen Rider, Fubuki, Stinger, Lightning Max, Golden Ball, Spring Mustachio, ranked heroes, field agents, and Hero Association executives.
- Customers react to every accepted ingredient, celebrate completed orders, and are replaced by the next unique roster member after the five-second window reset.
- When three or more windows are backed up and the oldest order is at least ten seconds old, **RUSH HELP!** unlocks. Click it or press **R** to summon Flashy Flash and Sonic, who supply one missing ingredient to every active order before a 35-second cooldown.
- Flashy Flash and Sonic physically dash from the supply side to each active window and apply help only when they arrive. Tatsumaki's preparation helper produces a visible orbiting psychic-energy animation around Genos.
- Player movement uses analog-friendly acceleration, deceleration, and rotation smoothing. Runtime lifecycle guards keep input safe across Unity Play Mode script reloads.
- Dynamic hints prioritize the nearest interaction, prepared food waiting for collection, required preparation, a matching delivery window, rush support, and aging orders. Hint transitions and colors update smoothly without changing the required scoring rules.
- The game detects the last-used control scheme at runtime. Keyboard input, controller buttons or sticks, and touch input immediately switch prompts and overlays; controller disconnection falls back to touch on mobile or keyboard on desktop.
- The chibi cameos are interactive helpers: Saitama supplies cheese, Tatsumaki psychically prepares a raw ingredient, and Bang and Bomb instantly chop held vegetables. Approach and press **E**; successful help has an 18-second cooldown. King provides corner commentary.
- Characters use gentle idle motion, camera-facing animation, colored particle effects, and movement trails. Completing orders within 12 seconds of each other builds a visible combo streak while preserving the assignment's original score formula.
- Quit exits Play Mode when testing in the Unity editor and closes the application in a standalone build.
- A runtime bootstrap builds the whole kitchen, which keeps the sample easy to inspect and prevents missing prefab references.
- Ingredient state is explicit (`Raw` or `Prepared`); cheese is ready immediately, while vegetables and meat use timed stations.
- The stove owns two independent cooking slots. The player can leave while both progress.
- Orders accept duplicate ingredients and respawn after five seconds. A completed order awards at least 5 points, so successful service can never reduce the score. Deliveries under 15, 30, or 45 seconds add +20, +10, or +5 speed bonuses.
- Completing another order within 12 seconds continues the combo and adds 5 points per additional combo level. The HUD displays the combo count, countdown, progress bar, and per-order bonus breakdown.
- The saved high score uses `PlayerPrefs` under `YesChef.HighScore`.
- The assignment leaves input details open. Number keys at the refrigerator avoid extra modal selection UI and keep interaction quick.

## Architecture

The gameplay implementation is in `Assets/Scripts/YesChefGame.cs`. `YesChefGame` owns the session and order lifecycle; `PlayerController` owns movement and feedback; station classes encapsulate their own interaction and timed state. `Assets/Editor/ProjectSetup.cs` can recreate the main scene from **Yes Chef > Create Main Scene**.
