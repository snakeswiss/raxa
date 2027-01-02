<p align="center"><img src="src/Raxa/Assets/raxa.png" width="420" alt="RAXA"></p>

<p align="center"><b>Map editor and map maker for Metal Gear Solid: Portable Ops and Portable Ops Plus</b><br>
Windows and Linux, eleven languages, open source. <a href="README.ja.md">日本語</a></p>

![RAXA](docs/images/hero.jpg)

RAXA builds complete stages, for versus and for single player. Start with an empty ground, with a map from your own disc or with a model from Blender. At the end you have every file of the stage for the US, European and Japanese game, checked, and one click starts it in PPSSPP.

This map was made from nothing in RAXA. Below it runs in the real game:

| Versus | Single player mission |
| --- | --- |
| ![versus](docs/images/game_versus.gif) | ![mission](docs/images/game_mission.gif) |

**The whole way in one video, from the empty window to the running game:** [raxa_tutorial.mp4](docs/raxa_tutorial.mp4)

## Contents

1. [Install](#install)
2. [First start](#first-start)
3. [Your first map in nine steps](#your-first-map-in-nine-steps)
4. [Single player missions](#single-player-missions)
5. [Open and change an existing map](#open-and-change-an-existing-map)
6. [Files that RAXA reads and writes](#files-that-raxa-reads-and-writes)
7. [Hand your map over](#hand-your-map-over)
8. [Keys](#keys)
9. [When something does not work](#when-something-does-not-work)
10. [Build it yourself](#build-it-yourself)

## Install

Download the file for your computer from [Releases](https://github.com/snakeswiss/raxa/releases/latest). Nothing else has to be installed.

- **Windows 10 or 11, 64 bit:** `RAXA-win-x64.zip`. Unpack the whole folder, then start `RAXA.exe`.
- **Linux, 64 bit:** `RAXA-linux-x64.tar.gz`. Unpack it, then start `./RAXA`.

You need a graphics card with OpenGL 3.3, and **your own copy of the game** as an ISO or CSO file. RAXA contains no game files. To try maps on the computer you also need [PPSSPP](https://www.ppsspp.org).

## First start

1. Press **New map**. RAXA asks for your game disc (ISO or CSO) the first time. It only reads the disc, it never changes it.
2. If you own the game in more than one region, add those discs in **Edit > Settings**. RAXA then writes the files for all of them.
3. In the same place you choose where PPSSPP is, for the test with one click, and the mouse and keys: the ones of Blender or of Unity.

The window looks like this: the steps are on top, the list of everything on the map is on the left, the settings of the step are on the right, and pictures, objects and people are in the row below.

## Your first map in nine steps

**File > New map** asks for a base: a stage of your disc. RAXA takes its script and sounds and leaves its map out. Then follow the steps on top from left to right. You can go back at any time, and **Ctrl+Z** takes back everything.

### 1. Model

Build with blocks: floor, wall, box, ramp, stairs, pillar, doorway, room, railing, fence, roof. Click a block, set its size, click in the view. Or bring in a model from Blender or from another game.

![blocks](docs/images/build.jpg)

### 2. Pictures

Bring in your own pictures (PNG, JPG, TGA ...) and pull them from the row onto a surface. RAXA turns them into the size and colours that the PSP can hold.

### 3. Collision

What players stand on, what stops them and what stops bullets. **Make collision for everything** makes it from the model. Afterwards every surface can be changed: material and sound of steps, bullets go through, only for bullets, and so on.

![collision](docs/images/collision.jpg)

**Generate every collision automatically** goes further: fences that bullets pass, invisible walls, railings and ledges, wall corners, ladders, crawl spaces and water come with it. It is a start, not a finished map. Walk through it with `F5` and correct it by hand. What you made or changed yourself stays when you press it again.

### 4. Movement

- **Railings and ledges** that a player can hang from: RAXA finds them. A railing has to stand at the edge of the floor, with a drop of at least 3.5 m.
- **Ladders:** click the wall they stand against.
- **Free ends of walls**, where a player can lean round the corner: found with one click.

![movement](docs/images/movement.jpg)

### 5. Zones

First person zones (ducts), indoor zones, water, deadly falls and more. Pull the box to the right size.

![zones](docs/images/zones.jpg)

- **Water** as in HARBOR: a surface with the level that you set. Who falls in makes the splash and the rings of the game.
- **Deadly falls** as in RAVINE: whoever falls into the box dies at once. Place, size and height are free, also as a depth of the water. They need RAVINE (`n13kai` of Portable Ops Plus) as the base; one click changes the base and leaves your map as it is.

![water](docs/images/water.jpg)

### 6. Spawns

**Suggest a layout** puts the starts, goals and items of every rule on ground that players can reach. Then move what you do not like.

![spawns](docs/images/spawns.jpg)

### 7. Light and sky

**Day** or **Night** puts a sky of the game round your map in one click: dome, sun or moon and stars, hills far away, and the light and fog that go with them. **All skies of the game** shows every one of them; they come from your own disc. Sun, ambient light, fog and lamps with a beam can be changed by hand.

The sky can also be one picture of your own; it can turn, with its own axis and speed.

![light](docs/images/light.jpg)

### 8. Effects and script

Snow, rain, dust in the air, breath in the cold, moving pictures, doors and vehicles. Snow and rain fall around the player in front of the camera, in the first person view too, and stop under a roof. A few base stages cannot move things with the player, `n13` and `n21` to `n24` for example: RAXA says so and you choose another one. Moving pictures need a base of the `n06kai` kind. Dust can be switched on and off; indoor zones switch it off while a player is inside. If you know the script language you can open the whole script here too, with help for the commands. If you do not, you never have to.

- **Mist on the floor** drifts like in the fight against Python and swirls round the legs of whoever walks through it. Colour, thickness, height and drift are yours.
- **Colour over the picture** is a filter like in a film, from a cold blue to an old film. The view of RAXA shows it as the game does.

![day, night, mist on the floor and a warm filter in the game](docs/images/game_sky.jpg)

Explosive barrels work in a match too: whoever shoots one hurts everybody beside it, and every player sees the same. In a versus map they need SOVIET PATROL BASE (`n02kai`, in Portable Ops `n02`) as the base stage.

![snow and rain, third person and first person view](docs/images/game_weather.jpg)

#### Music

Open **Music of the map** and give RAXA a MP3 or a WAV file. It finds the part that can repeat, packs the piece in the format of the game and plays it the way the game will. The music shares the memory of the map: the window shows what is left. Use only music that you may use.

### 9. Finish

1. **Draw the mini map**: it is drawn from what players can reach, one picture for each storey.
2. **Check the map**: RAXA lists everything that would go wrong in the game. Click a line to go there. The bars show how much of the memory of a PSP-1000 the map takes. Stay out of the red.
3. **Walk on the map** in RAXA.
4. **Export the stage**, or try it in PPSSPP at once.

![finish](docs/images/finish.jpg)

## Single player missions

**File > New map** asks whether you want a versus map or a single player mission. A finished versus map becomes a mission with **File > Make a single player stage from it**.

![mission](docs/images/mission.jpg)

Everybody and everything is in the row below. Choose somebody, give him a weapon, click where he stands, or pull him onto the map. The view shows the real model, with the way he holds this weapon.

![soldier](docs/images/soldier.jpg)

- **Soldiers** with body, weapon and round. A round is a line of stops: click one after the other, and set at each stop how long he waits and where he looks.
- **Cameras and gun cameras** hang on walls. The fan shows how far they turn.
- **Claymores and mines**: the red shape shows the side they go off to.
- **Dogs** with their round.
- **Explosive barrels**: they blow up when they are shot and set the place on fire.
- **Items with choices**: up to six things for one place. The game draws one of them every time the stage begins.
- **Kerotans**: shoot one and he leaves an item.
- **A prisoner** in the kind of mission **Rescue the prisoner**: choose who he is from the portraits, unique people and ordinary soldiers, and click where he waits. Needs an Infinity stage as the base.
- **Start, delivery truck and goal.**
- **Rules:** reach the goal, stay unseen, everybody out, hold out, in time and so on, with the time on the clock.

![prisoner](docs/images/prisoner.jpg)

### Bosses

Python, Null, Gene, Cunningham and Metal Gear fight on any map. Open the map, choose **File > Make a single player stage from it**, and at **It must have** the boss you want.

![boss](docs/images/boss.jpg)

RAXA looks for the most open ground, reads the collision and makes a way that the boss can walk. The player starts a few metres from him, the things of the fight lie around. Choose the boss to change it:

- **How far he goes**, how many **stops** his way has, and whether he uses **other floors**.
- **Make the fight here** lays everything out round the place where he stands. Move him first.
- **Change his way by hand**: move, add or take away every stop.
- Metal Gear keeps to a **field** instead of a way. Give it at least 20 x 20 m without walls.

A soldier of yours can be a boss too: choose him and turn on **He is the boss of this stage**. He gets a name, life and stamina, and the body of Ocelot if you like. The bars, his voices and his way of fighting come from the plugin of SaveMGO; take the voices and motions that you made from a stage folder of yours.

### A stage for CUSTOM SAVEMGO

The plugin of SaveMGO plays 25 stages of your own one after the other. In **Export the stage** turn on **A stage of the player's own course** and choose its number and title. RAXA writes the folder `single player stage/stage01` (to `stage25`): copy it into the `files` folder of the plugin. Goal 1 leads to the next stage, goal 2 back to the one before. A beaten boss leads on as well.

### The base stage

What a mission can have depends on its base stage, because the program part of the stage comes from there. RAXA only offers bases that have what you ask for.

## Open and change an existing map

**File > New map** can take a stage of your disc together with its map. **File > Open** reads a stage folder, a `_zar` file or a project. Move a wall, change pictures, add a railing, export. What you do not touch stays exactly as it was.

## Files that RAXA reads and writes

| | Reads | Writes |
| --- | --- | --- |
| Models | BLEND (with Blender installed), FBX, GLB, glTF, OBJ, DAE, 3DS, PLY, STL, X, and a ZIP with one of them | FBX, OBJ, GLB |
| Portable Ops, Portable Ops Plus | stage folders, ISO, CSO, US, EU, JP | complete stages, US, EU, JP |
| Metal Gear Solid 1, 2, 3, 4 | models and pictures of maps (KMD, KMS, MDL, MDN with their pictures). For MGS1 and MGS2 open the image of your own disc (.bin, .img, .iso) and choose the stage, for MGS4 one of the files stage00.dat to stage05.dat. | |
| Pictures | PNG, JPG, TGA, BMP, GIF, PSD, DDS, PCX, WEBP | PNG |

### Models with their pictures

Press **Import**, or drop the file on the window. Drop the model and its pictures, folder or ZIP file together and RAXA takes both.

- RAXA looks for every picture by its name: beside the model, in the folders below it, in a folder such as `textures` next to it, and in ZIP files that lie there. It does not matter that the file still carries the paths of another computer.
- When pictures are missing, the import window names them. Press **Where are the pictures? ...** or drop the folder, the ZIP file or the pictures on the window.
- **From Blender, take the .blend file itself or a .glb.** Blender leaves pictures out of FBX and OBJ files when the material has another shader than Principled BSDF. Repeat, shift and turn of a picture (Mapping node) come along from BLEND, GLB and FBX; OBJ knows repeat and shift.
- Big faces, such as a sea in one piece, are cut by RAXA when it writes the map, because the PSP needs smaller ones.
- 1 unit in the file is 1 metre. Compare the size in the import window: a soldier is 1.8 m tall.

The reading of the older games is new and has been tried with few files so far. If one does not open, please write an issue with the name of the file and the message, not with the file itself.

## Hand your map over

A map gets played by everybody when it is in the SaveMGO service. For that, leave **Package to hand over** switched on in the export: RAXA writes one ZIP with the stage, the project, the result of the check, a sheet with the facts, and pictures. Give this ZIP to the SaveMGO team. They look at the map and decide.

## Keys

| | |
| --- | --- |
| Right mouse button | look round, with W A S D: fly |
| Middle button, wheel | slide, closer |
| Alt and left button | turn round the middle |
| G, R, S (as in Blender) or W, E, R (as in Unity) | move, turn, size |
| Q | choose |
| F | show the chosen thing |
| H, Alt+H | hide, show everything |
| Tab | single faces |
| Ctrl+D | duplicate |
| Ctrl+Z, Ctrl+Y | undo, redo |
| Ctrl+S, Ctrl+E | save the project, export |
| Num 7, 1, 3, 5 | from above, front, right, without perspective |
| F5, F6 | walk on the map, check the map |
| F1 | first steps |

## When something does not work

- **The window does not open:** update the driver of the graphics card. OpenGL 3.3 is needed.
- **Parts of an imported model are grey:** their picture was not found or is not in the file. The import window lists the names, see [Models with their pictures](#models-with-their-pictures).
- **The check says that the map has no base stage:** add your disc in **Edit > Settings**, then choose the base in the export window.
- **The game stops while it loads:** run the check and look at the memory. A project keeps everything, so attach the messages of the check to your issue.
- **People have no weapon in the game:** the message of the check names what the base stage lacks. Add your disc in the settings: RAXA then takes it from there.

What has been tested in PPSSPP: exported stages run on the US, European and Japanese versions of both games. On Portable Ops Plus (US) two linked players joined and the match ran, with rain, and with water and deadly falls. Snow and explosive barrels ran with two linked players on all six versions: one shoots, the barrel blows up for both, both lose life. A real PSP has not been tested yet; reports are welcome.

## Build it yourself

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```
git clone https://github.com/snakeswiss/raxa
cd raxa
dotnet run --project src/Raxa -c Release
dotnet test tests/Raxa.Tests
```

`src/Raxa.Core` reads, writes and checks maps and has no window. `src/Raxa` is the window. The texts are in English in the code; `src/Raxa/Assets/lang` has one file for each language, and `tools/strings.py` lists what is missing.

## Licence

RAXA is free software under the [GPL, version 2 or later](LICENSE). See [third party notices](THIRD_PARTY_NOTICES.md). The idea of an open map editor for this series comes from [Haven](https://github.com/cipherxof/Haven) by TriggerHappy.

Made by RedCode Interactive for [SaveMGO](https://savemgo.com). Metal Gear Solid and Portable Ops are trademarks of Konami Digital Entertainment, which has nothing to do with this project.
