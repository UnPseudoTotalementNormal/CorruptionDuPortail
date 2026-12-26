# Props from the artist's Drive

Source: the artist's Google Drive folder (`Corrupted - Assets.blend` + `Textures/`, board task T33,
https://drive.google.com/drive/folders/183xXMqQ7lBPT0q9MAM05Y0Li0Xw6MJlo). Download it with `gdown --folder` into an empty
folder, keep its layout: the `.blend` resolves its textures relatively.

## 1. Models

`blender -b --disable-autoexec "Corrupted - Assets.blend" --python export_props.py -- <repo>/Assets/Art/Models/Props`

One FBX per object, same names at each run: Unity keeps every reference. The file's real sizes are kept. The chain is
one link: `CatChains` lays the links itself. The timer is exported but unused for now (objets-alex v1 H0).

## 2. Textures

`python prepare_textures.py <drive folder> <repo>/Assets/Art/Textures/Props` (ffmpeg): `Prop_<Object>.png`, 8-bit, 2048 at
most (the Drive has 16-bit PNGs and EXRs named `.png`, up to 270 MB). From the maps of the `.blend`'s nodes, when there are
some: `_Normal`, `_Gloss` (URP metallic-smoothness, smoothness = 1 - roughness in alpha) and `_Emission`; the board's alpha
map goes in its base map's alpha.

Two props are exported differently because the game animates them: the corruptor keeps its armature, one loop of its wing
flap and its mouth (shape key « Key 1 », 1 = shut); the arcane cube comes out as 39 loose stones, the biggest first. Its pink
cracks are painted black in the base map (`unlit_cracks`): their light is only the emission. `ONLY=Corruptor,ArcaneCube` in the
environment limits either script to a few props.

## 3. Unity

`Tools > Props > Rebuild assets` (`PropsAssetBuilder`): URP Lit materials with the values of the `.blend`'s nodes, FBX
remaps, one prefab per power object (`Assets/Prefabs/PowersBar/3DModels/PowerObject_*`: identity root, collider on layer
3DPhysical, size and tilt under it) and per scene prop (`Assets/Prefabs/Props/`).

A new material in the file: add its line in `Looks` (the rebuild logs an error for a slot without a look); its `_Normal`,
`_Gloss` and `_Emission` maps are picked up by name. The rebuild also assigns each power its object (`PowerAssignments`)
and wires the chair and the chain on `PlayerAvatar`.

**Who gets which object = the artist's asset tracker** (`Corrompu_Suivi_Assets_3D.xlsx`, linked in the T33 thread: one
3D-model row per role's power-up, with its reference image). Its rows are also in `PropsAssetsTests.TrackerRows`. Not in
it: the Oracle and the Jailer (objects kept from the mockups objets-alex v1); the Doorman's bell row pairs with the
Messenger's animation row. The Occult Mage's two objects are not in the tracker's order: the game designer had
them swapped (2026-12-19), the cube for Targeted Corruption, the corruptor for Embrace of Shadows.

`Tools > Props > Wire game scene` (once): the table, the power row, the floor, the candle. Opening a scene in batchmode
recomputes layout sizes: commit only the objects it changed, `python merge_scene.py <old scene> <saved scene> <ids…>`.

**Objects that move** (maquettes objets-animes v1, `Assets/Scripts/Board/UI/PowerBar/Acts/`): `Moves` in `PowerObjects` gives a prefab
its component (`CorruptorPairActor`, `ArcaneCubeActor`, `CrystalSkullActor`, `TotemGlitch`). Their poses are functions of the time;
durations are in `PowerActTimeline` (Domain): the card's flip, its marks and the verdict wait for `Reveal`, and the player's own
screen still shows him awake for `LookAwake`. The server knows nothing of it: he sleeps at once, the night goes on.

Their sounds (maquettes objets-animes-sons v1, recipe `tools/sound/recipes/power-acts.json`): `PowerActTimeline.Cues` says when each
one starts, `event:/Powers/…` is what plays, `Tools > Props > Wire power sounds` puts the events on the prefabs (the rebuild
does it too). The corruptors' wings follow the beat itself (`CorruptorPairActor.Beat`), only while the power is in use. A
timing changed here moves its picture and its sound: `PowerObjectActorTests` compares them.

**Seaweed of the copied powers**: `Tools > Props > Drape seaweed` (also run by the rebuild, about 40 s) drops each strand on the
object's real triangles and saves it hidden in the prefab. Its report must say `0 through` for every object; if not, move the
strand in `SeaweedDraper.Plans`. A new power object needs its line there (`PowerObjectActorTests` fails otherwise).

Gloubi's crystal ball is glass in the file (a Glass BSDF tinted by a blue noise): `bake_crystal_ball.py` bakes that
colour on its UVs (`Prop_CrystalBall.png`), the builder makes it a see-through, polished URP ball that glows a little.

## Not on the Drive

- The rigged corruptor (2026-12-17) also names `Corruptor Texture`, `Corruptor Roughness` and a normal map, on nodes wired
  to nothing or on its wings' "Corruptor Teeth" slot, which has no face: only `Corruptor Diffuse` is used.
- `Chair NB`, the chair without a backrest (2026-12-17), is in the file but not exported: the game keeps `Seat`.
- `wood_cabinet_worn_*` (the chair's roughness and normal): flat roughness instead.
- Luma's object (the file's `Card` has no texture, it is not exported): the default model.
- Ugës's wooden board is the stand of his copied powers in the tracker, not a power's object: exported, not used yet.
