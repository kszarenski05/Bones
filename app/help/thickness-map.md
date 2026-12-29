# Thickness map

Found in: the right edge's Display part, Colour map: Thickness; right-click the colour map's key under it

## What it is

A colour map that tints the bone by how thick it is at every point: pale where it is thin and dark blue where it is thick, measured from each point straight in to the bone's next surface.

## What it can show you

Where a bone is thin and where it is thick: thin plates such as the iliac fossa or the scapula's blade, thick buttresses and margins, and on a CT scan that shows the inside of the bone, the thickness of its cortex.

![The hip bone from the front, with its thickness map: the thin plate of the iliac fossa is pale, its margins dark](picture: thickness-hip-bone | scan hip_bone_r_uncg | display thickness | view front | subject bone)

![The thickness map's key](picture: thickness-key | scan hip_bone_r_uncg | display thickness | view front | subject control ColourMapLegend)

![A zygomatic bone scanned by micro-CT, inside and out: the map shows its cortex](picture: thickness-zygomatic | scan zygomatic_l_edelmers | display thickness | view front | subject bone)

## When to use it, and why

Use it to understand how a bone is built for its job: the strong rims and pillars that carry load, the thin plates between them, and how a long bone's shaft compares with its ends. On a CT scan, use it to look at cortical thickness.

## How to use it

1. In the right edge's Display part, choose Thickness on the Colour map row.
2. The first time on a scan the map is worked out, which can take a few seconds; it is often ready already, worked out in the background.
3. Hold the pointer over the bone: the foot of the key gives the thickness there, for example "Here: 2.4 mm thick".
4. Choose None on the Colour map row, or click "Thickness map" under On now at the top of the right edge, to take the map off.
5. To change how the map looks, right-click its key. Choose other colours (pale yellow to dark purple can be told apart by people with any common kind of colour blindness), or run them the other way. "Range, strength and own colours…" opens a small window: type the thickness to draw palest and the one to draw darkest, make thin places show more strongly or less, let the bone show through the colours, or choose colours of your own. "Put the map's colours back" returns to pale and dark blue.

## Reading the result

- Pale is thin, dark blue is thick. The key's top gives the thickness at which the colour is darkest; most of the bone is lighter than that.
- When the key says "(your range)", every scan is drawn to the thicknesses you typed rather than to its own, so the colours of two scans can be compared directly.
- On a scan of the outside of a bone only (most surface scans), the thickness is through the whole bone: a plate's thickness, or a shaft's breadth.
- On a CT scan that also has the inner surface of the cortex, the thickness is the cortex's.
- Grey means no value (a dull yellow when the map itself is drawn in greys): the line from that point met no other side, as at an open edge of a scan.

## Limits and cautions

- A figure marked (?) rests on a scale nobody has confirmed yet: the scan's file did not say which units it uses. Press "Scale not confirmed", at the top right of the view under the gyro ball, to read why, before you rely on it.
- The thickness is measured one way only, straight in from each point; across a curved or uneven part it can be more than the true least thickness.
- The map is drawn over the bone to help you read it; it is never part of the scan.
- Read the key's words, "through the whole bone" or "the cortex's thickness", before comparing two scans: the two are not the same measure.

## Related topics

- [Curvature map](curvature-map)
- [Slices: looking inside](slices)
- [Units and scale](scale)
