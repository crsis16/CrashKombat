# CrashKombat

Unity project built with **Unity 2022.3.55f1c1**.

## Getting started

1. Clone this repository.
2. Add the repository folder in Unity Hub and open it with Unity 2022.3.55f1c1.
3. Allow Unity to restore packages and import assets.
4. Open `Assets/Scenes/SampleScene.unity`.

The Unity UOS Launcher package is fetched from the Git URL declared in
`Packages/manifest.json`; Git and network access are required on first import.

## Version control

Commit `Assets` (including `.meta` files), `Packages`, and `ProjectSettings`.
Generated folders such as `Library`, `Temp`, `Logs`, and `UserSettings`, IDE
project files, and Plastic SCM workspace metadata are excluded by `.gitignore`.

## Character sandbox (Programmer A)

Open `Assets/Scenes/CharacterSandbox_A.unity` and enter Play mode, or use
**Tools > CrashKombat > Open Character Sandbox A**. Player one uses A/D/W;
player two uses Left/Right/Up. The mouse-operated panel injects combat reactions,
shows input/state data, and supports pause, single step, slow motion and runtime tuning.

The project uses **Input System 1.7.0**, with the new input backend enabled.
Restart Unity if prompted when first importing the input package.

See [the Chinese usage and integration guide](Assets/Docs/程序A_角色操作与灰盒使用说明.md)
for controls, parameters, A/B/C interfaces and test instructions. This scene tests
character actions; combat resolution, body blocking and match rules await B/C integration.

The **Tools > CrashKombat** menu also provides EditMode/PlayMode test runs and a
Windows development build at `Build/CharacterSandbox/CrashKombat_A.exe`.
