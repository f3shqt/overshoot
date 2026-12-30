"""Shift gear. Helmet extras are in crew_body space, relative to the feet."""
from deepkit import Unit, SIDES, face, hub, prism, rim, stack, tab


def hand_pick():
    m = Unit("hand_pick")
    stack(m,"paint",0,0,-6,26,.89,.8)
    stack(m,"rubber",0,0,-5.63,2.5,1.17,1.02)
    for z in (-5.89,1.94,15.8):
        stack(m,"brass",0,0,z,z+.78,1.23)
    stack(m,"steel_dark",0,0,16.4,25,1.32,1.67)
    m.box((0,0,24.85),(5.8,3.79,4.3),"brass",chamfer=.72)
    for s in SIDES:
        prism(m,"steel",1,-1.21,1.21,[(2.2*s,26.6),(8.18*s,25.23),
                                     (9.3*s,23.12),(7*s,22.72),(2.2*s,23.71)])
        prism(m,"steel_dark",1,-1.01,1.01,[(7.7*s,25.34),(13*s,20.94),
                                            (13*s,20.63),(7*s,22.7)])
        hub(m,"steel_dark",0,1.77*s,2.05*s,24.88,1.56)
        hub(m,"lamp",0,2*s,2.14*s,24.88,.86)
        tab(m,"brass",(6.51*s,0,24.22),(.82,2.75,2.83),pitch=13*s)
    return m.bounds((-13,-2.14,-6),(13,2.14,27))


def hat_beacon():
    m = Unit("hat_beacon")
    stack(m,"steel_dark",0,0,71.21,72.85,3.65)
    stack(m,"brass",0,0,72.75,73.75,3.3)
    stack(m,"lamp",0,0,73.67,77.89,2.84,2.3)
    stack(m,"ivory",0,0,77.81,78.43,2.32,1.91)
    stack(m,"steel_dark",0,0,78.39,78.94,1.88)
    return m.clear((4,-3,63),(9,3,70.26))


def hat_fan():
    m = Unit("hat_fan")
    stack(m,"steel_dark",0,0,71.27,73.68,2.87,1.7)
    stack(m,"brass",0,0,73.47,76.6,1.15)
    rim(m,"steel_dark",2,(0,0,76.1),1.61,6.67,6.08)
    for i in range(3):
        tab(m,"screen" if i==0 else "ivory",(0,0,76.21),
            (11.91,1.62,.53),roll=27,yaw=i*60+15)
    stack(m,"brass",0,0,75.24,77.53,1.76)
    stack(m,"lamp",0,0,77.5,77.97,1.09)
    return m.clear((4,-3,63),(9,3,70.26))


def hat_spikes():
    m = Unit("hat_spikes")
    stack(m,"steel_dark",-.39,0,70.48,72.28,4.16)
    stack(m,"brass",-.39,0,72.21,73.31,4.3)
    for s in SIDES:
        m.tube((-.4,s*2.97,72.53),(-.73,s*6.69,77.12),1.78,"screen",.32,5)
        m.tube((-2.79,s*1.91,72.5),(-5.78,s*3.04,76.42),1.39,"ivory",.15,5)
    stack(m,"screen",-.32,0,72.65,77.38,2.34,1.57)
    stack(m,"ivory",-.32,0,77.25,80.77,1.58,.09)
    return m.clear((4,-3,63),(9,3,70.26))


def gold_goggles():
    m = Unit("gold_goggles")
    tab(m,"brass",(7.52,0,62.9),(.72,8.31,.89))
    for s in SIDES:
        tab(m,"brass",(4.15,s*4.73,62.9),(6.27,1.04,1.62),yaw=-s*21)
        face(m,"steel_dark",6.27,7.51,s*2.18,62.87,2.13,n=12)
        face(m,"brass",7.45,8.41,s*2.18,62.87,2.11,n=12)
        face(m,"ivory",8.32,8.53,s*2.18,62.87,1.71,n=12)
        face(m,"rubber",8.48,8.63,s*2.18,62.87,1.52,n=12)
        tab(m,"lamp",(8.66,s*2.18-.07,63.19),(.14,1.99,.33),roll=-28)
    return m.clear((4,-3,65.05),(9,3,70.26))


def spark(m, x, y, z):
    for a in (0,60,-60):
        tab(m,"lamp",(x,y,z),(2.5,.71,.66),pitch=a)
    stack(m,"ivory",x,y,z-.53,z+.53,.81)


def dynamite():
    m = Unit("dynamite")
    # Oversized arcade prop, with a faceted exclamation mark.
    stack(m,"rust",0,0,-6.5,2.46,3.15)
    for z in (-6.46,1.37):
        stack(m,"steel_dark",0,0,z,z+1.14,3.5)
    stack(m,"fire",0,0,-4.94,-4.05,3.3)
    stack(m,"fire",0,0,.12,1.08,3.31)
    stack(m,"brass",0,0,2.4,3.27,2.26,1.17)
    m.tube((0,0,3.1),(1.13,0,5.27),.45,"rubber")
    spark(m,1.13,0,5.252468)
    for s in SIDES:
        tab(m,"ivory",(3.27*s,0,-1.23),(.34,.87,1.89))
        tab(m,"ivory",(3.27*s,0,-3.14),(.34,.87,.69))
    return m.fit(7,7,13,centered=True)


def blast_pack():
    m = Unit("blast_pack")
    m.box((0,0,-.8),(13.21,11.57,10.4),"rust",chamfer=1.47)
    m.box((0,0,.18),(13.33,11.72,5.41),"steel_dark",chamfer=1)
    for s in SIDES:
        tab(m,"brass",(0,3.77*s,-.83),(13.97,1.75,10.3))
        for z in (-3.3,2.79):
            tab(m,"fire",(0,5.94*s,z),(9.95,.12,.84))
        tab(m,"rubber",(6.75*s,0,-.16),(.29,6.47,6.27))
        for e in SIDES:
            tab(m,"lamp",(6.93*s,0,-.23),(.14,.94,5.98),roll=e*43)
    m.box((0,0,4.3),(9,5.1,2.7),"steel_dark",chamfer=.6)
    for y in (-1.4,0,1.4):
        tab(m,"fire",(.1,y,5.72),(6.53,.83,.56))
    return m.fit(14,12,12,centered=True)


OUTFIT = (hand_pick, hat_beacon, hat_fan, hat_spikes, gold_goggles, dynamite, blast_pack)
 
 
def display_helmet():
    """Use only the crew head on matching accessory thumbnails."""
    from crew import helmet
    m = Unit("display_helmet")
    helmet(m)
    return m


def bounce_boots():
    """Icon-only spring boot, using the crew's tread, toe and reflective cuff."""
    from crew import shell
    m = Unit("bounce_boots")
    shell(m,"rubber",(0,0,4.75,4.32,3.62),(-.3,0,9.2,3.72,3.4))
    shell(m,"rubber",(1.76,0,3.27,6.1,3.76),(1.63,0,6.59,5.59,3.55))
    shell(m,"steel_dark",(1.68,0,2.16,6.29,3.87),(1.68,0,3.79,6.29,3.86))
    shell(m,"steel_dark",(5.48,0,3.65,2.62,3.74),(5.03,0,6.9,2.23,3.24))
    shell(m,"paint",(-.32,0,8.15,3.37,3.11),(.06,0,12.6,3.32,3.05))
    shell(m,"ivory",(-.18,0,11,3.56,3.23),(-.18,0,12.29,3.63,3.28))
    stack(m,"steel_dark",0,0,12.4,12.75,2.73)
    for x in (-1.65,5.15):
        stack(m,"brass",x,0,0,.7,2.37)
        stack(m,"screen",x,0,.6,2.23,1.89)
    for s in SIDES:
        hub(m,"brass",0,s*3.36,s*4.02,7.4,2.34)
        hub(m,"screen",0,s*3.98,s*4.26,7.4,1.58)
    return m


def reach_grip():
    """Icon-only mechanical glove and induction cuff."""
    m = Unit("reach_grip")
    m.box((1.09,0,6.51),(6.4,4.71,6.36),"paint",chamfer=1)
    m.box((1,0,3.73),(7.15,5.43,2.19),"steel_dark",chamfer=.56)
    m.box((1,0,2.31),(6.64,5.17,1.42),"brass",chamfer=.46)
    for i in range(4):
        x = -.95+1.43*i
        z = (10.34,11.46,11.16,10.49)[i]
        m.box((x,-.43,z),(1.38,3.47,5),"rubber",chamfer=.58)
        tab(m,"steel",(x,-2.09,z+.38),(1.02,.34,1.44))
    m.box((4.39,.26,7.65),(2.25,3.31,4.88),"rubber",rot=(0,26,0),chamfer=.68)
    hub(m,"steel_dark",1.21,-1.84,-2.64,6.72,2.24)
    hub(m,"screen",1.21,-2.58,-2.89,6.72,1.7)
    for s in SIDES:
        stack(m,"steel_dark",-2.27,1.24*s,3.26,7.04,1.06)
        stack(m,"screen",-2.27,1.24*s,6.95,7.65,.92)
    return m


def build_wrench():
    """Icon for the procedural spanner. Keep the profiles in sync with BuildToolArt.Forge."""
    from build_models import rotation
    m = Unit("build")

    def plate(mat, half, *points):
        prism(m, mat, 1, -half, half, points)

    stack(m, "rubber", 0, 0, -4.65, 3.7, 1.17)
    for z in (-4.5, 3):
        stack(m, "brass", 0, 0, z, z+.84, 1.31)
    plate("paint", .93, (-1.23,3.6), (1.23,3.6), (1.7,9.7), (-1.7,9.7))
    for x in (-.94, -.22, .5):
        plate("ivory", .96, (x,5.6), (x+.4,5.6), (x+.77,7.4), (x+.37,7.4))
    plate("steel", 1.14, (-2.5,8.5), (2.5,8.5), (4.6,11), (4.6,13),
          (2.05,14.3), (-2.05,14.3), (-4.6,13), (-4.6,11))
    plate("steel", 1.14, (-4.6,13), (-2.05,14.3), (-2.05,19), (-3.2,18.8), (-4.6,16.15))
    plate("steel", 1.14, (2.05,14.3), (4.6,13), (4.6,15.8), (3.1,18.15), (2.05,18.4))
    plate("paint", 1.26, (-2.33,8.86), (2.33,8.86), (4.22,11.2), (4.22,12.8),
          (2,13.91), (-2,13.91), (-4.22,12.8), (-4.22,11.2))
    plate("steel_dark", 1.34, (-2.77,10.1), (2.77,10.1), (2.77,13.1), (-2.77,13.1))
    for y in (-1.28, 1.28):
        face(m, "rubber", -2.5, 2.5, y, 11.6, .86)
        for i in range(-2, 3):
            face(m, "brass", i*.9-.34, i*.9+.34, y, 11.6, 1.03)
    angle = rotation(ry=45, rz=21)
    m.verts = [angle @ p for p in m.verts]
    return m


GEAR_ICONS = {"bounce_boots":bounce_boots, "reach_grip":reach_grip, "build":build_wrench}
