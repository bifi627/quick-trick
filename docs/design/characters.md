# Riders and outfits

What the Owner decided in an interview on 26 December 2026, for #26 and what follows from it. "Later" means wanted, but not planned yet.

## Decisions

| Question | Decision |
| --- | --- |
| Purpose | Looks only. Every rider plays the same, so scores stay comparable. |
| Riders | Two bodies to dress, a man and a woman, without names or a story for now. From Kenney's pack: `character-large` and `character-feminine`. The man comes into the game first. |
| Body shapes | Later a few fixed bodies (for example small, tall, broad). No sliders. |
| Outfit | Single parts that can be mixed, and every part fits every body. |
| Slots | Jacket, trousers, boots, gloves, headwear (helmet or hat), goggles. A slot can be empty, so every part of an outfit can be taken off. Under it is underwear, painted on the body: a light sleeveless top and shorts with navy edges. Arms, legs and feet are bare, and stay so under a T-shirt and shorts. No rider is ever naked (29 December 2026). |
| Skins and pieces | A full designed outfit, with its snowboard, is a **skin**. Players unlock it as a whole and wear it complete or in parts. Single pieces are unlocked too, for a lower price, so that players can put together outfits of their own (29 December 2026). |
| Colours | Each colour is an item of its own: "jacket, orange" and "jacket, teal". |
| The person | Skin tone and hair colour can be chosen. Hair belongs to the person, not to an outfit: taking off the clothes leaves the ponytail on. |
| More items | Snowboards, something on the back (backpack, cape), the track in the snow. |
| Style | Sporty and colourful first, later all sorts of designs. |
| Getting items | Coins from runs, quests and goals, and real money. What is sold for real money, and how, is decided later. |
| Who sees it | The leaderboard, a ghost on the track, and later the replay of any run on the leaderboard. |
| Animation | Today's poses first, then better ones, one trick at a time. |

## First version

One fixed look per rider and nothing to choose. Approved by the Owner on the phone on 26 December 2026; the ponytail replaced two braids after that. Since 28 December 2026 the clothes are painted with soft folds and light edges, and what was black is navy (#111). The faces stayed as they were until 29 December 2026: then the man lost the piercing in his eyebrow and the woman her green strand, and her painted hair got the brown of the ponytail.

| | Man | Woman |
| --- | --- | --- |
| Jacket | roomy snowboard shell, orange with a navy yoke and a white stripe | short quilted puffer, red with a white chest and a teal band, fluffy hood |
| Trousers | dark, knee panels and thigh pockets | grey-blue, white side stripe |
| Boots | violet | violet |
| Gloves | teal, orange strap | teal, yellow strap |
| Headwear | white helmet | teal beanie |
| Goggles | yellow | yellow |
| Hair | short, under the helmet | brown ponytail |

## What follows from this

- **Parts are models, not paint.** Each part is a mesh of its own on the rider's skeleton. `art/outfits.py` makes it in the colours of the shared palette, and `art/paint.py` paints folds and edges on it. Both bodies share one skeleton and nearly the same measurements, so one file fits both. Because pieces are mixed, look at a new one with pieces of other outfits too; the head is where they get in each other's way. A raised hood hides the ponytail; the hair painted on the head stays. A new body shape needs the same skeleton; a much broader one needs its own versions of the clothes.
- **A look is a short list of names**, one per slot, plus body, skin tone and hair colour. That is small enough to send with a run. It never goes into the rules or into the check of a replay.
- **Skin tone and hair colour need a new face texture.** In the pack, skin, hair and face are painted into one picture. They have to be separated first.
- **The server keeps the coins** of ranked endless runs as a balance (#167), but nothing takes coins from it yet. Quest progress is kept with the server too, but believed as the app sends it (#120), so it cannot give coins as it is. Items that cost coins or money need an account of what a player owns, and with money involved it has to be on the server.

## Order

1. Both fixed looks in the art test scene (#26). Done.
2. The dressed man replaces the block figure in the game (#26). Done.
3. Better movements, one trick at a time (#26). Done. The tricks: the grab (a tail grab), the spin (tight and upright, arms at the chest) and the flip (backwards, stretched, arms out). The landings too: a clean one is taken deep and ridden out low with the arms out, a sloppy one wobbles on the tail, a bail throws the rider onto the belly and a crash onto the back, off the board, and they jump back on it. Drafts that were not taken wait in #17 to be unlocked.
4. Choosing between man and woman, with the look saved.
5. Items, slots to choose from, and ways to earn them.
6. The look on the leaderboard, in replays and on ghosts.

## Open

- Does a replay show the look the player had in that run, or the one they have now?
- Which items are free from the start?
- What costs real money?
