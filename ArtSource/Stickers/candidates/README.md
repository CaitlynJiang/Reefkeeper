# Sticker candidates

Rendered from the game's own prefabs in the Unity editor (orthographic camera, transparent clear colour, fog off, 2048px then downsampled to 1024).

- `*_raw.png`: the plain transparent cutout.
- `*_sticker.png`: the same with an 18px white outline and a soft drop shadow, like the coral stickers.
- `_contact_sheet.png`: every sticker on one sheet.

| Folder | Source | Frames |
|---|---|---|
| seal | Prefabs/Creatures/SealPup.prefab | Idle, Roll, TurnR, Swim clips sampled at the cutest frames |
| hermit_crab | Prefabs/Creatures/HuajuanCrab.prefab | Peek (shy / peeking), LookAround, Startle |
| basket | Generated/ScooterPrototype/ScooterPrototype.prefab, child `Basket` | front, 3/4, side, plus the whole Reef Cruiser |
| capsule | ReefCoralCapsuleShell.Create with species icons 1 and 4 | front, two 3/4 views |
| big_coral | Prefabs/CoralGrowth, the largest stage of each | |

## Round 2 (`_contact_sheet_2.png`, on a white background like the slate page)

| Folder | Source |
|---|---|
| rock | The limestone rocks in ImmersiveOpening's reef (meshes Rock0–Rock4) |
| tree | Prefabs/CoralGrowth/RackBases: Tree, Ribs, Arch, Cairn. The `*_crop` files are close crops of a branch or the arch top, for the "grab a surface" panel |
| ghost_hand | The swim lesson's ghost hands (Resources/SwimLesson/FuzeRightPalm and FuzeRightFist). `warm_*` uses SwimGlove, the material the swim lesson actually shows; `mint_*` uses SeaGlassHands. Semi-transparent in the `_raw.png` files |
| capsule | `capsule_04`–`07`: more saturated and darker; `_rim` adds a thin dark red rim |
