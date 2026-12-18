# Shardlight | Ancient Ruins playtest guide

**Spoilers for the full chapter**

Open **Assets / GAME SCENES / Ancient Ruins** and press Play for a fresh Unity test. Stop and start Play to clear that test run. Starting from the main menu keeps your normal campaign progress. The chapter follows Forest and ends at the Beacon scene.

## Controls and route

Aim at the center of a tile. Press **E** on desktop or pinch **right thumb to middle finger** in VR. Stand about 1.7 metres from the face of the monument to see the whole board. Use **RESET** at the lower right of an unfinished board before entering a solution. Completed monuments stay solved for the run.

Find **Tomas** about six metres behind the starting point. Finish either dialogue branch. He explains why the opening castle has aged a century. Restore the three monuments in any order. The hall stays sealed until Tomas and all three are complete.

| Monument | Position (X, Z) | Stand here (X, Z) | Facing |
|---|---|---|---|
| I. Nightfall | -28, -30 | -28, -31.7 | +Z |
| II. The Broken Seal | 23, -27 | 23, -28.7 | +Z |
| III. The Aqueduct | -12, -46 | -12, -44.3 | -Z |
| Hall entrance | -1.95, -23.2 | Walk into the blue light | Toward castle |
| Mirrored Bells | 0, 5 inside | 0, 3.3 | +Z |

Use the Unity Scene view or the player Transform for coordinates. The gameplay HUD intentionally leaves the monument locations unmarked.

## I. Nightfall

Each press flips a lamp and its immediate horizontal and vertical neighbors. Light all nine. Number the **positions** in reading order, starting at the upper left.

    1  2  3
    4  5  6
    7  8  9

Press **1, 2, 4, 5, 6, 8, 9** once each, in any order. The inscription reveals **1 3**.

## II. The Broken Seal

Slide an adjacent numbered tile into the gap. Leave the blank at bottom right. Here are the starting and finished boards.

    Start       Finish
    6 5 1       1 2 3
    3 _ 2       4 5 6
    4 7 8       7 8 _

Select the **numbers printed on the moving tiles** in this order.

    3  6  5  1
    2  3  6  5
    1  2  3  6
    5  4  7  8

The inscription reveals **4 2**.

## III. The Aqueduct

Connect the two blue ports across the top corners with one continuous path through all 16 tiles. Each press rotates a tile clockwise by a quarter turn. Blue shows water reaching a tile from the left inlet.

The grid below gives the **number of presses for each position** from reset. Leave zeros alone.

    1  2  1  1
    3  1  2  0
    0  3  1  1
    1  2  3  1

The inscription reveals **1 4**. Walk into the blue entrance at the old castle.

## IV. The Mirrored Bells

The hall repeats the three inscriptions. Read them as one phrase, reverse the entire phrase, then mirror each bell across the middle of the instrument. Bell 1 swaps with 4 and 2 swaps with 3.

    Inscriptions       1 3   4 2   1 4
    Reversed           4 1   2 4   3 1
    Mirrored answer    1 4   3 1   2 4

Ring **1, 4, 3, 1, 2, 4**. A wrong six-note phrase leaves the shard sealed. The next press begins a new attempt. You can also reset mid-phrase.

Walk around the bell panel and collect the **Shard of Echo** over the throne at X 0, Z 10.5. The mission and chapter cards play before **Climax Ancient Ruins** loads.

## Quick regression checks

- No golem or survival countdown on the grounds.
- An incomplete monument or unfinished conversation keeps the hall locked.
- Each reset affects only its own puzzle.
- A wrong bell phrase keeps Echo hidden. A correct phrase makes it collectible.
- The finale loads with Echo in the HUD.
