# Curvature map

Found in: the right edge's Display part, Colour map: Curvature; right-click the colour map's key under it

## What it is

A colour map that tints the bone by how curved its surface is at every point: red where the surface bulges, blue where it is hollow, and grey where it is flat.

## What it can show you

Features that are hard to see by shading alone: low ridges and crests, the margins of joint surfaces, muscle markings, and shallow fossae and grooves.

![The hip bone from its outer side, with its curvature map: the rim of the acetabulum and the edges of the bone stand out in red](picture: curvature-hip-bone | scan hip_bone_r_uncg | display curvature, plain | view left | subject bone)

![The curvature map's key](picture: curvature-key | scan hip_bone_r_uncg | display curvature, plain | view left | subject control ColourMapLegend)

![The same hip bone at fine detail: smaller ridges and the edges of the scan's surface show](picture: curvature-hip-bone-fine | scan hip_bone_r_uncg | display curvature, finedetail, plain | view left | subject bone)

## When to use it, and why

Use it to find and trace features by their shape: the iliac crest and the arcuate line on the hip bone, the edges of an articular facet, the rough lines where muscles attach. It is also a quick check of how much fine detail a scan really carries.

## How to use it

1. In the right edge's Display part, choose Curvature on the Colour map row.
2. The first time on a scan the map is worked out, which can take a few seconds; maps are often ready already, worked out in the background while you looked at the bone.
3. Choose the level of detail: Fine for small ridges, pitting and the edges of facets, Medium to start with, Broad for the overall shape of fossae and condyles.
4. Hold the pointer over the bone: the foot of the key gives the curvature there.
5. Choose None on the Colour map row, or click "Curvature map" under On now at the top of the right edge, to take the map off.
6. To change how the map looks, right-click its key. Choose other colours (orange and purple can be told apart by people with any common kind of colour blindness; grey and shades of one colour suit print), or run the colours the other way. "Range, strength and own colours…" opens a small window: type the radius at which hollows and bulges reach full colour, make slight curves show more strongly or less, let the bone show through the colours, or choose colours of your own. "Put the map's colours back" returns to red and blue.

## Reading the result

- Red is convex (a bulge), blue is concave (a hollow), grey is flat, or as curved one way as the other.
- r is the radius of a ball curved as much as the surface. "r 12 mm" is gently curved; "r 2 mm" sharply. The colour is full at the r given on the key and anything more sharply curved.
- The key says how large a patch round each point the curvature is measured over: small patches show fine detail, large ones the broad shape.
- When the key says "(your range)", every scan is drawn to the radii you typed rather than to its own, so the colours of two scans can be compared directly.

## Limits and cautions

- A figure marked (?) rests on a scale nobody has confirmed yet: the scan's file did not say which units it uses. Press "Scale not confirmed", at the top right of the view under the gyro ball, to read why, before you rely on it.
- The map is drawn over the bone to help you read it; it is never part of the scan.
- On a rough or noisy scan, Fine detail shows the scan's own roughness as speckle: use Medium or Broad there.
- A saddle (curved one way and the other, like the neck of a rib) shows as grey, because its mean curvature is near zero.

## Related topics

- [Thickness map](thickness-map)
- [Relief and light](relief-light)
- [Units and scale](scale)
