# Orebound movement kit

Use this board to match Orebound’s low-poly art in the new s&box game. The nine inventory renders below share one camera and palette. Each item should be recognizable at hotbar size and from the approach to a jump.

| Vertical jump | Directional launch | Acceleration |
|:--:|:--:|:--:|
| ![Bullseye jump pad](references/jump_pad.png) | ![Amber launch pad](references/launch_pad.png) | ![Mint boost strip](references/boost_strip.png) |
| Mint target, concentric rings | Amber chevrons | Three mint chevrons |

| Short incline | Long ramp | Surf bank |
|:--:|:--:|:--:|
| ![Short ramp](references/ramp.png) | ![Long ramp](references/long_ramp.png) | ![Surf ramp](references/surf_ramp.png) |
| 50″ run, 25″ rise | 150″ run, 75″ rise | 100″ run, 125″ rise |

| Rover | Boombox | Crew helmet |
|:--:|:--:|:--:|
| ![Rover](references/rover.png) | ![Boombox](references/boombox.png) | ![Helmet](references/hat_beacon.png) |
| Exposed wheels, steel rails | Twin cones, compact handles | Chunky shell, warm lamp |

## At player height

![Orebound coastal valley, afternoon light and faceted pines](references/IslandHud.png)

Use this earlier capture for the horizon, colour, cloud shapes and daylight. The [wide view](references/IslandRidges.png) shows how the distant islands frame the coastline. Leave the factory signs, mining props and task UI behind. Use broad, continuous surfaces through the riding line. Keep the stronger rock facets on the surrounding cliffs.

## Materials and scale

- Use the project’s linear RGB palette for the meshes. The marine paint is `(0.095, 0.210, 0.176)`. The lighter movement markings use amber `#FFB735` and mint `#75FFD1` in the procedural models. Keep the decks matte in daylight.
- Both standard ramps climb at 26.57° along +X. The 51.34° surf bank rises along +X and carries a rider across the face along ±Y. Keep the rider’s path clear of trim and collision seams.
- The rover mesh measures 76 × 44 × 47 inches. The placement envelope is 80 × 50 × 72. The boombox mesh measures 30 × 15 × 19 inches, with a 30 × 16 × 19 placement envelope. Use the model at its native scale.

## Carry the style into new pieces

Begin with the silhouette and the direction of travel. Marine steel forms the outer shell. Dark rubber or charcoal marks the contact area. Warm ivory, amber or mint paint shows where to aim. Use geometry for chamfers, chunky fasteners and seams visible from a distance. Keep the driving surface smooth across joins.

For a banked turn, continue the surf ramp’s stripes around the inside radius. Give the outer edge a slightly heavier steel rim so the player can read the curve at speed. Leave the tyre path flush with the adjoining straight.

## Colour reference

| Material | sRGB in the procedural strip |
| --- | --- |
| Painted marine steel | `#408174` |
| Dark frame | `#35454D` |
| Rubber | `#1E2C33` |
| Steel edge | `#97AEB4` |
| Acceleration arrows | `#75FFD1` |
| Launch arrows | `#FFB735` |

Use the mesh colours above for new movement pieces. Keep distant surfaces softer, with darker pine silhouettes and slate outcrops. Use fewer, larger shapes in the background to keep the direction of a jump readable.
