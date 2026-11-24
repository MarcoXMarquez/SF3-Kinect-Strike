"""
Generador de Presentación PowerPoint (.pptx) Profesional e Institucional (UNSA)
Proyecto: KINECT STRIKE 2D
Salida principal: Escritorio del usuario (Presentacion_Avance_KINECT_STRIKE_2D.pptx)
Copia sincronizada: Docs/Presentacion_Avance_KINECT_STRIKE_2D.pptx
"""

import os
import shutil
import cv2
import numpy as np

from pptx import Presentation
from pptx.util import Inches, Pt
from pptx.dml.color import RGBColor
from pptx.enum.text import PP_ALIGN, MSO_ANCHOR
from pptx.enum.shapes import MSO_SHAPE

ROOT_DIR = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
IMG_DIR = os.path.join(ROOT_DIR, "Docs", "Presentacion_Avance", "img")
UP_DIR = os.path.join(IMG_DIR, "upscaled_ppt")
os.makedirs(UP_DIR, exist_ok=True)

DESKTOP_DIR = os.path.join(os.path.expanduser("~"), "Desktop")
OUT_FILENAME = "Presentacion_Avance_KINECT_STRIKE_2D.pptx"
OUT_DESKTOP = os.path.join(DESKTOP_DIR, OUT_FILENAME)
OUT_DOCS = os.path.join(ROOT_DIR, "Docs", OUT_FILENAME)

# =============================================================================
# PALETA DE COLORES EDITORIAL / INSTITUCIONAL UNSA
# =============================================================================
C_WHITE       = RGBColor(255, 255, 255)
C_SURFACE     = RGBColor(248, 250, 252)  # #F8FAFC
C_SURFACE_ALT = RGBColor(241, 245, 249)  # #F1F5F9
C_BORDER      = RGBColor(203, 213, 225)  # #CBD5E1
C_BORDER_SOFT = RGBColor(226, 232, 240)  # #E2E8F0

C_NAVY        = RGBColor(15, 41, 66)     # #0F2942 (Azul Marino Institucional)
C_NAVY_MID    = RGBColor(30, 58, 95)     # #1E3A5F
C_GARNET      = RGBColor(153, 27, 27)    # #991B1B (Granate Institucional UNSA)
C_GARNET_BG   = RGBColor(254, 242, 242)  # #FEF2F2
C_BLUE        = RGBColor(29, 78, 216)    # #1D4ED8
C_BLUE_BG     = RGBColor(239, 246, 255)  # #EFF6FF
C_EMERALD     = RGBColor(4, 120, 87)     # #047857
C_EMERALD_BG  = RGBColor(236, 253, 245)  # #ECFDF5

C_TEXT_DARK   = RGBColor(15, 23, 42)     # #0F172A
C_TEXT_BODY   = RGBColor(51, 65, 85)     # #334155
C_TEXT_MUTED  = RGBColor(100, 116, 139)  # #64748B

SLIDE_W = Inches(13.333)
SLIDE_H = Inches(7.500)


# =============================================================================
# UTILIDADES DE IMAGEN Y FORMAS NATIVAS POWERPOINT
# =============================================================================
def upscale_pixel_sprite(filename: str, scale: int = 5) -> str:
    """Escala sprites pixel-art con INTER_NEAREST para nitidez perfecta en PowerPoint."""
    src = os.path.join(IMG_DIR, filename)
    dst = os.path.join(UP_DIR, filename)
    if not os.path.exists(src):
        return src
    img = cv2.imread(src, cv2.IMREAD_UNCHANGED)
    if img is None:
        return src
    h, w = img.shape[:2]
    up = cv2.resize(img, (w * scale, h * scale), interpolation=cv2.INTER_NEAREST)
    cv2.imwrite(dst, up)
    return dst


def add_picture_fit(slide, img_path: str, x: float, y: float, max_w: float, max_h: float):
    """Inserta una imagen centrada en (x, y, max_w, max_h) respetando su proporción exacta."""
    if not os.path.exists(img_path):
        return None
    img = cv2.imread(img_path, cv2.IMREAD_UNCHANGED)
    if img is None:
        return None
    ih, iw = img.shape[:2]
    aspect = iw / float(ih)
    box_aspect = max_w / float(max_h)

    if aspect >= box_aspect:
        w = max_w
        h = max_w / aspect
    else:
        h = max_h
        w = max_h * aspect

    px = x + (max_w - w) / 2.0
    py = y + (max_h - h) / 2.0
    return slide.shapes.add_picture(img_path, Inches(px), Inches(py), Inches(w), Inches(h))


def add_rect(slide, x, y, w, h, fill_rgb=C_SURFACE, border_rgb=C_BORDER_SOFT, border_pt=1.0, rounded=False):
    shape_type = MSO_SHAPE.ROUNDED_RECTANGLE if rounded else MSO_SHAPE.RECTANGLE
    shp = slide.shapes.add_shape(shape_type, Inches(x), Inches(y), Inches(w), Inches(h))
    if rounded and len(shp.adjustments) > 0:
        shp.adjustments[0] = 0.04
    shp.fill.solid()
    shp.fill.fore_color.rgb = fill_rgb
    if border_rgb is not None and border_pt > 0:
        shp.line.color.rgb = border_rgb
        shp.line.width = Pt(border_pt)
    else:
        shp.line.fill.background()
    shp.shadow.inherit = False
    return shp


def add_accent_card(slide, x, y, w, h, accent_rgb=C_NAVY, fill_rgb=C_SURFACE):
    card = add_rect(slide, x, y, w, h, fill_rgb=fill_rgb, border_rgb=C_BORDER_SOFT, border_pt=1.0, rounded=True)
    add_rect(slide, x, y + 0.06, 0.065, h - 0.12, fill_rgb=accent_rgb, border_rgb=None, border_pt=0)
    return card


def add_textbox(slide, x, y, w, h, word_wrap=True, anchor=MSO_ANCHOR.TOP):
    tb = slide.shapes.add_textbox(Inches(x), Inches(y), Inches(w), Inches(h))
    tf = tb.text_frame
    tf.word_wrap = word_wrap
    tf.vertical_anchor = anchor
    tf.margin_left = Inches(0.04)
    tf.margin_right = Inches(0.04)
    tf.margin_top = Inches(0.02)
    tf.margin_bottom = Inches(0.02)
    return tf


def set_run(run, text, size=12, bold=False, italic=False, color=C_TEXT_BODY, font="Segoe UI"):
    run.text = text
    run.font.name = font
    run.font.size = Pt(size)
    run.font.bold = bold
    run.font.italic = italic
    run.font.color.rgb = color


def add_para(tf, parts, space_before=0, space_after=4, align=PP_ALIGN.LEFT, first=False):
    p = tf.paragraphs[0] if first else tf.add_paragraph()
    p.alignment = align
    p.space_before = Pt(space_before)
    p.space_after = Pt(space_after)
    for part in parts:
        text = part[0]
        size = part[1] if len(part) > 1 else 12
        bold = part[2] if len(part) > 2 else False
        color = part[3] if len(part) > 3 else C_TEXT_BODY
        font = part[4] if len(part) > 4 else "Segoe UI"
        italic = part[5] if len(part) > 5 else False
        r = p.add_run()
        set_run(r, text, size=size, bold=bold, italic=italic, color=color, font=font)
    return p


def decorate_master_chrome(slide, page_idx: int, total_pages: int, footer_section: str):
    """Aplica fondo blanco limpio, cinta institucional superior y pie de página numerado."""
    bg = slide.background
    bg.fill.solid()
    bg.fill.fore_color.rgb = C_WHITE

    # Cinta superior institucional (72% Navy + 28% Granate UNSA)
    add_rect(slide, 0, 0, 9.60, 0.085, fill_rgb=C_NAVY, border_rgb=None)
    add_rect(slide, 9.60, 0, 3.733, 0.085, fill_rgb=C_GARNET, border_rgb=None)

    # Barra inferior de pie de página
    add_rect(slide, 0, 7.06, 13.333, 0.44, fill_rgb=C_SURFACE, border_rgb=C_BORDER_SOFT, border_pt=0.75)
    tf_foot = add_textbox(slide, 0.55, 7.11, 10.2, 0.32, anchor=MSO_ANCHOR.MIDDLE)
    add_para(tf_foot, [
        ("KINECT STRIKE 2D", 9.5, True, C_NAVY),
        (f"   |   {footer_section}", 9.5, False, C_TEXT_MUTED),
    ], space_after=0, first=True)

    # Badge de número de página
    add_rect(slide, 11.95, 7.12, 0.83, 0.30, fill_rgb=C_SURFACE_ALT, border_rgb=C_BORDER, border_pt=0.75, rounded=True)
    tf_pg = add_textbox(slide, 11.95, 7.12, 0.83, 0.30, anchor=MSO_ANCHOR.MIDDLE)
    add_para(tf_pg, [(f"{page_idx:02d} / {total_pages:02d}", 9.5, True, C_NAVY, "Consolas")],
             space_after=0, align=PP_ALIGN.CENTER, first=True)


def add_slide_header(slide, eyebrow: str, title_main: str, title_accent: str, right_badge: str):
    tf = add_textbox(slide, 0.55, 0.22, 8.8, 0.85)
    add_para(tf, [(eyebrow.upper(), 10, True, C_GARNET)], space_after=2, first=True)
    add_para(tf, [
        (title_main + " ", 22, True, C_NAVY),
        (title_accent, 22, True, C_GARNET),
    ], space_after=0)

    # Badge derecho
    bw = max(2.4, len(right_badge) * 0.092 + 0.35)
    bx = 12.78 - bw
    add_rect(slide, bx, 0.36, bw, 0.38, fill_rgb=C_BLUE_BG, border_rgb=RGBColor(191, 219, 254), border_pt=1.0, rounded=True)
    tf_b = add_textbox(slide, bx, 0.36, bw, 0.38, anchor=MSO_ANCHOR.MIDDLE)
    add_para(tf_b, [(right_badge, 10, True, C_NAVY_MID)], space_after=0, align=PP_ALIGN.CENTER, first=True)

    # Línea divisoria limpia
    add_rect(slide, 0.55, 1.08, 12.23, 0.02, fill_rgb=C_BORDER_SOFT, border_rgb=None)


def style_table_cell(cell, text, size=10, bold=False, color=C_TEXT_BODY, bg_rgb=None, align=PP_ALIGN.LEFT, font="Segoe UI"):
    if bg_rgb is not None:
        cell.fill.solid()
        cell.fill.fore_color.rgb = bg_rgb
    cell.vertical_anchor = MSO_ANCHOR.MIDDLE
    cell.margin_left = Inches(0.08)
    cell.margin_right = Inches(0.08)
    cell.margin_top = Inches(0.04)
    cell.margin_bottom = Inches(0.04)
    tf = cell.text_frame
    tf.word_wrap = True
    p = tf.paragraphs[0]
    p.alignment = align
    p.space_before = Pt(0)
    p.space_after = Pt(0)
    r = p.add_run()
    set_run(r, text, size=size, bold=bold, color=color, font=font)


# =============================================================================
# CONSTRUCCIÓN DE LAS 9 DIAPOSITIVAS
# =============================================================================
def build_presentation():
    prs = Presentation()
    prs.slide_width = SLIDE_W
    prs.slide_height = SLIDE_H
    blank_layout = prs.slide_layouts[6]
    TOTAL = 9

    # Pre-escalar sprites pixel-art (nitidez perfecta en PowerPoint)
    sp_chun = upscale_pixel_sprite("char_chunli.png")
    sp_ryu  = upscale_pixel_sprite("char_ryu.png")
    sp_ken  = upscale_pixel_sprite("char_ken.png")
    pose_sprites = {
        k: upscale_pixel_sprite(f"pose_{k}.png")
        for k in ("idle", "punch_right", "punch_left", "kick_right", "kick_left", "crouch", "block")
    }

    # -------------------------------------------------------------------------
    # DIAPOSITIVA 1: CARÁTULA OFICIAL CON INTEGRANTES
    # -------------------------------------------------------------------------
    s1 = prs.slides.add_slide(blank_layout)
    decorate_master_chrome(s1, 1, TOTAL, "Universidad Nacional de San Agustín de Arequipa · Ingeniería de Sistemas")

    # Bloque izquierdo institucional
    add_rect(s1, 0.55, 0.52, 0.07, 0.92, fill_rgb=C_GARNET, border_rgb=None)
    tf_u = add_textbox(s1, 0.72, 0.50, 6.6, 0.98)
    add_para(tf_u, [("UNIVERSIDAD NACIONAL DE SAN AGUSTÍN DE AREQUIPA", 12, True, C_NAVY)], space_after=2, first=True)
    add_para(tf_u, [("Facultad de Ingeniería de Producción y Servicios", 11, True, C_TEXT_BODY)], space_after=2)
    add_para(tf_u, [("Escuela Profesional de Ingeniería de Sistemas", 10.5, False, C_TEXT_MUTED)], space_after=0)

    # Pill de asignatura
    add_rect(s1, 0.55, 1.66, 4.45, 0.34, fill_rgb=C_GARNET_BG, border_rgb=RGBColor(254, 202, 202), border_pt=1.0, rounded=True)
    tf_c = add_textbox(s1, 0.55, 1.66, 4.45, 0.34, anchor=MSO_ANCHOR.MIDDLE)
    add_para(tf_c, [("LABORATORIO DE DESARROLLO DE SOFTWARE PARA JUEGOS", 9.5, True, C_GARNET)],
             space_after=0, align=PP_ALIGN.CENTER, first=True)

    # Título principal del proyecto
    tf_t = add_textbox(s1, 0.55, 2.12, 6.8, 2.85)
    add_para(tf_t, [
        ("KINECT STRIKE ", 38, True, C_NAVY),
        ("2D", 38, True, C_GARNET),
    ], space_after=8, first=True)
    add_para(tf_t, [(
        "Avance de Proyecto: Física Predictiva Balística, Navegación por Waypoints "
        "y Control Corporal con Azure Kinect DK",
        15, True, C_NAVY_MID
    )], space_after=10)
    add_para(tf_t, [(
        "Integración en Unity 6 de un motor de combate bidimensional (100 PPU / 14 FPS) con agentes "
        "autónomos de patrullaje por grafos y máquina de estados, balística predictiva discreta libre "
        "de deriva y clasificación somatosensorial de 7 poses definidas acelerada en GPU.",
        11.5, False, C_TEXT_BODY
    )], space_after=0)

    # Tarjetas inferiores de metadatos (Docentes y Stack)
    add_rect(s1, 0.55, 5.25, 3.35, 1.05, fill_rgb=C_SURFACE, border_rgb=C_BORDER, border_pt=1.0, rounded=True)
    tf_m1 = add_textbox(s1, 0.68, 5.34, 3.10, 0.88)
    add_para(tf_m1, [("DOCENTES ASESORES", 9, True, C_GARNET)], space_after=4, first=True)
    add_para(tf_m1, [("Dr. José Sulla Torres", 11, True, C_NAVY)], space_after=2)
    add_para(tf_m1, [("Mg. Roxana Limache", 11, True, C_NAVY)], space_after=0)

    add_rect(s1, 4.05, 5.25, 3.30, 1.05, fill_rgb=C_SURFACE, border_rgb=C_BORDER, border_pt=1.0, rounded=True)
    tf_m2 = add_textbox(s1, 4.18, 5.34, 3.05, 0.88)
    add_para(tf_m2, [("TECNOLOGÍAS CLAVE", 9, True, C_GARNET)], space_after=4, first=True)
    add_para(tf_m2, [("Unity 6 (C#) · Box2D Discreto", 10.5, True, C_NAVY)], space_after=2)
    add_para(tf_m2, [("Azure Kinect DK · RTX 3050 ML", 10.5, True, C_NAVY)], space_after=0)

    # Panel Derecho: Integrantes del Equipo
    add_rect(s1, 7.62, 0.52, 5.16, 5.80, fill_rgb=C_SURFACE, border_rgb=C_BORDER, border_pt=1.0, rounded=True)
    add_rect(s1, 7.62, 0.52, 5.16, 0.08, fill_rgb=C_NAVY, border_rgb=None)

    tf_th = add_textbox(s1, 7.85, 0.72, 4.70, 0.42)
    add_para(tf_th, [("INTEGRANTES DEL EQUIPO DESARROLLADOR", 11.5, True, C_NAVY)], space_after=0, first=True)

    members = [
        ("Callo Quispe, Kevin", "kcalloc@unsa.edu.pe",
         "Pipeline Azure Kinect DK, Clasificador ML 3D, Red UDP e Interfaz", sp_chun),
        ("Marquez Herrera, Marco", "mmarquezhe@unsa.edu.pe",
         "Arquitectura Core 2D, Máquina de Estados de Combate y Modo Historia", sp_ryu),
        ("Puma Apaza, Sebastian", "spumaap@unsa.edu.pe",
         "Escenarios Parallax 2.5D, Física Predictiva Balística y Audio", sp_ken),
    ]
    for idx, (m_name, m_mail, m_role, m_sprite) in enumerate(members):
        cy = 1.28 + idx * 1.62
        add_rect(s1, 7.85, cy, 4.70, 1.44, fill_rgb=C_WHITE, border_rgb=C_BORDER_SOFT, border_pt=1.0, rounded=True)
        add_rect(s1, 8.00, cy + 0.16, 0.96, 1.12, fill_rgb=C_SURFACE_ALT, border_rgb=C_BORDER, border_pt=0.75, rounded=True)
        add_picture_fit(s1, m_sprite, 8.05, cy + 0.20, 0.86, 1.04)

        tf_mem = add_textbox(s1, 9.10, cy + 0.14, 3.32, 1.18)
        add_para(tf_mem, [(m_name, 13, True, C_NAVY)], space_after=2, first=True)
        add_para(tf_mem, [(m_mail, 10, True, C_BLUE, "Consolas")], space_after=4)
        add_para(tf_mem, [(m_role, 9.8, False, C_TEXT_BODY)], space_after=0)

    # -------------------------------------------------------------------------
    # DIAPOSITIVA 2: ÍNDICE DE CONTENIDOS
    # -------------------------------------------------------------------------
    s2 = prs.slides.add_slide(blank_layout)
    decorate_master_chrome(s2, 2, TOTAL, "Índice General de la Exposición")
    add_slide_header(s2, "Estructura de Contenidos", "Índice General de la", "Presentación", "5 Bloques Temáticos")

    idx_cards = [
        ("01", "Resumen de la Primera Entrega",
         "Cimientos arquitectónicos en Unity: pipeline de sprites pixel-perfect (100 PPU / 14 FPS), plantel de luchadores, "
         "escenarios 2.5D con Parallax, menú principal arcade, modo historia e interfaz desacoplada IFighterInput.",
         "Base Consolidada  ·  14 FPS / 100 PPU  ·  3 Arenas", C_NAVY),
        ("02", "Navegación por Waypoints y Sigilo (FSM)",
         "Desarrollo del minijuego táctico Dojo Stealth: topologías de recorrido Loop (6 nodos) y PingPong (4 nodos), "
         "máquina de estados finitos (FSM) de 4 fases para guardias autónomos y shaders 2D procedimentales.",
         "Entrega Actual  ·  WaypointCircuit.cs  ·  FSM Reactiva", C_GARNET),
        ("03", "Física Predictiva y Balística Parabólica",
         "Motor balístico determinista en Neon Siege: emulación exacta del integrador Euler semi-implícito de Box2D "
         "(Δt = 0.02 s), eliminación de deriva discreta e intercepción futura con escudos periódicos.",
         "Entrega Actual  ·  SiegeBallistics.cs  ·  Error 0.000 m", C_GARNET),
        ("04", "Control Corporal con Azure Kinect DK y 7 Poses ML",
         "Aceleración automática en GPU NVIDIA RTX 3050 (30.1 FPS), cadena de filtrado articular 3D, clasificador Random "
         "Forest de 44 atributos estáticos y sincronización 1 a 1 con las 7 poses definidas en los personajes.",
         "Entrega Actual  ·  RTX 3050 DirectML  ·  95.92% Exactitud", C_NAVY),
    ]

    for i, (num, c_title, c_desc, c_tags, acc_col) in enumerate(idx_cards):
        col = i % 2
        row = i // 2
        cx = 0.55 + col * 6.24
        cy = 1.26 + row * 2.12
        cw, ch = 5.98, 1.98

        add_accent_card(s2, cx, cy, cw, ch, accent_rgb=acc_col, fill_rgb=C_SURFACE)
        add_rect(s2, cx + 0.22, cy + 0.22, 0.66, 0.66, fill_rgb=acc_col, border_rgb=None, rounded=True)
        tf_n = add_textbox(s2, cx + 0.22, cy + 0.22, 0.66, 0.66, anchor=MSO_ANCHOR.MIDDLE)
        add_para(tf_n, [(num, 16.5, True, C_WHITE)], space_after=0, align=PP_ALIGN.CENTER, first=True)

        tf_b = add_textbox(s2, cx + 1.04, cy + 0.16, cw - 1.20, ch - 0.28)
        add_para(tf_b, [(c_title, 13.5, True, C_NAVY)], space_after=4, first=True)
        add_para(tf_b, [(c_desc, 10.2, False, C_TEXT_BODY)], space_after=6)
        add_para(tf_b, [(c_tags, 9.3, True, acc_col)], space_after=0)

    # Bloque 05 de ancho completo: Trabajo por Terminar y Cierre
    add_accent_card(s2, 0.55, 5.52, 12.22, 1.30, accent_rgb=C_EMERALD, fill_rgb=C_SURFACE)
    add_rect(s2, 0.77, 5.84, 0.66, 0.66, fill_rgb=C_EMERALD, border_rgb=None, rounded=True)
    tf_n5 = add_textbox(s2, 0.77, 5.84, 0.66, 0.66, anchor=MSO_ANCHOR.MIDDLE)
    add_para(tf_n5, [("05", 16.5, True, C_WHITE)], space_after=0, align=PP_ALIGN.CENTER, first=True)

    tf_b5 = add_textbox(s2, 1.59, 5.64, 10.95, 1.06, anchor=MSO_ANCHOR.MIDDLE)
    add_para(tf_b5, [
        ("Trabajo por Terminar y Cierre del Proyecto   ", 13.5, True, C_NAVY),
        ("Próximos Pasos  ·  Sprints 5 y 6  ·  Meta: 01 Dic 2026", 9.5, True, C_EMERALD),
    ], space_after=4, first=True)
    add_para(tf_b5, [(
        "Hoja de ruta pendiente rumbo a la sustentación final: entrenamiento de oponente IA adaptativo (ML-Agents / PPO), "
        "persistencia local SQLite con estadísticas post-combate, pulido arcade completo, ejecutable .exe a 60 FPS y conclusiones.",
        10.2, False, C_TEXT_BODY
    )], space_after=0)

    # -------------------------------------------------------------------------
    # DIAPOSITIVA 3: RESUMEN DE LA PRIMERA ENTREGA
    # -------------------------------------------------------------------------
    s3 = prs.slides.add_slide(blank_layout)
    decorate_master_chrome(s3, 3, TOTAL, "Sección 01: Resumen de la Primera Entrega")
    add_slide_header(s3, "Sección 01 · Antecedentes Consolidados", "Resumen de la", "Primera Entrega", "Núcleo Jugable 2D + Escenas")

    # Tarjeta Izquierda 1
    add_accent_card(s3, 0.55, 1.32, 6.05, 2.68, accent_rgb=C_NAVY)
    tf_s3a = add_textbox(s3, 0.78, 1.44, 5.65, 2.45)
    add_para(tf_s3a, [("1. Núcleo Gráfico y Combate 2D Pixel-Perfect", 13.5, True, C_NAVY)], space_after=8, first=True)
    add_para(tf_s3a, [
        ("• Pipeline de Sprites: ", 11, True, C_TEXT_DARK),
        ("Importador automático (SF3AutoSpriteImporter) a 100 PPU, filtro Point sin compresión y pivote BottomCenter.", 11, False, C_TEXT_BODY),
    ], space_after=6)
    add_para(tf_s3a, [
        ("• Animación Fiel a 14 FPS: ", 11, True, C_TEXT_DARK),
        ("Reproducción directa sin asignaciones GC (SpriteFrameAnimator / animator.Play) y colisionadores FighterHitbox / Hurtbox.", 11, False, C_TEXT_BODY),
    ], space_after=6)
    add_para(tf_s3a, [
        ("• Plantel Integrado: ", 11, True, C_TEXT_DARK),
        ("Luchadores Ryu, Ken, Chun-Li y Urien con golpes normales, especiales, guardia y agachado.", 11, False, C_TEXT_BODY),
    ], space_after=0)

    # Tarjeta Izquierda 2
    add_accent_card(s3, 0.55, 4.16, 6.05, 2.68, accent_rgb=C_GARNET)
    tf_s3b = add_textbox(s3, 0.78, 4.28, 5.65, 2.45)
    add_para(tf_s3b, [("2. Arenas 2.5D con Parallax, Menú e IFighterInput", 13.5, True, C_NAVY)], space_after=8, first=True)
    add_para(tf_s3b, [
        ("• 3 Escenarios Multicapa: ", 11, True, C_TEXT_DARK),
        ("Suzaku Castle (Japón), Crowded Street (China) y Olympian Tomb (Grecia) con ParallaxBackground y FightHUD de 99 s.", 11, False, C_TEXT_BODY),
    ], space_after=6)
    add_para(tf_s3b, [
        ("• Flujo de Escenas Completo: ", 11, True, C_TEXT_DARK),
        ("Menú Principal jerárquico, Prólogo Narrativo Ryu vs Ken (StoryMode_Scene) y pantalla de carga interactiva.", 11, False, C_TEXT_BODY),
    ], space_after=6)
    add_para(tf_s3b, [
        ("• Contrato IFighterInput: ", 11, True, C_TEXT_DARK),
        ("Desacoplamiento total entre el controlador del personaje y el dispositivo de entrada.", 11, False, C_TEXT_BODY),
    ], space_after=0)

    # Columna Derecha: Captura + KPIs
    add_rect(s3, 6.82, 1.32, 5.96, 4.35, fill_rgb=C_WHITE, border_rgb=C_BORDER, border_pt=1.0, rounded=True)
    add_picture_fit(s3, os.path.join(IMG_DIR, "primera_entrega_showcase.png"), 6.94, 1.42, 5.72, 3.65)
    tf_cap3 = add_textbox(s3, 6.96, 5.14, 5.70, 0.45)
    add_para(tf_cap3, [
        ("Figura 1. ", 9.8, True, C_NAVY),
        ("Combate 2D en Crowded Street con sprites a 100 PPU, animaciones a 14 FPS y FightHUD.", 9.8, False, C_TEXT_MUTED),
    ], space_after=0, first=True)

    kpis_3 = [
        ("14 FPS", "Cadencia Pixel-Perfect", C_NAVY),
        ("3 Arenas", "Japón · China · Grecia", C_GARNET),
        ("0 Alloc GC", "Entrada IFighterInput", C_EMERALD),
    ]
    for idx, (kv, kl, kc) in enumerate(kpis_3):
        kx = 6.82 + idx * 2.02
        add_rect(s3, kx, 5.82, 1.92, 1.02, fill_rgb=C_SURFACE, border_rgb=C_BORDER_SOFT, border_pt=1.0, rounded=True)
        tf_k = add_textbox(s3, kx, 5.88, 1.92, 0.90, anchor=MSO_ANCHOR.MIDDLE)
        add_para(tf_k, [(kv, 16, True, kc)], space_after=2, align=PP_ALIGN.CENTER, first=True)
        add_para(tf_k, [(kl, 9.5, False, C_TEXT_MUTED)], space_after=0, align=PP_ALIGN.CENTER)

    # -------------------------------------------------------------------------
    # DIAPOSITIVA 4: ENTREGA ACTUAL — WAYPOINTS Y SIGILO (FSM)
    # -------------------------------------------------------------------------
    s4 = prs.slides.add_slide(blank_layout)
    decorate_master_chrome(s4, 4, TOTAL, "Sección 02: Navegación Autónoma por Waypoints y Sigilo")
    add_slide_header(s4, "Sección 02 · Desarrollo de la Entrega Actual", "Navegación por", "Waypoints y Sigilo (FSM)", "Escena: minijuegowaypoint.unity")

    # Tarjeta Topologías WaypointCircuit
    add_accent_card(s4, 0.55, 1.28, 6.15, 2.75, accent_rgb=C_NAVY)
    tf_s4 = add_textbox(s4, 0.78, 1.38, 5.75, 1.95)
    add_para(tf_s4, [("Topologías de Ruta en WaypointCircuit.cs", 13, True, C_NAVY)], space_after=6, first=True)
    add_para(tf_s4, [
        ("• Modo Loop (Ken · 6 nodos WP_A1–A6): ", 10.5, True, C_TEXT_DARK),
        ("Recorrido cíclico perimetral en dojo de 14.8 m × 8.0 m.", 10.5, False, C_TEXT_BODY),
    ], space_after=4)
    add_para(tf_s4, [
        ("• Modo PingPong (Sean · 4 nodos WP_B1–B4): ", 10.5, True, C_TEXT_DARK),
        ("Vaivén bidireccional sorteando rocas con shader RockStone2D.", 10.5, False, C_TEXT_BODY),
    ], space_after=4)
    add_para(tf_s4, [
        ("• Retorno Óptimo (GetClosestWaypointIndex): ", 10.5, True, C_TEXT_DARK),
        ("Reanuda patrulla en el nodo más cercano en 0.012 ms (0 GC).", 10.5, False, C_TEXT_BODY),
    ], space_after=0)

    # Caja de Ecuación Waypoints
    add_rect(s4, 0.78, 3.40, 5.72, 0.48, fill_rgb=C_WHITE, border_rgb=C_BORDER, border_pt=1.0)
    add_rect(s4, 0.78, 3.40, 0.06, 0.48, fill_rgb=C_GARNET, border_rgb=None)
    tf_eq4 = add_textbox(s4, 0.92, 3.40, 5.50, 0.48, anchor=MSO_ANCHOR.MIDDLE)
    add_para(tf_eq4, [
        ("Loop: i_(k+1) = (i_k + 1) mod N     |     PingPong: i_(k+1) = i_k + d_k", 11, True, C_NAVY, "Cambria"),
    ], space_after=0, first=True)

    # Tabla Nativa FSM de 4 Estados
    tbl_s4 = s4.shapes.add_table(5, 3, Inches(0.55), Inches(4.18), Inches(6.15), Inches(2.65)).table
    tbl_s4.columns[0].width = Inches(1.55)
    tbl_s4.columns[1].width = Inches(2.05)
    tbl_s4.columns[2].width = Inches(2.55)

    headers_4 = ["Estado FSM", "Condición de Entrada", "Respuesta Cinemática"]
    for c_i, h_txt in enumerate(headers_4):
        style_table_cell(tbl_s4.cell(0, c_i), h_txt, size=9.8, bold=True, color=C_WHITE, bg_rgb=C_NAVY)

    rows_4 = [
        ("Patrolling", "Inicio o fin de espera", "Avance uniforme al nodo (2.8–3.2 m/s)"),
        ("WaitingAtWaypoint", "Distancia a nodo ≤ 0.20 m", "Inspección en idle_stance (0.8–1.2 s)"),
        ("ChasingPlayer", "‖p_Ryu − p_G‖ ≤ R_d (2.3 m)", "Persecución activa Seeking (3.8–4.0 m/s)"),
        ("Alert (Captura)", "Distancia a Ryu ≤ 0.85 m", "Captura; 4 orbes abren Portal Rinnegan"),
    ]
    for r_i, r_vals in enumerate(rows_4, start=1):
        bg = C_WHITE if r_i % 2 == 1 else C_SURFACE
        for c_i, val in enumerate(r_vals):
            col_txt = C_GARNET if (c_i == 0 and r_i == 3) else (C_NAVY if c_i == 0 else C_TEXT_BODY)
            style_table_cell(tbl_s4.cell(r_i, c_i), val, size=9.5, bold=(c_i == 0), color=col_txt, bg_rgb=bg)

    # Figura Derecha Waypoints + KPIs
    add_rect(s4, 6.90, 1.28, 5.88, 4.35, fill_rgb=C_WHITE, border_rgb=C_BORDER, border_pt=1.0, rounded=True)
    add_picture_fit(s4, os.path.join(IMG_DIR, "waypoints_scene.png"), 7.02, 1.38, 5.64, 3.60)
    tf_cap4 = add_textbox(s4, 7.04, 5.04, 5.60, 0.52)
    add_para(tf_cap4, [
        ("Figura 2. ", 9.5, True, C_NAVY),
        ("Circuito exterior Loop (Ken, celeste), circuito interior PingPong (Sean, magenta), radios R_det y Portal Rinnegan.", 9.5, False, C_TEXT_MUTED),
    ], space_after=0, first=True)

    kpis_4 = [
        ("6 + 4 Nodos", "Loop & PingPong", C_NAVY),
        ("0.012 ms", "Retorno a Nodo Óptimo", C_EMERALD),
        ("4 Estados", "FSM Autónoma Reactiva", C_GARNET),
    ]
    for idx, (kv, kl, kc) in enumerate(kpis_4):
        kx = 6.90 + idx * 1.99
        add_rect(s4, kx, 5.80, 1.90, 1.02, fill_rgb=C_SURFACE, border_rgb=C_BORDER_SOFT, border_pt=1.0, rounded=True)
        tf_k = add_textbox(s4, kx, 5.86, 1.90, 0.90, anchor=MSO_ANCHOR.MIDDLE)
        add_para(tf_k, [(kv, 15, True, kc)], space_after=2, align=PP_ALIGN.CENTER, first=True)
        add_para(tf_k, [(kl, 9.2, False, C_TEXT_MUTED)], space_after=0, align=PP_ALIGN.CENTER)

    # -------------------------------------------------------------------------
    # DIAPOSITIVA 5: ENTREGA ACTUAL — FÍSICA PREDICTIVA Y BALÍSTICA
    # -------------------------------------------------------------------------
    s5 = prs.slides.add_slide(blank_layout)
    decorate_master_chrome(s5, 5, TOTAL, "Sección 03: Física Predictiva y Balística Parabólica")
    add_slide_header(s5, "Sección 03 · Desarrollo de la Entrega Actual", "Física Predictiva y", "Balística Parabólica (Neon Siege)", "SiegeBallistics.cs · Δt = 0.02 s")

    # Tarjeta Superior Izquierda: Derivación Euler Semi-Implícito
    add_accent_card(s5, 0.55, 1.28, 6.15, 3.12, accent_rgb=C_NAVY)
    tf_s5a = add_textbox(s5, 0.78, 1.38, 5.75, 1.40)
    add_para(tf_s5a, [("Integración Euler Semi-Implícita vs. Deriva Continua", 13, True, C_NAVY)], space_after=5, first=True)
    add_para(tf_s5a, [(
        "Box2D integra cuerpos rígidos a paso fijo Δt = 0.02 s (50 Hz). Usar la ecuación continua clásica "
        "acumula una deriva vertical E_y(T) = ½·g·Δt·T de 0.294 m en 3 s (mayor al radio del proyectil r = 0.14 m):",
        10.5, False, C_TEXT_BODY
    )], space_after=0)

    add_rect(s5, 0.78, 2.78, 5.72, 0.46, fill_rgb=C_WHITE, border_rgb=C_BORDER, border_pt=1.0)
    add_rect(s5, 0.78, 2.78, 0.06, 0.46, fill_rgb=C_NAVY, border_rgb=None)
    tf_eq5a = add_textbox(s5, 0.92, 2.78, 5.52, 0.46, anchor=MSO_ANCHOR.MIDDLE)
    add_para(tf_eq5a, [("Paso Box2D:   v^(n+1) = v^n + g·Δt   ,     p^(n+1) = p^n + v^(n+1)·Δt", 11, True, C_NAVY, "Cambria")],
             space_after=0, first=True)

    add_rect(s5, 0.78, 3.34, 5.72, 0.48, fill_rgb=C_WHITE, border_rgb=C_BORDER, border_pt=1.0)
    add_rect(s5, 0.78, 3.34, 0.06, 0.48, fill_rgb=C_GARNET, border_rgb=None)
    tf_eq5b = add_textbox(s5, 0.92, 3.34, 5.52, 0.48, anchor=MSO_ANCHOR.MIDDLE)
    add_para(tf_eq5b, [("Compensación Discreta:   v_0y = [D_y(t_0+T) − O_y] / T − ½·g·Δt·(N + 1)", 11, True, C_GARNET, "Cambria")],
             space_after=0, first=True)

    # Tarjeta Inferior Izquierda: Predicción Espaciotemporal
    add_accent_card(s5, 0.55, 4.54, 6.15, 2.30, accent_rgb=C_GARNET)
    tf_s5b = add_textbox(s5, 0.78, 4.64, 5.75, 2.10)
    add_para(tf_s5b, [("Intercepción Espaciotemporal y Bisección Numérica", 13, True, C_NAVY)], space_after=6, first=True)
    add_para(tf_s5b, [
        ("• Blanco Móvil Oscilante: ", 10.5, True, C_TEXT_DARK),
        ("Apunta a la coordenada futura D(t_0 + T) evaluando tiempos discretos T = N·Δt.", 10.5, False, C_TEXT_BODY),
    ], space_after=5)
    add_para(tf_s5b, [
        ("• Ventana de Escudos Aegis: ", 10.5, True, C_TEXT_DARK),
        ("Descarta trayectorias si el escudo periódico estará activo en t_0 + T o si choca con muros.", 10.5, False, C_TEXT_BODY),
    ], space_after=5)
    add_para(tf_s5b, [
        ("• Bisección (14 iteraciones): ", 10.5, True, C_TEXT_DARK),
        ("Resuelve arcos bajo y alto con error 0.000 m frente a Box2D (26/27 impactos en campaña).", 10.5, False, C_TEXT_BODY),
    ], space_after=0)

    # Figura Derecha Física Predictiva + KPIs
    add_rect(s5, 6.90, 1.28, 5.88, 4.35, fill_rgb=C_WHITE, border_rgb=C_BORDER, border_pt=1.0, rounded=True)
    add_picture_fit(s5, os.path.join(IMG_DIR, "predictive_physics.png"), 7.02, 1.38, 5.64, 3.60)
    tf_cap5 = add_textbox(s5, 7.04, 5.04, 5.60, 0.52)
    add_para(tf_cap5, [
        ("Figura 3. ", 9.5, True, C_NAVY),
        ("Parábola predicha con integración discreta (Δt = 0.02 s) superando barrera hacia la posición futura en escudo abierto.", 9.5, False, C_TEXT_MUTED),
    ], space_after=0, first=True)

    kpis_5 = [
        ("0.000 m", "Error vs. Box2D Real", C_EMERALD),
        ("0.294 m", "Deriva Continua Anulada", C_GARNET),
        ("96.3 %", "Efectividad (5 Fases)", C_NAVY),
    ]
    for idx, (kv, kl, kc) in enumerate(kpis_5):
        kx = 6.90 + idx * 1.99
        add_rect(s5, kx, 5.80, 1.90, 1.02, fill_rgb=C_SURFACE, border_rgb=C_BORDER_SOFT, border_pt=1.0, rounded=True)
        tf_k = add_textbox(s5, kx, 5.86, 1.90, 0.90, anchor=MSO_ANCHOR.MIDDLE)
        add_para(tf_k, [(kv, 15.5, True, kc)], space_after=2, align=PP_ALIGN.CENTER, first=True)
        add_para(tf_k, [(kl, 9.2, False, C_TEXT_MUTED)], space_after=0, align=PP_ALIGN.CENTER)

    # -------------------------------------------------------------------------
    # DIAPOSITIVA 6: ENTREGA ACTUAL — PIPELINE AZURE KINECT + GPU + FILTROS 3D
    # -------------------------------------------------------------------------
    s6 = prs.slides.add_slide(blank_layout)
    decorate_master_chrome(s6, 6, TOTAL, "Sección 04A: Pipeline Azure Kinect DK, GPU RTX 3050 y Filtrado 3D")
    add_slide_header(s6, "Sección 04A · Percepción Somatosensorial 3D", "Pipeline Azure Kinect DK,", "GPU RTX 3050 y Filtrado 3D", "30.1 FPS · Latencia 18.49 ms")

    pipe_steps = [
        ("PASO 01 · GPU DEDICADA", "Guardia RTX 3050",
         "Forzado automático DXGI (GpuPreference=2) sobre NVIDIA RTX 3050 (DirectML) aún en ahorro de batería (~14 ms).", C_NAVY),
        ("PASO 02 · HILO ASÍNCRONO", "Captura NFOV 30 FPS",
         "Worker no bloqueante (latest-wins) que extrae las 32 articulaciones métricas vía ctypes sin cuellos de botella.", C_GARNET),
        ("PASO 03 · FILTRADO 3D", "Mediana w=5 + Filtro 1€",
         "ConfidenceGate3D + Mediana Condicional (elimina picos ToF sin congelar golpes rápidos) + OneEuroFilter.", C_NAVY),
        ("PASO 04 · PUENTE EN RED", "UDP JSON → Unity C#",
         "Envío en 127.0.0.1:5005 hacia KinectUDPReceiver con control de secuencia (seq) e ID de disparo único.", C_GARNET),
    ]
    for idx, (st_kicker, st_title, st_desc, st_col) in enumerate(pipe_steps):
        sx = 0.55 + idx * 3.10
        add_rect(s6, sx, 1.25, 2.93, 1.62, fill_rgb=C_SURFACE, border_rgb=C_BORDER_SOFT, border_pt=1.0, rounded=True)
        add_rect(s6, sx, 1.25, 2.93, 0.06, fill_rgb=st_col, border_rgb=None)
        tf_st = add_textbox(s6, sx + 0.12, 1.36, 2.69, 1.44)
        add_para(tf_st, [(st_kicker, 8.8, True, st_col)], space_after=2, first=True)
        add_para(tf_st, [(st_title, 12, True, C_NAVY)], space_after=4)
        add_para(tf_st, [(st_desc, 9.5, False, C_TEXT_BODY)], space_after=0)

    # Tabla Izquierda: Presupuesto de Latencia
    tbl_s6 = s6.shapes.add_table(6, 3, Inches(0.55), Inches(3.06), Inches(6.20), Inches(3.75)).table
    tbl_s6.columns[0].width = Inches(3.40)
    tbl_s6.columns[1].width = Inches(1.35)
    tbl_s6.columns[2].width = Inches(1.45)

    for c_i, h_txt in enumerate(["Etapa del Pipeline (Presupuesto 33.33 ms)", "Tiempo Medio", "Estado"]):
        style_table_cell(tbl_s6.cell(0, c_i), h_txt, size=9.8, bold=True, color=C_WHITE, bg_rgb=C_NAVY)

    lat_rows = [
        ("Captura ToF + Inferencia DNN RTX 3050 (DirectML)", "14.1 – 16.6 ms", "dGPU Activa"),
        ("Cadena de Filtrado 3D + Extracción 44 Features", "0.82 ms", "Vectorizado"),
        ("Inferencia Random Forest (200 árboles) + UDP", "0.62 ms", "Baja Latencia"),
        ("Recepción Thread-Safe Unity (KinectFighterInput)", "0.45 ms", "0 Bloqueos"),
        ("Latencia Total Extremo a Extremo", "18.49 ms", "+14.84 ms Holgura"),
    ]
    for r_i, (st_n, st_t, st_s) in enumerate(lat_rows, start=1):
        is_last = (r_i == len(lat_rows))
        bg = C_EMERALD_BG if is_last else (C_WHITE if r_i % 2 == 1 else C_SURFACE)
        c0 = C_NAVY if is_last else C_TEXT_BODY
        c1 = C_EMERALD if is_last else C_NAVY
        c2 = C_EMERALD if is_last else C_GARNET
        style_table_cell(tbl_s6.cell(r_i, 0), st_n, size=9.5, bold=is_last, color=c0, bg_rgb=bg)
        style_table_cell(tbl_s6.cell(r_i, 1), st_t, size=9.5, bold=True, color=c1, bg_rgb=bg, align=PP_ALIGN.CENTER)
        style_table_cell(tbl_s6.cell(r_i, 2), st_s, size=9.2, bold=True, color=c2, bg_rgb=bg, align=PP_ALIGN.CENTER)

    # Figura Derecha Estudio Kinect
    add_rect(s6, 6.95, 3.06, 5.83, 3.75, fill_rgb=C_WHITE, border_rgb=C_BORDER, border_pt=1.0, rounded=True)
    add_picture_fit(s6, os.path.join(IMG_DIR, "kinect_7poses_studio.png"), 7.06, 3.14, 5.61, 3.08)
    tf_cap6 = add_textbox(s6, 7.08, 6.26, 5.56, 0.48)
    add_para(tf_cap6, [
        ("Figura 4. ", 9.5, True, C_NAVY),
        ("Estudio de postura en vivo sobre RTX 3050 (30 FPS): vistas frontal/sagital y probabilidades por pose.", 9.5, False, C_TEXT_MUTED),
    ], space_after=0, first=True)

    # -------------------------------------------------------------------------
    # DIAPOSITIVA 7: ENTREGA ACTUAL — CLASIFICADOR ML Y LAS 7 POSES DEFINIDAS
    # -------------------------------------------------------------------------
    s7 = prs.slides.add_slide(blank_layout)
    decorate_master_chrome(s7, 7, TOTAL, "Sección 04B: Clasificador Geométrico ML y Sincronización de las 7 Poses")
    add_slide_header(s7, "Sección 04B · Machine Learning Postural y Combate", "Clasificador ML y las", "7 Poses Definidas", "1 Pose = 1 Animación Exacta")

    # Franja Superior: Las 7 Poses Definidas con Sprites Pixel-Perfect
    poses_meta = [
        ("idle",        "1. idle",        "Base Neutral",  C_NAVY),
        ("punch_right", "2. punch_right", "1x Golpe Der.", C_GARNET),
        ("punch_left",  "3. punch_left",  "1x Golpe Izq.", C_GARNET),
        ("kick_right",  "4. kick_right",  "1x Patada Der.", C_GARNET),
        ("kick_left",   "5. kick_left",   "1x Patada Izq.", C_GARNET),
        ("crouch",      "6. crouch",      "Postura Activa", C_BLUE),
        ("block",       "7. block",       "Defensa Activa", C_EMERALD),
    ]
    for idx, (p_key, p_lbl, p_mode, p_col) in enumerate(poses_meta):
        px = 0.55 + idx * 1.765
        py = 1.24
        pw, ph = 1.65, 2.02
        add_rect(s7, px, py, pw, ph, fill_rgb=C_SURFACE, border_rgb=C_BORDER, border_pt=1.0, rounded=True)
        add_rect(s7, px + 0.10, py + 0.10, pw - 0.20, 1.22, fill_rgb=C_SURFACE_ALT, border_rgb=C_BORDER_SOFT, border_pt=0.75, rounded=True)
        add_picture_fit(s7, pose_sprites[p_key], px + 0.14, py + 0.14, pw - 0.28, 1.14)

        tf_p = add_textbox(s7, px + 0.04, py + 1.36, pw - 0.08, 0.60, anchor=MSO_ANCHOR.MIDDLE)
        add_para(tf_p, [(p_lbl, 9.5, True, C_NAVY, "Consolas")], space_after=1, align=PP_ALIGN.CENTER, first=True)
        add_para(tf_p, [(p_mode, 8.8, True, p_col)], space_after=0, align=PP_ALIGN.CENTER)

    # Tarjeta Inferior Izquierda: Descriptores y Disparo Único
    add_accent_card(s7, 0.55, 3.44, 6.20, 3.40, accent_rgb=C_NAVY)
    tf_s7 = add_textbox(s7, 0.78, 3.56, 5.80, 3.16)
    add_para(tf_s7, [("Geometría Postural Estática y Sincronización sin Bucle Continuo", 13, True, C_NAVY)], space_after=8, first=True)
    add_para(tf_s7, [
        ("• 44 Atributos Invariantes a la Velocidad: ", 10.6, True, C_TEXT_DARK),
        ("Extensión planar de brazos, elevación torácica de muñecas, asimetría vertical de tobillos y ángulos 3D normalizados por brazo (L_b) y pierna (L_p).", 10.6, False, C_TEXT_BODY),
    ], space_after=7)
    add_para(tf_s7, [
        ("• Validación en 14 Sujetos (98 Secuencias, Random Forest / ONNX): ", 10.6, True, C_TEXT_DARK),
        ("Salto del 24.5% (enfoque previo por velocidad) al 100% en poses estáticas y 95.92% ± 5.20% en validación cruzada por sujeto (GroupKFold).", 10.6, False, C_TEXT_BODY),
    ], space_after=7)
    add_para(tf_s7, [
        ("• Coincidencia 1 a 1 por Flanco (trigger_id): ", 10.6, True, C_TEXT_DARK),
        ("Calibración inicial de 1.5 s anti-falsos disparos y ejecución de 1 sola animación por cada pose de ataque (sin repetición continua); volver a idle o cambiar de pose habilita el siguiente golpe.", 10.6, False, C_TEXT_BODY),
    ], space_after=0)

    # Figura Inferior Derecha: Duelo KINECT STRIKE 2D
    add_rect(s7, 6.95, 3.44, 5.83, 3.40, fill_rgb=C_WHITE, border_rgb=C_BORDER, border_pt=1.0, rounded=True)
    add_picture_fit(s7, os.path.join(IMG_DIR, "kinect_duel_2d.png"), 7.06, 3.52, 5.61, 2.76)
    tf_cap7 = add_textbox(s7, 7.08, 6.32, 5.56, 0.46)
    add_para(tf_cap7, [
        ("Figura 5. ", 9.5, True, C_NAVY),
        ("Ejecución en Unity sincronizada con las 7 poses definidas en KinectFighterInput.cs.", 9.5, False, C_TEXT_MUTED),
    ], space_after=0, first=True)

    # -------------------------------------------------------------------------
    # DIAPOSITIVA 8: TRABAJO POR TERMINAR (SPRINTS 5 Y 6)
    # -------------------------------------------------------------------------
    s8 = prs.slides.add_slide(blank_layout)
    decorate_master_chrome(s8, 8, TOTAL, "Sección 05: Trabajo por Terminar y Hoja de Ruta Final")
    add_slide_header(s8, "Sección 05 · Hoja de Ruta Pendiente", "Trabajo por", "Terminar", "Sprints 5 y 6 · Meta: 01 Dic 2026")

    pending_cols = [
        (
            "LÍNEA 01 · MARCO (RYU / IA)",
            "IA Adaptativa y Telemetría",
            C_NAVY,
            [
                ("Grabador de Combates: ", "Culminar MatchTelemetryLogger.cs para recolectar estados y acciones reales."),
                ("Imitación y PPO (RL): ", "Entrenamiento en GPU con ML-Agents / PyTorch en 3 niveles (Easy, Medium, Hard)."),
                ("Dificultad Dinámica: ", "Integrar AdaptiveAIManager.cs para ajustar el bot según el desempeño del jugador."),
            ],
        ),
        (
            "LÍNEA 02 · KEVIN (CHUN-LI / DATOS)",
            "Persistencia SQLite y Guía Kinect",
            C_GARNET,
            [
                ("Base de Datos SQLite: ", "Implementar DatabaseManager.cs para registrar historial de rondas, tiempos y aciertos."),
                ("Pantalla de Estadísticas: ", "Resumen post-combate alimentado con métricas locales de cada sesión."),
                ("Guía Visual y Super Art: ", "Silueta orientadora Kinect integrada al HUD de pelea y Super Art de Chun-Li."),
            ],
        ),
        (
            "LÍNEA 03 · SEBASTIAN & EQUIPO",
            "Pulido Arcade y Ejecutable Final",
            C_EMERALD,
            [
                ("Selector y Anunciador: ", "Menú arcade de selección de personajes con retratos y voces (Round 1, Fight!, K.O.!)."),
                ("Super Flash y Mezcla Audio: ", "Destello cinemático en Super Arts y normalización final de pistas BGM/SFX."),
                ("Build Standalone (.exe): ", "Auditoría de integración a 60 FPS estables y pruebas finales con sensor en vivo."),
            ],
        ),
    ]

    for idx, (p_kicker, p_title, p_col, p_bullets) in enumerate(pending_cols):
        cx = 0.55 + idx * 4.15
        cy = 1.26
        cw, ch = 3.92, 3.22
        add_rect(s8, cx, cy, cw, ch, fill_rgb=C_SURFACE, border_rgb=C_BORDER_SOFT, border_pt=1.0, rounded=True)
        add_rect(s8, cx, cy, cw, 0.07, fill_rgb=p_col, border_rgb=None)

        tf_pc = add_textbox(s8, cx + 0.16, cy + 0.16, cw - 0.32, ch - 0.26)
        add_para(tf_pc, [(p_kicker, 8.8, True, p_col)], space_after=2, first=True)
        add_para(tf_pc, [(p_title, 13, True, C_NAVY)], space_after=8)
        for b_idx, (b_head, b_body) in enumerate(p_bullets):
            add_para(tf_pc, [
                ("• " + b_head, 10, True, C_TEXT_DARK),
                (b_body, 10, False, C_TEXT_BODY),
            ], space_after=(0 if b_idx == len(p_bullets) - 1 else 6))

    # Tabla Inferior: Cronograma de Cierre (Sprints 4, 5 y 6)
    tbl_s8 = s8.shapes.add_table(4, 4, Inches(0.55), Inches(4.68), Inches(12.22), Inches(2.14)).table
    tbl_s8.columns[0].width = Inches(2.25)
    tbl_s8.columns[1].width = Inches(2.05)
    tbl_s8.columns[2].width = Inches(6.12)
    tbl_s8.columns[3].width = Inches(1.80)

    for c_i, h_txt in enumerate(["Fase del Cronograma", "Periodo", "Hitos Pendientes de Integración", "Estado"]):
        style_table_cell(tbl_s8.cell(0, c_i), h_txt, size=9.8, bold=True, color=C_WHITE, bg_rgb=C_NAVY,
                         align=(PP_ALIGN.CENTER if c_i in (1, 3) else PP_ALIGN.LEFT))

    road_rows = [
        ("Cierre de Sprint 4", "Hasta 01 Nov 2026",
         "Telemetría de combates (MatchTelemetryLogger), entorno ML-Agents CUDA y Super Flash inicial.",
         "En Ejecución", C_BLUE),
        ("Sprint 5", "02 Nov – 15 Nov 2026",
         "Agentes PPO en 3 dificultades, AdaptiveAIManager, Selector de Personajes, Anunciador y SQLite.",
         "Programado", C_GARNET),
        ("Sprint 6 y Sustentación", "16 Nov – 01 Dic 2026",
         "Pantalla de estadísticas SQLite, balance de Frame Data, mezcla final de audio y Build .exe (60 FPS).",
         "Meta Final", C_EMERALD),
    ]
    for r_i, (r_phase, r_dates, r_desc, r_state, r_scol) in enumerate(road_rows, start=1):
        bg = C_EMERALD_BG if r_i == 3 else (C_WHITE if r_i % 2 == 1 else C_SURFACE)
        style_table_cell(tbl_s8.cell(r_i, 0), r_phase, size=9.8, bold=True, color=C_NAVY, bg_rgb=bg)
        style_table_cell(tbl_s8.cell(r_i, 1), r_dates, size=9.5, bold=True, color=C_TEXT_DARK, bg_rgb=bg, align=PP_ALIGN.CENTER)
        style_table_cell(tbl_s8.cell(r_i, 2), r_desc, size=9.6, bold=False, color=C_TEXT_BODY, bg_rgb=bg)
        style_table_cell(tbl_s8.cell(r_i, 3), r_state, size=9.5, bold=True, color=r_scol, bg_rgb=bg, align=PP_ALIGN.CENTER)

    # -------------------------------------------------------------------------
    # DIAPOSITIVA 9: DIAPOSITIVA DE CIERRE
    # -------------------------------------------------------------------------
    s9 = prs.slides.add_slide(blank_layout)
    decorate_master_chrome(s9, 9, TOTAL, "Cierre de la Presentación · KINECT STRIKE 2D")

    # Encabezado institucional izquierdo
    add_rect(s9, 0.55, 0.52, 0.07, 0.90, fill_rgb=C_GARNET, border_rgb=None)
    tf_c9 = add_textbox(s9, 0.72, 0.50, 6.60, 0.95)
    add_para(tf_c9, [("UNIVERSIDAD NACIONAL DE SAN AGUSTÍN DE AREQUIPA", 12, True, C_NAVY)], space_after=2, first=True)
    add_para(tf_c9, [("Escuela Profesional de Ingeniería de Sistemas", 11, True, C_TEXT_BODY)], space_after=2)
    add_para(tf_c9, [("Laboratorio de Desarrollo de Software para Juegos", 10.2, False, C_TEXT_MUTED)], space_after=0)

    # Pill de Cierre
    add_rect(s9, 0.55, 1.62, 3.65, 0.34, fill_rgb=C_GARNET_BG, border_rgb=RGBColor(254, 202, 202), border_pt=1.0, rounded=True)
    tf_p9 = add_textbox(s9, 0.55, 1.62, 3.65, 0.34, anchor=MSO_ANCHOR.MIDDLE)
    add_para(tf_p9, [("SÍNTESIS DE AVANCE Y CIERRE", 9.5, True, C_GARNET)],
             space_after=0, align=PP_ALIGN.CENTER, first=True)

    # Mensaje Principal de Cierre
    tf_hero9 = add_textbox(s9, 0.55, 2.08, 6.85, 1.55)
    add_para(tf_hero9, [
        ("¡Muchas Gracias ", 29, True, C_NAVY),
        ("por su Atención!", 29, True, C_GARNET),
    ], space_after=8, first=True)
    add_para(tf_hero9, [(
        "KINECT STRIKE 2D  ·  Sesión de Preguntas y Demostración en Vivo",
        12.5, True, C_NAVY_MID
    )], space_after=0)

    # Tarjeta de Conclusiones Clave de esta Entrega
    add_accent_card(s9, 0.55, 3.55, 6.80, 3.15, accent_rgb=C_NAVY, fill_rgb=C_SURFACE)
    tf_conc = add_textbox(s9, 0.78, 3.68, 6.40, 2.90)
    add_para(tf_conc, [("Hitos Técnicos Consolidados en esta Entrega", 13, True, C_NAVY)], space_after=8, first=True)
    add_para(tf_conc, [
        ("• Patrullaje Autónomo por Waypoints y Sigilo: ", 10.5, True, C_TEXT_DARK),
        ("Circuitos Loop (6 nodos) y PingPong (4 nodos) con FSM de 4 estados y retorno óptimo en 0.012 ms.", 10.5, False, C_TEXT_BODY),
    ], space_after=6)
    add_para(tf_conc, [
        ("• Física Predictiva Exacta sobre Box2D: ", 10.5, True, C_TEXT_DARK),
        ("Compensación discreta Euler semi-implícita (Δt = 0.02 s) con 0.000 m de error y 96.3% de efectividad.", 10.5, False, C_TEXT_BODY),
    ], space_after=6)
    add_para(tf_conc, [
        ("• Control Corporal 1 a 1 en GPU RTX 3050: ", 10.5, True, C_TEXT_DARK),
        ("Inferencia a 30.1 FPS (18.49 ms totales) y 95.92% de exactitud ML en las 7 poses definidas sin bucle continuo.", 10.5, False, C_TEXT_BODY),
    ], space_after=0)

    # Panel Derecho: Plantel + Créditos del Equipo
    add_rect(s9, 7.62, 0.52, 5.16, 6.18, fill_rgb=C_SURFACE, border_rgb=C_BORDER, border_pt=1.0, rounded=True)
    add_rect(s9, 7.62, 0.52, 5.16, 0.08, fill_rgb=C_NAVY, border_rgb=None)

    # Vitrina de los 3 luchadores principales
    add_rect(s9, 7.86, 0.78, 4.68, 2.22, fill_rgb=C_WHITE, border_rgb=C_BORDER_SOFT, border_pt=1.0, rounded=True)
    roster_trio = [
        (sp_chun, "Chun-Li"),
        (sp_ryu,  "Ryu"),
        (sp_ken,  "Ken"),
    ]
    for r_idx, (r_sp, r_lbl) in enumerate(roster_trio):
        rx = 8.06 + r_idx * 1.48
        add_rect(s9, rx, 0.92, 1.32, 1.52, fill_rgb=C_SURFACE_ALT, border_rgb=C_BORDER_SOFT, border_pt=0.75, rounded=True)
        add_picture_fit(s9, r_sp, rx + 0.10, 0.98, 1.12, 1.38)
        tf_rl = add_textbox(s9, rx, 2.48, 1.32, 0.30, anchor=MSO_ANCHOR.MIDDLE)
        add_para(tf_rl, [(r_lbl, 9.5, True, C_NAVY)], space_after=0, align=PP_ALIGN.CENTER, first=True)

    # Tarjeta de Contacto del Equipo y Asesores
    add_rect(s9, 7.86, 3.16, 4.68, 3.30, fill_rgb=C_WHITE, border_rgb=C_BORDER_SOFT, border_pt=1.0, rounded=True)
    tf_team9 = add_textbox(s9, 8.06, 3.28, 4.28, 3.06)
    add_para(tf_team9, [("EQUIPO DESARROLLADOR", 10, True, C_GARNET)], space_after=6, first=True)

    for m_name, m_mail, _, _ in members:
        add_para(tf_team9, [(m_name, 11, True, C_NAVY)], space_after=1)
        add_para(tf_team9, [(m_mail, 9.5, True, C_BLUE, "Consolas")], space_after=6)

    add_rect(s9, 8.08, 5.56, 4.24, 0.015, fill_rgb=C_BORDER_SOFT, border_rgb=None)
    tf_adv9 = add_textbox(s9, 8.06, 5.66, 4.28, 0.72)
    add_para(tf_adv9, [("DOCENTES ASESORES", 9, True, C_GARNET)], space_after=2, first=True)
    add_para(tf_adv9, [("Dr. José Sulla Torres  ·  Mg. Roxana Limache", 10.2, True, C_NAVY)], space_after=0)

    # Guardar en carpeta Docs y en Escritorio (con fallback si está abierto en PowerPoint)
    prs.save(OUT_DOCS)
    print(f"Copia guardada en proyecto:  {OUT_DOCS}")
    try:
        shutil.copyfile(OUT_DOCS, OUT_DESKTOP)
        print(f"PPTX actualizado en Escritorio: {OUT_DESKTOP}")
    except PermissionError:
        alt_desktop = os.path.join(DESKTOP_DIR, "Presentacion_Avance_KINECT_STRIKE_2D_Completa.pptx")
        shutil.copyfile(OUT_DOCS, alt_desktop)
        print(f"AVISO: '{OUT_FILENAME}' está abierto en PowerPoint; se guardó la versión de 9 diapos en: {alt_desktop}")


if __name__ == "__main__":
    build_presentation()
