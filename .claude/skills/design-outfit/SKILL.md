---
name: design-outfit
description: >-
  Use whenever Dennis wants something for the riders to wear or ride designed,
  changed or recoloured: clothing, clothes, an outfit, a costume, a skin, or a
  single piece (jacket, T-shirt, trousers, shorts, shoes, boots, gloves, hat,
  helmet, hood, mask, goggles, sunglasses, hair), or a snowboard. Also in
  German: Kleidung, Klamotten, Outfit, Jacke, Hose, Schuhe, Mütze, Brille,
  Brett. Covers the way from references to pictures from the real game, without
  hand work in Unity. Not for ramps, scenery, menus or the app's icon.
---

What a skin, a slot and a piece are: `docs/design/characters.md`. How the files fit
together: "Models are made by code", "Clothes and the snowboard are painted" and "Clothes
are files of their own" in `docs/architecture.md`. Read these first. This file has only the
order of work and what is easy to miss.

Work in your own worktree. Steps 1 to 3 need only Blender, no editor.

## 1. Direction

- Look up reference pictures when the wish names a style, a job or a film.
- The repository is public and the game gets sold: borrow a mood, never a design somebody
  would recognise as another brand's. If the wish is one, say so and offer a change.
- For a new skin show two or three rough versions: main shapes and colours, no details.
  Ask Dennis which one (`AskUserQuestion`). A single piece or a new colour needs only one.

## 2. Draft

1. Write the piece as a function in `art/outfits.py`, near one that is like it. Reuse the
   shapes that are there (`torso`, `sleeve`, `leg`, `trousers`, `boots`, `gloves`, `flower`).
2. Add it to `pieces()` or `second_pieces()`, and a cell in the same picture in
   `art/paint.py`. A jacket needs 1024, most others 512, small ones 256. If no cell is big
   enough, a third picture is due: `docs/architecture.md` says what it needs.
3. Add the skin to `art/skins.json`: in `artTest` for one that Dennis should try, in
   `onlyPictures` for the other body and for two or three mixes with pieces of other skins.
4. `art/build.sh draft PIECE...` (about 20 seconds), then
   `art/build.sh preview "SKIN" "SKIN"...` (about 10). Look at every picture in
   `art/out/preview`, fix, and repeat. The poses there are only roughly the game's.

## 3. Show it

Show Dennis front, back, crouch and the board, and name what you are not sure about. Repeat
until he likes it. He often marks changes in a picture. Commit only when he says so.

## 4. In the game

1. `art/build.sh riders`. `git status` may list only your new files, the pictures they are
   painted into, and what you changed on purpose. Anything else that changed is a mistake.
2. `tools/unity.sh skins` puts the list into the art test.
3. `tools/unity.sh test SkinShots` writes two sheets per skin to `art/out/shots`. The last
   column is the game's camera at the size of a phone. Look at every sheet of your skins and
   mixes, enlarge the grab, the flip and the fall, and compare with `man`.
4. `tools/unity.sh test PlaygroundTests`, then on as `CLAUDE.md` says.

Show Dennis the sheets and list every flaw you saw, also the ones you would accept: he
decides which are fine. "Looks right in every pose" is a claim about pictures you enlarged.

## What went wrong before

- **What the player sees:** riding, the camera sees the rider's side from above: the hat,
  one sleeve, the side of the trousers, the deck of the board. The back shows in a spin, the
  chest and the board's underside in a flip. Put the idea of the skin where it is seen.
- **Light cloth** gets dark patches where arms and legs meet the body, because it is painted
  with the arms stretched out. Pieces with `_short_` in the name are painted with the limbs
  apart (`bake` in `art/paint.py`). For another light piece look there first.
- **The grab** is the hardest pose: the raised arm goes through a wide hood, and wide legs
  open so that one can look into them. Give the inside a colour.
- **Mixes** fail at the head and the waist: hood with helmet, collar with ponytail, a short
  shirt over low trousers.
- **Colours are paler or darker in the game** than in the preview, most of all in shadow.
- **Prints and patches** must not cross an edge of the shape, or they stick out in the air.
- **Boards** keep their length, their height under the feet and their width at the hand.
- **A new name** for an existing piece leaves the old file in `Unity/Assets/_Game/Models`:
  delete it through the editor, so its `.meta` goes too.
