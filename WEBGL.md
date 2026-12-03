# Local WebGL release

- Open this checkout with **Unity 6000.6.11f1** and install **Web Build Support** for that editor.
- Run **Yes Chef > Build WebGL for GitHub Pages** from the editor, or from PowerShell use:
  ~~~powershell
  & $unity -batchmode -nographics -quit -projectPath (Get-Location).Path -buildTarget WebGL -executeMethod YesChef.Editor.LocalWebBuildPreparation.PreserveRuntimeShadersAndBuild -logFile (Join-Path (Get-Location).Path 'webgl-build.log')
  ~~~
- Serve **Builds/WebGL** over HTTP for smoke testing. Do not open the HTML from the file system. The build uses Unity's decompression fallback for GitHub Pages.
- For the existing hosted game, update the contents of **docs/** on **webgl-pages** together. Keep **docs/.nojekyll**. Do not push the build to the source branch.

## Phone controls

Play in landscape. The left V-pad snaps to eight directions. Drag the center thumbstick to move; it returns to center when released. Hold **RUN** with the other thumb or tap the contextual action button to use a station. Ingredient buttons appear near the fridge when your hands are free. Matching order tickets highlight when you're holding a ready ingredient.

