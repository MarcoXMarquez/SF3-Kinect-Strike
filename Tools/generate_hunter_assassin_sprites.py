"""
Generador de Sprites Top-Down 2.5D para el Minijuego de Waypoints (Estilo Hunter Assassin).
Usa composición RGBA real (Image.alpha_composite) y supersampling 4x con filtro Lanczos.
Todos los bloques modulares de 1x1 m se exportan a 128x128 px (128 PPU = 1.000 m exacto).
"""

import os
import math
import random
from PIL import Image, ImageDraw, ImageFilter

OUTPUT_DIR = os.path.abspath("Assets/StreetFighter3_ThirdStrike/Minigames/HunterAssassin/Sprites")
os.makedirs(OUTPUT_DIR, exist_ok=True)


def new_layer(size, scale=4):
    return Image.new("RGBA", (size[0] * scale, size[1] * scale), (0, 0, 0, 0))


def merge(base, overlay):
    return Image.alpha_composite(base, overlay)


def finalize(img, path, scale=4):
    w = img.width // scale
    h = img.height // scale
    downscaled = img.resize((w, h), Image.Resampling.LANCZOS)
    downscaled.save(path, "PNG")
    print(f"Exportado: {os.path.basename(path)} ({w}x{h})")


# -------------------------------------------------------------
# 1. RYU ASESINO SIGILOSO TOP-DOWN (128x128 @ 128 PPU)
# Silueta compacta, cinta roja al viento y daga táctica plateada
# -------------------------------------------------------------
def draw_ryu_topdown(anim_phase="idle"):
    size = (128, 128)
    s = 4
    base = new_layer(size, s)
    cx, cy = 64 * s, 68 * s

    # Capa de sombra suave bajo los pies
    sh = new_layer(size, s)
    sd = ImageDraw.Draw(sh)
    sd.ellipse([cx - 22 * s, cy - 14 * s, cx + 22 * s, cy + 24 * s], fill=(0, 0, 0, 115))
    sh = sh.filter(ImageFilter.GaussianBlur(radius=3 * s))
    base = merge(base, sh)

    fg = new_layer(size, s)
    d = ImageDraw.Draw(fg)

    # Cintas rojas del hachimaki ondeando hacia atrás (+Y abajo)
    rib_shift = 0
    if anim_phase == "walk1":
        rib_shift = 4 * s
    elif anim_phase == "walk2":
        rib_shift = -4 * s

    d.polygon([
        (cx - 4 * s, cy + 10 * s),
        (cx - 12 * s + rib_shift, cy + 36 * s),
        (cx - 6 * s + rib_shift, cy + 38 * s),
        (cx - 1 * s, cy + 14 * s)
    ], fill=(220, 38, 38, 255))
    d.polygon([
        (cx + 1 * s, cy + 14 * s),
        (cx + 5 * s + rib_shift, cy + 39 * s),
        (cx + 11 * s + rib_shift, cy + 36 * s),
        (cx + 4 * s, cy + 10 * s)
    ], fill=(185, 28, 28, 255))

    # Brazos atléticos y daga táctica (orientado hacia ARRIBA -Y en imagen = +Y en Unity Sprite)
    arm_l_y = cy - 6 * s
    arm_r_y = cy - 8 * s
    if anim_phase == "walk1":
        arm_l_y -= 5 * s
        arm_r_y += 4 * s
    elif anim_phase == "walk2":
        arm_l_y += 4 * s
        arm_r_y -= 5 * s
    elif anim_phase == "attack":
        arm_r_y -= 14 * s

    # Brazo izquierdo musculoso + muñequera roja
    d.ellipse([cx - 24 * s, arm_l_y - 10 * s, cx - 11 * s, arm_l_y + 10 * s],
              fill=(218, 148, 96, 255), outline=(92, 52, 28, 255), width=2 * s)
    d.rectangle([cx - 21 * s, arm_l_y - 12 * s, cx - 13 * s, arm_l_y - 6 * s],
                fill=(200, 35, 35, 255))

    # Brazo derecho sosteniendo daga tanto plateada (estilo Hunter Assassin)
    d.ellipse([cx + 11 * s, arm_r_y - 12 * s, cx + 24 * s, arm_r_y + 9 * s],
              fill=(218, 148, 96, 255), outline=(92, 52, 28, 255), width=2 * s)
    d.rectangle([cx + 13 * s, arm_r_y - 14 * s, cx + 21 * s, arm_r_y - 8 * s],
                fill=(200, 35, 35, 255))

    # Daga / cuchillo chaku brillante apuntando hacia adelante
    knife_x = cx + 17 * s
    knife_tip_y = arm_r_y - 36 * s if anim_phase != "attack" else arm_r_y - 44 * s
    # Empuñadura oscura
    d.rectangle([knife_x - 2 * s, arm_r_y - 17 * s, knife_x + 2 * s, arm_r_y - 9 * s], fill=(30, 41, 59, 255))
    # Guarda metálica
    d.rectangle([knife_x - 5 * s, arm_r_y - 19 * s, knife_x + 5 * s, arm_r_y - 16 * s], fill=(148, 163, 184, 255))
    # Hoja afilada bicolor
    d.polygon([
        (knife_x, knife_tip_y),
        (knife_x - 4 * s, arm_r_y - 19 * s),
        (knife_x + 4 * s, arm_r_y - 19 * s)
    ], fill=(241, 245, 249, 255), outline=(71, 85, 105, 255))
    d.polygon([
        (knife_x, knife_tip_y),
        (knife_x, arm_r_y - 19 * s),
        (knife_x + 4 * s, arm_r_y - 19 * s)
    ], fill=(186, 230, 253, 255))

    # Arco de corte naranja/blanco en fase de ataque
    if anim_phase == "attack":
        slash = new_layer(size, s)
        sld = ImageDraw.Draw(slash)
        sld.arc([cx - 28 * s, cy - 56 * s, cx + 34 * s, cy - 4 * s], start=200, end=345,
                fill=(255, 237, 160, 240), width=6 * s)
        sld.arc([cx - 24 * s, cy - 52 * s, cx + 30 * s, cy - 8 * s], start=210, end=340,
                fill=(249, 115, 22, 220), width=3 * s)
        fg = merge(fg, slash)
        d = ImageDraw.Draw(fg)

    # Torso Gi Táctico Oscuro-Pizarra / Blanco Sombreado con contorno nítido
    d.ellipse([cx - 20 * s, cy - 15 * s, cx + 20 * s, cy + 15 * s],
              fill=(51, 65, 85, 255), outline=(15, 23, 42, 255), width=3 * s)
    # Solapas cruzadas del Gi de sigilo
    d.ellipse([cx - 16 * s, cy - 12 * s, cx + 16 * s, cy + 12 * s],
              fill=(71, 85, 105, 255))
    d.line([cx - 10 * s, cy - 12 * s, cx + 4 * s, cy + 10 * s], fill=(30, 41, 59, 255), width=3 * s)

    # Cabeza y cabello castaño oscuro/negro con cinta roja
    hy = cy - 2 * s
    d.ellipse([cx - 12 * s, hy - 12 * s, cx + 12 * s, hy + 12 * s],
              fill=(30, 27, 24, 255), outline=(10, 10, 12, 255), width=2 * s)
    # Cinta frontal roja
    d.arc([cx - 12 * s, hy - 11 * s, cx + 12 * s, hy + 9 * s], start=195, end=345,
          fill=(239, 68, 68, 255), width=4 * s)

    return merge(base, fg)


def draw_ryu_dead():
    size = (128, 128)
    s = 4
    base = new_layer(size, s)
    d = ImageDraw.Draw(base)
    cx, cy = 64 * s, 64 * s
    d.ellipse([cx - 34 * s, cy - 22 * s, cx + 34 * s, cy + 22 * s], fill=(153, 27, 27, 215))
    d.ellipse([cx - 24 * s, cy - 13 * s, cx + 24 * s, cy + 13 * s],
              fill=(51, 65, 85, 255), outline=(15, 23, 42, 255), width=2 * s)
    d.ellipse([cx - 11 * s, cy - 22 * s, cx + 11 * s, cy - 4 * s], fill=(30, 27, 24, 255))
    d.line([cx - 9 * s, cy - 16 * s, cx + 9 * s, cy - 16 * s], fill=(220, 38, 38, 255), width=3 * s)
    return base


# -------------------------------------------------------------
# 2. GUARDIA PATRULLERO TOP-DOWN (128x128 @ 128 PPU)
# Uniforme táctico azul, gorra/boina roja-dorada, fusil con linterna
# -------------------------------------------------------------
def draw_guard_topdown(anim_phase="idle"):
    size = (128, 128)
    s = 4
    base = new_layer(size, s)
    cx, cy = 64 * s, 70 * s

    sh = new_layer(size, s)
    sd = ImageDraw.Draw(sh)
    sd.ellipse([cx - 24 * s, cy - 14 * s, cx + 24 * s, cy + 24 * s], fill=(0, 0, 0, 120))
    sh = sh.filter(ImageFilter.GaussianBlur(radius=3 * s))
    base = merge(base, sh)

    fg = new_layer(size, s)
    d = ImageDraw.Draw(fg)

    arm_l_y = cy - 11 * s
    arm_r_y = cy - 11 * s
    if anim_phase == "walk1":
        arm_l_y -= 4 * s
        arm_r_y += 4 * s
    elif anim_phase == "walk2":
        arm_l_y += 4 * s
        arm_r_y -= 4 * s

    # Hombros y uniforme azul táctico
    d.ellipse([cx - 24 * s, cy - 17 * s, cx + 24 * s, cy + 17 * s],
              fill=(37, 99, 235, 255), outline=(15, 23, 42, 255), width=3 * s)
    # Chaleco antibalas oscuro central
    d.rounded_rectangle([cx - 15 * s, cy - 13 * s, cx + 15 * s, cy + 12 * s],
                        radius=6 * s, fill=(30, 41, 59, 255))

    # Brazos sosteniendo el rifle
    d.ellipse([cx - 22 * s, arm_l_y - 12 * s, cx - 9 * s, arm_l_y + 10 * s],
              fill=(59, 130, 246, 255), outline=(15, 23, 42, 255), width=2 * s)
    d.ellipse([cx + 9 * s, arm_r_y - 12 * s, cx + 22 * s, arm_r_y + 10 * s],
              fill=(59, 130, 246, 255), outline=(15, 23, 42, 255), width=2 * s)

    # Guantes tácticos
    d.ellipse([cx - 12 * s, arm_l_y - 20 * s, cx - 3 * s, arm_l_y - 10 * s], fill=(23, 23, 23, 255))
    d.ellipse([cx + 3 * s, arm_r_y - 22 * s, cx + 12 * s, arm_r_y - 12 * s], fill=(23, 23, 23, 255))

    # Rifle de asalto apuntando hacia arriba (-Y imagen = +Y Unity)
    rx = cx + 2 * s
    d.rectangle([rx - 3 * s, cy - 52 * s, rx + 3 * s, cy - 14 * s], fill=(51, 65, 85, 255), outline=(15, 23, 42, 255), width=1 * s)
    d.rectangle([rx - 5 * s, cy - 31 * s, rx + 5 * s, cy - 15 * s], fill=(15, 23, 42, 255))
    # Lente de linterna encendido
    d.ellipse([rx + 3 * s, cy - 46 * s, rx + 8 * s, cy - 39 * s], fill=(254, 249, 195, 255))

    if anim_phase == "shoot":
        fl = new_layer(size, s)
        fd = ImageDraw.Draw(fl)
        fd.polygon([
            (rx, cy - 68 * s),
            (rx - 11 * s, cy - 50 * s),
            (rx + 11 * s, cy - 50 * s)
        ], fill=(251, 191, 36, 245))
        fd.ellipse([rx - 7 * s, cy - 62 * s, rx + 7 * s, cy - 50 * s], fill=(255, 255, 255, 255))
        fg = merge(fg, fl)
        d = ImageDraw.Draw(fg)

    # Cabeza con gorra/casco rojo y visera oscura + insignia amarilla (fiel al video)
    hy = cy - 1 * s
    # Visera frontal
    d.ellipse([cx - 11 * s, hy - 18 * s, cx + 11 * s, hy - 4 * s], fill=(23, 23, 23, 255))
    # Casco / boina roja
    d.ellipse([cx - 13 * s, hy - 13 * s, cx + 13 * s, hy + 12 * s],
              fill=(220, 38, 38, 255), outline=(127, 29, 29, 255), width=2 * s)
    # Franja/detalle amarillo superior como en Hunter Assassin
    d.ellipse([cx - 6 * s, hy - 8 * s, cx + 6 * s, hy + 3 * s], fill=(250, 204, 21, 255))

    return merge(base, fg)


def draw_guard_dead():
    size = (128, 128)
    s = 4
    base = new_layer(size, s)
    d = ImageDraw.Draw(base)
    cx, cy = 64 * s, 64 * s
    d.ellipse([cx - 24 * s, cy - 14 * s, cx + 24 * s, cy + 14 * s],
              fill=(30, 64, 175, 235), outline=(15, 23, 42, 255), width=2 * s)
    d.ellipse([cx - 12 * s, cy - 22 * s, cx + 12 * s, cy - 2 * s], fill=(185, 28, 28, 255))
    return base


# -------------------------------------------------------------
# 3. OBSTÁCULOS MODULARES 2.5D TOP-DOWN (128x128 @ 128 PPU = 1.00m x 1.00m)
# -------------------------------------------------------------
def draw_wooden_crate():
    size = (128, 128)
    s = 4
    img = new_layer(size, s)
    d = ImageDraw.Draw(img)

    # Contorno exterior oscuro (ocupa todo el bloque 1x1 m para encajar sin huecos)
    d.rectangle([0, 0, 128 * s, 128 * s], fill=(58, 28, 10, 255))
    # Cara lateral inferior 2.5D (volumen falso cenital como en el video)
    d.rectangle([3 * s, 108 * s, 125 * s, 125 * s], fill=(92, 42, 14, 255))
    # Tapa superior de madera cálida
    d.rectangle([3 * s, 3 * s, 125 * s, 110 * s], fill=(194, 106, 39, 255))

    # Tablones horizontales
    for i in range(4):
        py = (10 + i * 24) * s
        shade = (212, 122, 48, 255) if i % 2 == 0 else (198, 110, 40, 255)
        d.rectangle([10 * s, py, 118 * s, py + 21 * s], fill=shade)
        d.line([10 * s, py + 22 * s, 118 * s, py + 22 * s], fill=(133, 64, 18, 255), width=2 * s)

    # Travesaño diagonal y marco perimetral (estilo exacto del video)
    d.line([12 * s, 12 * s, 116 * s, 102 * s], fill=(146, 72, 20, 255), width=11 * s)
    d.line([12 * s, 12 * s, 116 * s, 102 * s], fill=(224, 138, 60, 255), width=7 * s)
    d.rectangle([6 * s, 6 * s, 122 * s, 108 * s], outline=(140, 68, 18, 255), width=7 * s)
    d.rectangle([8 * s, 8 * s, 120 * s, 106 * s], outline=(230, 148, 72, 255), width=2 * s)

    return img


def draw_metal_green_crate():
    """Contenedor militar verde acanalado fiel al video (t=31.4s y t=520s)."""
    size = (128, 128)
    s = 4
    img = new_layer(size, s)
    d = ImageDraw.Draw(img)

    # Base oscura metálica
    d.rectangle([0, 0, 128 * s, 128 * s], fill=(16, 42, 28, 255))
    # Frente inferior 2.5D oscuro para dar volumen 3D
    d.rectangle([3 * s, 108 * s, 125 * s, 125 * s], fill=(24, 68, 44, 255))
    # Tapa superior verde militar esmeralda
    d.rectangle([3 * s, 3 * s, 125 * s, 110 * s], fill=(46, 138, 87, 255))

    # Acanalado metálico vertical (corrugated steel ribs)
    for x in range(14, 116, 16):
        d.rectangle([x * s, 10 * s, (x + 8) * s, 102 * s], fill=(36, 114, 71, 255))
        d.line([x * s, 10 * s, x * s, 102 * s], fill=(72, 175, 116, 255), width=2 * s)

    # Marco perimetral biselado y esquineros reforzados
    d.rectangle([5 * s, 5 * s, 123 * s, 108 * s], outline=(30, 92, 56, 255), width=6 * s)
    d.line([6 * s, 6 * s, 122 * s, 6 * s], fill=(94, 198, 138, 255), width=3 * s)

    for cx, cy in [(10, 10), (118, 10), (10, 103), (118, 103)]:
        d.rectangle([(cx - 5) * s, (cy - 5) * s, (cx + 5) * s, (cy + 5) * s], fill=(22, 64, 40, 255))

    return img


def draw_concrete_wall():
    """Muro modular 1x1 m en piedra/acero pizarra con volumen 2.5D sin estiramiento."""
    size = (128, 128)
    s = 4
    img = new_layer(size, s)
    d = ImageDraw.Draw(img)

    # Borde carbón profundo
    d.rectangle([0, 0, 128 * s, 128 * s], fill=(20, 24, 31, 255))
    # Cara frontal inferior sombreada (efecto altura 2.5D como los muros del video)
    d.rectangle([3 * s, 104 * s, 125 * s, 125 * s], fill=(40, 48, 62, 255))
    # Corona superior del muro (tono azul-pizarra táctico como en t=31.4s / t=11.5s)
    d.rectangle([3 * s, 3 * s, 125 * s, 105 * s], fill=(82, 95, 122, 255))
    d.rectangle([10 * s, 10 * s, 118 * s, 98 * s], fill=(102, 116, 145, 255))
    # Brillo superior biselado
    d.line([5 * s, 5 * s, 123 * s, 5 * s], fill=(142, 158, 190, 255), width=3 * s)
    d.line([5 * s, 5 * s, 5 * s, 103 * s], fill=(125, 140, 172, 255), width=3 * s)

    return img


def draw_pillar_cover():
    """Pilar cuadrado táctico oscuro/bronce (como la grilla de pilares de cobertura en t=31.4s)."""
    size = (128, 128)
    s = 4
    img = new_layer(size, s)
    d = ImageDraw.Draw(img)

    d.rounded_rectangle([6 * s, 6 * s, 122 * s, 122 * s], radius=10 * s, fill=(28, 24, 20, 255))
    d.rounded_rectangle([10 * s, 10 * s, 118 * s, 118 * s], radius=8 * s, fill=(68, 56, 44, 255))
    d.rounded_rectangle([16 * s, 14 * s, 112 * s, 104 * s], radius=6 * s, fill=(98, 82, 66, 255))
    d.rounded_rectangle([24 * s, 22 * s, 104 * s, 96 * s], radius=4 * s, fill=(116, 98, 80, 255))
    d.line([20 * s, 16 * s, 108 * s, 16 * s], fill=(148, 128, 108, 255), width=2 * s)
    return img


# -------------------------------------------------------------
# 4. PISOS CON COMPOSICIÓN RGBA LIMPIA (256x256 @ 128 PPU = 2.00m x 2.00m)
# -------------------------------------------------------------
def draw_floor_concrete():
    """Concreto industrial gris-azulado desgastado como el piso principal del video."""
    size = (256, 256)
    s = 2
    base = Image.new("RGBA", (256 * s, 256 * s), (76, 90, 98, 255))
    d = ImageDraw.Draw(base)

    # Cuadrícula de losas de concreto 1x1 m
    for i in range(2):
        for j in range(2):
            bx, by = i * 128 * s, j * 128 * s
            tone = (82, 96, 104, 255) if (i + j) % 2 == 0 else (74, 88, 96, 255)
            d.rectangle([bx + 2 * s, by + 2 * s, bx + 126 * s, by + 126 * s], fill=tone)
            d.line([bx, by, bx + 128 * s, by], fill=(58, 70, 78, 255), width=2 * s)
            d.line([bx, by, bx, by + 128 * s], fill=(58, 70, 78, 255), width=2 * s)

    # Manchas suaves de humedad/desgaste industrial (usando alpha_composite real!)
    stain = new_layer(size, s)
    sd = ImageDraw.Draw(stain)
    rng = random.Random(404)
    for _ in range(28):
        rx = rng.randint(-20 * s, 230 * s)
        ry = rng.randint(-20 * s, 230 * s)
        rw = rng.randint(25 * s, 70 * s)
        rh = rng.randint(25 * s, 70 * s)
        col = (52, 64, 72, 42) if rng.random() < 0.6 else (98, 112, 118, 32)
        sd.ellipse([rx, ry, rx + rw, ry + rh], fill=col)
    stain = stain.filter(ImageFilter.GaussianBlur(radius=8 * s))
    return merge(base, stain)


def draw_floor_wood():
    """Piso de tablones de madera industrial (para salas interiores, como en t=31.4s)."""
    size = (256, 256)
    s = 2
    base = Image.new("RGBA", (256 * s, 256 * s), (118, 86, 56, 255))
    d = ImageDraw.Draw(base)
    plank_h = 32 * s
    for row in range(8):
        y = row * plank_h
        col = (126, 92, 60, 255) if row % 2 == 0 else (112, 80, 52, 255)
        d.rectangle([0, y, 256 * s, y + plank_h - 2 * s], fill=col)
        d.line([0, y, 256 * s, y], fill=(82, 56, 34, 255), width=2 * s)
        joint_x = ((row * 97) % 220 + 20) * s
        d.line([joint_x, y, joint_x, y + plank_h], fill=(82, 56, 34, 255), width=2 * s)
    return base


# -------------------------------------------------------------
# 5. SOMBRA AMBIENTAL, SANGRE, ONDA DE IMPACTO, GEMAS, FLECHA Y MIRA
# -------------------------------------------------------------
def draw_drop_shadow():
    size = (128, 128)
    s = 2
    sh = new_layer(size, s)
    d = ImageDraw.Draw(sh)
    d.rounded_rectangle([10 * s, 10 * s, 118 * s, 118 * s], radius=12 * s, fill=(0, 0, 0, 125))
    sh = sh.filter(ImageFilter.GaussianBlur(radius=7 * s))
    return sh


def draw_blood_splatter():
    size = (128, 128)
    s = 3
    img = new_layer(size, s)
    d = ImageDraw.Draw(img)
    cx, cy = 64 * s, 64 * s
    rng = random.Random(77)
    d.ellipse([cx - 24 * s, cy - 20 * s, cx + 24 * s, cy + 20 * s], fill=(136, 19, 24, 210))
    for _ in range(18):
        ang = rng.uniform(0, math.tau)
        dist = rng.uniform(10 * s, 46 * s)
        r = rng.uniform(3 * s, 11 * s)
        px = cx + math.cos(ang) * dist
        py = cy + math.sin(ang) * dist
        d.ellipse([px - r, py - r, px + r, py + r], fill=(153, 22, 27, 195))
    img = img.filter(ImageFilter.GaussianBlur(radius=1.2 * s))
    return img


def draw_shockwave_ring():
    size = (128, 128)
    s = 3
    img = new_layer(size, s)
    d = ImageDraw.Draw(img)
    cx, cy = 64 * s, 64 * s
    d.ellipse([cx - 54 * s, cy - 54 * s, cx + 54 * s, cy + 54 * s], outline=(249, 115, 22, 210), width=8 * s)
    d.ellipse([cx - 50 * s, cy - 50 * s, cx + 50 * s, cy + 50 * s], outline=(254, 215, 170, 245), width=3 * s)
    return img


def draw_gem_pickup():
    """Diamante celeste brillante idéntico a las gemas de Hunter Assassin (t=14.0s y t=22.0s)."""
    size = (64, 64)
    s = 4
    img = new_layer(size, s)
    d = ImageDraw.Draw(img)
    cx, cy = 32 * s, 32 * s
    pts = [(cx, cy - 22 * s), (cx + 18 * s, cy - 4 * s), (cx + 11 * s, cy + 20 * s),
           (cx - 11 * s, cy + 20 * s), (cx - 18 * s, cy - 4 * s)]
    d.polygon(pts, fill=(14, 165, 233, 255), outline=(3, 105, 161, 255))
    d.polygon([(cx, cy - 22 * s), (cx + 18 * s, cy - 4 * s), (cx, cy + 4 * s), (cx - 18 * s, cy - 4 * s)],
              fill=(125, 211, 252, 255))
    d.polygon([(cx, cy - 22 * s), (cx + 7 * s, cy - 4 * s), (cx, cy + 2 * s), (cx - 7 * s, cy - 4 * s)],
              fill=(240, 249, 255, 255))
    return img


def draw_arrow_head():
    """Punta de flecha naranja táctica al final de la ruta A* (orientada hacia +Y arriba)."""
    size = (64, 64)
    s = 4
    img = new_layer(size, s)
    d = ImageDraw.Draw(img)
    cx, cy = 32 * s, 32 * s
    pts = [(cx, 6 * s), (56 * s, 54 * s), (cx, 42 * s), (8 * s, 54 * s)]
    d.polygon(pts, fill=(255, 145, 0, 255), outline=(194, 65, 12, 255))
    return img


def draw_target_lock_ring():
    """4 corchetes tácticos naranjas/verdes bajo el guardia marcado con clic (t=12.2s)."""
    size = (128, 128)
    s = 3
    img = new_layer(size, s)
    d = ImageDraw.Draw(img)
    cx, cy = 64 * s, 64 * s
    d.ellipse([cx - 42 * s, cy - 42 * s, cx + 42 * s, cy + 42 * s], outline=(251, 146, 60, 170), width=4 * s)
    for ang_deg in [45, 135, 225, 315]:
        rad = math.radians(ang_deg)
        tx = cx + math.cos(rad) * 48 * s
        ty = cy + math.sin(rad) * 48 * s
        ix = cx + math.cos(rad) * 34 * s
        iy = cy + math.sin(rad) * 34 * s
        perp_x = -math.sin(rad) * 8 * s
        perp_y = math.cos(rad) * 8 * s
        d.polygon([(ix, iy), (tx + perp_x, ty + perp_y), (tx - perp_x, ty - perp_y)],
                  fill=(255, 158, 27, 245))
    return img


def draw_bullet_tracer():
    size = (32, 64)
    s = 4
    img = new_layer(size, s)
    d = ImageDraw.Draw(img)
    cx = 16 * s
    d.ellipse([cx - 6 * s, 4 * s, cx + 6 * s, 58 * s], fill=(249, 115, 22, 180))
    d.ellipse([cx - 3 * s, 6 * s, cx + 3 * s, 46 * s], fill=(254, 249, 195, 255))
    return img


def draw_ui_crosshair():
    size = (64, 64)
    s = 4
    img = new_layer(size, s)
    d = ImageDraw.Draw(img)
    cx, cy = 32 * s, 32 * s
    d.ellipse([cx - 23 * s, cy - 23 * s, cx + 23 * s, cy + 23 * s], outline=(15, 23, 42, 255), width=9 * s)
    d.ellipse([cx - 23 * s, cy - 23 * s, cx + 23 * s, cy + 23 * s], outline=(34, 197, 94, 255), width=5 * s)
    for dx1, dy1, dx2, dy2 in [(-29, 0, -15, 0), (15, 0, 29, 0), (0, -29, 0, -15), (0, 15, 0, 29)]:
        d.line([cx + dx1 * s, cy + dy1 * s, cx + dx2 * s, cy + dy2 * s], fill=(74, 222, 128, 255), width=5 * s)
    d.ellipse([cx - 4 * s, cy - 4 * s, cx + 4 * s, cy + 4 * s], fill=(134, 239, 172, 255))
    return img


def main():
    print("Generando sprites Hunter Assassin 2.5D Top-Down de alta fidelidad...")
    finalize(draw_ryu_topdown("idle"), os.path.join(OUTPUT_DIR, "player_topdown_idle.png"), 4)
    finalize(draw_ryu_topdown("walk1"), os.path.join(OUTPUT_DIR, "player_topdown_walk1.png"), 4)
    finalize(draw_ryu_topdown("walk2"), os.path.join(OUTPUT_DIR, "player_topdown_walk2.png"), 4)
    finalize(draw_ryu_topdown("attack"), os.path.join(OUTPUT_DIR, "player_topdown_attack.png"), 4)
    finalize(draw_ryu_dead(), os.path.join(OUTPUT_DIR, "player_topdown_dead.png"), 4)

    finalize(draw_guard_topdown("idle"), os.path.join(OUTPUT_DIR, "guard_topdown_idle.png"), 4)
    finalize(draw_guard_topdown("walk1"), os.path.join(OUTPUT_DIR, "guard_topdown_walk1.png"), 4)
    finalize(draw_guard_topdown("walk2"), os.path.join(OUTPUT_DIR, "guard_topdown_walk2.png"), 4)
    finalize(draw_guard_topdown("shoot"), os.path.join(OUTPUT_DIR, "guard_topdown_shoot.png"), 4)
    finalize(draw_guard_dead(), os.path.join(OUTPUT_DIR, "guard_topdown_dead.png"), 4)

    finalize(draw_wooden_crate(), os.path.join(OUTPUT_DIR, "crate_wood.png"), 4)
    finalize(draw_metal_green_crate(), os.path.join(OUTPUT_DIR, "crate_metal_green.png"), 4)
    finalize(draw_concrete_wall(), os.path.join(OUTPUT_DIR, "wall_concrete_topdown.png"), 4)
    finalize(draw_pillar_cover(), os.path.join(OUTPUT_DIR, "pillar_cover.png"), 4)

    finalize(draw_floor_concrete(), os.path.join(OUTPUT_DIR, "floor_concrete.png"), 2)
    finalize(draw_floor_wood(), os.path.join(OUTPUT_DIR, "floor_wood.png"), 2)

    finalize(draw_drop_shadow(), os.path.join(OUTPUT_DIR, "shadow_drop.png"), 2)
    finalize(draw_blood_splatter(), os.path.join(OUTPUT_DIR, "blood_splatter.png"), 3)
    finalize(draw_shockwave_ring(), os.path.join(OUTPUT_DIR, "shockwave_ring.png"), 3)
    finalize(draw_gem_pickup(), os.path.join(OUTPUT_DIR, "gem_pickup.png"), 4)
    finalize(draw_arrow_head(), os.path.join(OUTPUT_DIR, "arrow_head.png"), 4)
    finalize(draw_target_lock_ring(), os.path.join(OUTPUT_DIR, "target_lock_ring.png"), 3)
    finalize(draw_bullet_tracer(), os.path.join(OUTPUT_DIR, "bullet_tracer.png"), 4)
    finalize(draw_ui_crosshair(), os.path.join(OUTPUT_DIR, "ui_crosshair.png"), 4)
    print("¡Sprites completados!")


if __name__ == "__main__":
    main()
