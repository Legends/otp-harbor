"""Placement shared by the Desktop Store and website scanner composites."""


def desktop_demo_qr_bounds(size):
    if size != (1394, 1044):
        raise ValueError('Desktop scanner dimensions changed; review the scan target placement.')
    # Center a 360 px code (including its quiet zone) inside the captured reticle.
    return 517, 243, 877, 603


def android_demo_qr_bounds(size):
    # These are the reviewed scanner reticles after cropping system bars.
    if size == (1220, 2352):
        return 305, 893, 915, 1503
    if size == (1220, 2532):
        return 305, 950, 915, 1560
    raise ValueError('Android scanner dimensions changed; review the scan target placement.')
