# Changelog

## 7.6.0

- Day or night in one click: the skies of the game from your own disc, with sun, moon and stars, the hills behind, and the light and fog that go with them
- Mist on the floor that drifts and swirls round the legs, with its own colour, thickness, height and drift
- A colour filter over the whole picture, shown in the view as in the game
- Rescue missions: the prisoner is chosen from portraits and placed on the map
- People and things are drawn better: pictures of odd sizes were read with their filling, which put a brown band over the eyes of the scientist and shifted badges, glasses and parts of maps; the light no longer burns out white cloth. Projects of older versions are corrected when they are opened
- Every camera, gun camera, claymore, dog and barrel in the row below the view has its model, also when the base stage does not have it; RAXA then names the stages that do. Soldiers of some bases of Portable Ops no longer stand with their arms spread
- Suns, moons and lamp glows add their light as in the game; the fog leaves skies alone, also a sky made from your own picture
- Snow, rain and breath used places in the memory of the script that some Infinity stages need themselves
- RAXA tells when a base stage cannot show snow, rain, breath, mist, objects or a sky

## 7.5.0

- The bosses of the game on any map: Python, Null, Gene, Cunningham and Metal Gear. RAXA finds the most open ground, makes the way of the boss from the collision and puts the player and the things of the fight around it. How far he goes, his stops, other floors and the field of Metal Gear can be changed, and every stop can be moved by hand
- Items with choices: up to six things for one place, the game draws one of them every time the stage begins. All items and weapons of the game with the amounts of its own stages
- Kerotans: shoot one and he leaves an item, with choices too
- A soldier of yours can be the boss of the stage, with a name, life and stamina, also in the body of Ocelot with his revolver. Bars, voices and his way of fighting need the plugin of SaveMGO
- Export as a stage of the player's own course in the mode CUSTOM SAVEMGO (`single player stage/stage01` to `stage25`)
- Cameras, mines, dogs and barrels work on stages without soldiers too; swinging doors of the base stage no longer stand in the air on a new map

## 7.4.0

- Own music: a MP3 or WAV file becomes the music of a versus map or a mission. RAXA finds the part that can repeat, packs it in the format of the game and plays it the way the game will
- Missions have one piece for quiet times and one for the alarm
- "Generate every collision automatically": floors, walls, fences, invisible walls, railings, ledges, wall corners, ladders, crawl spaces and water in one go. It is a start: walk through the map and correct it by hand
- Soldiers of a mission walk round obstacles, search the whole map and come after an alarm; they carry the right weapons and speak with their own voices
- A versus map that becomes a mission keeps its own background, sky and dust; nothing of the base stage stays in it
- The map in the pause menu can be drawn for missions too

## 7.3.0

- Imported models bring their pictures along: RAXA finds them by name beside the model, in folders around it and in ZIP files, even when the file carries the paths of another computer
- The import window lists the pictures that are missing and takes them from a folder, a ZIP file or a drop
- A model and its pictures can be dropped together; a ZIP with everything in it opens directly
- WebP pictures, also inside GLB files
- BLEND files: pictures come along from every kind of material, not only from Principled BSDF
- Repeat, shift and turn of a picture and the second set of uv come along from BLEND and GLB, repeat, shift and turn from FBX, repeat and shift from OBJ
- Two different pictures with the same name no longer become one
- A model with faces longer than 65 m, such as a sea in one piece, could not be exported; RAXA cuts them by itself now

## 7.2.0

- Explosive barrels in versus maps on the base stages `n02kai` and `n02`: shots, damage and the broken barrel are the same for every player
- Barrels of a versus map are seen in the view and in the list of the zones
- Snow and rain are new: they fall around the player in front of the camera, in the first person view too, cover the whole screen, stop under a roof and work on every base stage
- Fences made with RAXA were seen from one side only in the game; "Seen from both sides" does what it says now
- Breath in the cold was missing in parts of new maps
- Metal Gear Solid 1 and 2: open the image of your disc and choose a stage; its map comes in with its pictures
- Metal Gear Solid 4: open one of its files stage00.dat to stage05.dat and choose a stage
- Models of Metal Gear Solid 2 come in at the place where the game puts them; before, the parts of a map lay on each other

## 7.1.0

- Window in eleven languages: German, Spanish, Italian, Portuguese, Russian, Korean, Chinese and Arabic are new
- Deadly falls as in RAVINE, with free place, size and height, also as a depth of the water
- Explosive barrels in missions
- Snow, rain and moving pictures work on the original `n06` stages; 7.0.0 refused them
- Own commands are written in the language of the script window
- A base stage can be exchanged with one click when a function needs another one
- Manual with pictures of the window in its own language

## 7.0.0

First public version.

- Versus maps and single player missions for Portable Ops and Portable Ops Plus, new or from any stage of your own disc
- Models from FBX, OBJ, glTF, DAE, Blender and older games of the series, or built inside RAXA from blocks
- Collision, railings, ledges, ladders, wall corners, zones, spawns, light, sky, weather, dust, mini map
- Missions with soldiers, weapons, patrol routes, cameras, claymores, dogs, bosses, truck, goal and rules
- Check of the map with a memory gauge for the PSP-1000
- Export of every stage file for US, EU and JP, test in PPSSPP with one click, package to hand over
- Window in English, French and Japanese; the other languages follow
- Water with its level, and the splashes and rings of the game
