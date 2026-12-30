"""Night Shift linear RGB and metalness, shared by the mesh and icon builds."""
PALETTE = {
    "steel":      ((.300, .310, .320), .35),
    "steel_dark": ((.080, .103, .120), .32),
    "paint":      ((.095, .210, .176), .21),
    "rust":       ((.300, .150, .080), .10),
    "rubber":     ((.045, .045, .050), .00),
    "brass":      ((.495, .252, .066), .40),
    "ivory":      ((.746, .633, .418), .04),
    "fire":       ((1.00, .152, .012), .00),
    # Non-emissive flat island finishes. The white ore inherits its mineral tint in play.
    "ore_white":  ((1.00, 1.00, 1.00), .29),
    "slate":      ((.155, .224, .248), .04),
    "pine":       ((.046, .132, .112), .00),
    "lichen":     ((.308, .366, .143), .00),
    "wood":       ((.270, .180, .110), .00),
    "lamp":       ((1.00, .406, .082), .00),
    "screen":     ((.156, .583, .398), .00),
}


def write_mtl(folder):
    with (folder / "factory.mtl").open("w", newline="\n") as f:
        for name, (rgb, _) in PALETTE.items():
            f.write("newmtl %s\nKd %.3f %.3f %.3f\n\n" % (name, *rgb))
