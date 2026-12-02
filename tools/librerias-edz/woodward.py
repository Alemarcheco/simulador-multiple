"""Modelos 3D detallados de los controladores Woodward.

Woodward no publica modelos 3D descargables sin cuenta, así que se modelan a partir de las medidas de sus
especificaciones de producto (03348, 37258, 45027, 03371, 03402) y de las fotos oficiales de esas mismas fichas.
Sin logotipos: la franja donde va la marca queda lisa.

Ejes como en gen.py: X ancho, Z alto, Y hacia fuera. En la puerta, Y = 0 es la cara exterior de la chapa:
el frente sobresale (Y > 0) y la caja va por detrás (Y < 0).
"""
import math

BLACK = 0xFF1F2226; FRAME = 0xFF2A2E33; DGREY = 0xFF3C4249; MGREY = 0xFF5A6068; LGREY = 0xFFC9CDD1
PANEL = 0xFFD5D8DB; WHITE = 0xFFF2F2F2; SHEET = 0xFF8E959C; ZINC = 0xFFB4BAC0; SCREW = 0xFFB9C0C7
TB_GREEN = 0xFF2FA84F; TB_BLACK = 0xFF23272B; HOLE = 0xFF101214
KEY = 0xFF2B2F33; KEY_G = 0xFF4A5058; KEY_RED = 0xFF8E1B22; KEY_GREEN = 0xFF1E7B4A; ESD = 0xFFD32F2F
LED_G = 0xFF4CD964; LED_R = 0xFFE53935; LED_Y = 0xFFFFC107
VFD = 0xFF0F2A2A; VFD_TXT = 0xFF3FE0C8; LCD_BL = 0xFF2F5C9A; LCD_TXT = 0xFFE8F0FF
TFT = 0xFF111418; TFT_UI = 0xFF5F6B78; TFT_BAR = 0xFF2E7D32; TFT_HDR = 0xFF2E4A6B; TFT_LCD = 0xFFEDEFF0


def key(m, x, z, w, h, y, col, t=2.5, cap=None):
    """Tecla de membrana/goma: base y tapa algo más pequeña."""
    m.box(x, x + w, y, y + t * 0.6, z, z + h, col)
    m.box(x + w * 0.08, x + w * 0.92, y + t * 0.6, y + t, z + h * 0.08, z + h * 0.92, cap or col)


def text_bars(m, x0, x1, z, y, n, step, col, h=1.6, widths=None):
    """Líneas de «texto» en una pantalla (barras finas)."""
    for i in range(n):
        f = widths[i % len(widths)] if widths else 1.0
        m.box(x0, x0 + (x1 - x0) * f, y, y + 0.15, z - i * step, z - i * step + h, col)


def plug_row(m, x0, x1, y0, y1, z0, z1, n, col=TB_GREEN, face='back'):
    """Bornes enchufables en la cara trasera de la caja (los tornillos miran hacia atrás)."""
    m.box(x0, x1, y0, y1, z0, z1, col)
    pitch = (x1 - x0) / n
    for i in range(n):
        x = x0 + (i + 0.5) * pitch
        m.cyl_y(x, (z0 + z1) / 2 + (z1 - z0) * 0.18, min(1.5, pitch * 0.3), y0 - 0.4, y0 + 0.3, SCREW, 10)
        m.box(x - pitch * 0.3, x + pitch * 0.3, y0 - 0.2, y0 + 0.1, z0 + (z1 - z0) * 0.12, z0 + (z1 - z0) * 0.4, HOLE)


def rear_body(m, W, H, D, bez, inset, col, rows=2, plugs=12, side_plugs=True):
    """Caja de chapa detrás de la puerta con bornes enchufables verdes atrás y en los laterales."""
    x0, x1, z0, z1 = inset[0], W - inset[0], inset[1], H - inset[1]
    yb = -(D - bez)
    m.box(x0, x1, yb, 0, z0, z1, col)
    # bornes en la tapa trasera, en filas
    for r in range(rows):
        zc = z0 + (z1 - z0) * (r + 0.5) / rows
        plug_row(m, x0 + 12, x1 - 12, yb - 9, yb, zc - 7, zc + 7, plugs)
    # bornes en los laterales (dos bloques por lado)
    if side_plugs:
        for xs, sgn in ((x0, -1), (x1, 1)):
            for k in range(2):
                zc = z0 + (z1 - z0) * (0.3 + 0.4 * k)
                xa, xb = (xs - 9, xs) if sgn < 0 else (xs, xs + 9)
                m.box(xa, xb, yb + 8, yb + 8 + (D - bez) * 0.55, zc - 30, zc + 30, TB_GREEN)
                for j in range(6):
                    yy = yb + 8 + (j + 0.5) * (D - bez) * 0.55 / 6
                    xx = xa - 0.3 if sgn < 0 else xb
                    m.box(xx, xx + 0.3, yy - 1.2, yy + 1.2, zc + 10, zc + 13, SCREW)
    # garras de fijación a la puerta (por detrás de la chapa)
    for xs in (x0, x1):
        for zc in (z0 + (z1 - z0) * 0.2, z0 + (z1 - z0) * 0.8):
            xa, xb = (xs - 6, xs) if xs == x0 else (xs, xs + 6)
            m.box(xa, xb, -22, -3, zc - 8, zc + 8, ZINC)
            m.cyl_y((xa + xb) / 2, zc, 2.2, -45, -22, SCREW, 10)
    # tornillo de tierra
    m.cyl_y(x1 - 15, z0 + 15, 3, yb - 8, yb, SCREW, 12)


def bezel(m, W, H, bez, col, chamfer=1.5, edge=None):
    """Marco frontal con canto biselado."""
    m.box(0, W, 0, bez - chamfer, 0, H, col)
    m.box(chamfer, W - chamfer, bez - chamfer, bez, chamfer, H - chamfer, edge or col)


# ---------------------------------------------------------------- 505 / 505E / 505D
def build_505(m, W, H, D):
    """505: frente gris oscuro, visor VFD de 2 líneas × 24 caracteres, 30 teclas (especificación 03348)."""
    bez = 6
    bezel(m, W, H, bez, FRAME)
    m.box(10, W - 10, bez, bez + 0.3, 10, H - 10, DGREY)                       # lámina de membrana
    y = bez + 0.3
    # franja superior lisa (sin logo) y visor
    m.box(18, W - 18, y, y + 0.2, H - 30, H - 16, MGREY)
    dx0, dx1, dz0, dz1 = 52, 236, H - 94, H - 56
    m.box(dx0 - 6, dx1 + 6, y, y + 0.6, dz0 - 6, dz1 + 6, BLACK)              # marco del visor
    m.box(dx0, dx1, y + 0.6, y + 0.8, dz0, dz1, VFD)
    for ln in range(2):                                                         # 2 líneas de 24 caracteres
        for c in range(24):
            if (c * 7 + ln * 3) % 5 == 4: continue
            x = dx0 + 6 + c * 7.6
            m.box(x, x + 5.6, y + 0.8, y + 0.95, dz1 - 15 - ln * 16, dz1 - 6 - ln * 16, VFD_TXT)
    # flechas de desplazamiento alrededor del visor
    cz = (dz0 + dz1) / 2
    key(m, dx0 - 30, cz - 9, 18, 18, y, KEY_G)                                  # ←
    key(m, dx1 + 12, cz - 9, 18, 18, y, KEY_G)                                  # →
    key(m, (dx0 + dx1) / 2 - 12, dz1 + 8, 24, 9, y, KEY_G)                     # ↑ (sobre el visor)
    key(m, (dx0 + dx1) / 2 - 12, dz0 - 20, 24, 10, y, KEY_G)                    # ↓
    # teclas de modo bajo el visor: PRGM, RUN, STOP, RESET
    for i, col in enumerate((KEY_G, 0xFF2E9E4D, 0xFFB71C1C, 0xFFE0A000)):
        key(m, 34 + i * 50, H - 150, 40, 22, y, col)
    # funciones: SPEED, AUX, KW, CAS, EXT/ADM, LMTR (2 filas de 3) y ADJ ▲▼
    for r in range(2):
        for c in range(3):
            key(m, 34 + c * 50, H - 190 - r * 34, 40, 24, y, KEY)
    key(m, 190, H - 190, 38, 24, y, 0xFF6D747C); key(m, 190, H - 224, 38, 24, y, 0xFF6D747C)   # ADJ ▲ / ▼
    # teclado numérico 0-9 . +/- (4×3) + CLEAR + ENTER
    kx0 = 255
    for r in range(4):
        for c in range(3):
            key(m, kx0 + c * 26, H - 120 - r * 28, 22, 22, y, KEY_G, cap=0xFF707880)
    key(m, kx0 + 78, H - 120, 18, 22, y, 0xFFE0A000)                            # CLEAR
    key(m, kx0 + 78, H - 204, 18, 78, y, 0xFF2E9E4D)                            # ENTER (alta)
    # paro de emergencia (tecla roja grande, con guarda)
    m.box(W - 116, W - 26, y, y + 1.5, 18, 58, BLACK)
    key(m, W - 112, 22, 82, 32, y + 1.5, ESD, t=4)
    # leds de estado y tecla ALARM
    for i, col in enumerate((LED_G, LED_Y, LED_R)):
        m.box(34 + i * 16, 42 + i * 16, y, y + 0.8, 34, 39, col)
    key(m, 90, 26, 40, 20, y, LED_Y)
    # caja trasera: chapa con bornes enchufables en 3 filas
    rear_body(m, W, H, D, bez, (14, 12), SHEET, rows=3, plugs=18, side_plugs=False)
    # puertos serie (DB9) en la parte de abajo de la caja
    for i in range(3):
        m.box(40 + i * 45, 72 + i * 45, -60, -40, 11, 12, HOLE)


# ---------------------------------------------------------------- easYgen-3000 / 3000XT
def build_easygen(m, W, H, D, xt=False):
    """easYgen-3200 (37258) / 3000XT (45027): frente de plástico, pantalla gráfica, softkeys y mímico."""
    bez = 7
    fcol = 0xFFD3D7DB if not xt else 0xFF33383E
    bezel(m, W, H, bez, fcol, 2, 0xFFC4C8CC if not xt else 0xFF3A4046)
    y = bez
    # tornillos de fijación (IP66 con tornillos) en las esquinas
    for x in (8, W - 8):
        for z in (8, H - 8): m.cyl_y(x, z, 2.4, y - 0.3, y + 0.4, SCREW, 12)
    # pantalla
    sx0, sx1, sz0, sz1 = W * 0.22, W * 0.76, H * 0.38, H * 0.88
    m.box(sx0 - 4, sx1 + 4, y, y + 0.5, sz0 - 4, sz1 + 4, BLACK)
    scr = LCD_BL if not xt else TFT
    m.box(sx0, sx1, y + 0.5, y + 0.7, sz0, sz1, scr)
    # contenido: cabecera, valores grandes y barra de estado
    ui = LCD_TXT if not xt else 0xFF7FB2E5
    m.box(sx0 + 4, sx1 - 4, y + 0.7, y + 0.85, sz1 - 12, sz1 - 5, ui)
    text_bars(m, sx0 + 8, sx1 - 40, sz1 - 26, y + 0.7, 5, 14, ui, 6, [0.8, 0.6, 0.9, 0.5, 0.7])
    if xt:
        m.box(sx1 - 34, sx1 - 8, y + 0.7, y + 0.85, sz0 + 10, sz1 - 22, 0xFF2E7D32)   # barra de potencia
    # softkeys a izquierda y derecha de la pantalla
    for side in (sx0 - 34, sx1 + 12):
        for r in range(4):
            key(m, side, sz1 - 22 - r * 26, 22, 18, y, KEY if xt else 0xFF5C6670)
    # mímico de una línea (generador - GCB - barra - MCB - red) sobre las teclas de abajo
    mz = H * 0.27
    lc = 0xFF1F2226 if not xt else 0xFFB8BEC4
    m.box(W * 0.12, W * 0.88, y, y + 0.2, mz, mz + 1.6, lc)
    m.cyl_y(W * 0.12, mz + 0.8, 7, y, y + 0.3, lc, 20)                          # generador
    m.cyl_y(W * 0.12, mz + 0.8, 5.4, y + 0.3, y + 0.4, fcol, 20)
    m.box(W * 0.5 - 0.8, W * 0.5 + 0.8, y, y + 0.2, mz - 10, mz + 12, lc)      # barra
    # teclas inferiores: START (verde), interruptores GCB/MCB con LED, modos, STOP (rojo)
    keys = [0xFF2E9E4D, KEY, KEY, KEY, KEY, KEY, 0xFFC62828]
    for i, col in enumerate(keys):
        x = W * 0.08 + i * W * 0.124
        key(m, x, H * 0.07, W * 0.095, H * 0.12, y, col)
        m.box(x + W * 0.035, x + W * 0.06, y, y + 0.6, H * 0.2, H * 0.215, LED_G if i in (1, 4) else 0xFF6A7077)
    for i, col in enumerate((LED_G, LED_Y, LED_R)):
        m.box(W * 0.84 + i * 9, W * 0.84 + i * 9 + 5, y, y + 0.6, H * 0.93, H * 0.95, col)
    # caja trasera de chapa con bornes enchufables
    rear_body(m, W, H, D, bez, ((W - 249) / 2 + 2, (H - 183) / 2 + 2), 0xFF7E858C if xt else SHEET, rows=2, plugs=16)


# ---------------------------------------------------------------- Flex500 / Vertex
def build_flex(m, W, H, D):
    """Flex500 / Vertex: pantalla en color con softkeys debajo, teclas de navegación y paro (medidas aprox.)."""
    bez = 7
    bezel(m, W, H, bez, 0xFF22262A, 2, 0xFF2C3136)
    y = bez
    for x in (8, W - 8):
        for z in (8, H - 8): m.cyl_y(x, z, 2.4, y - 0.3, y + 0.4, SCREW, 12)
    sx0, sx1, sz0, sz1 = 16, W - 70, 62, H - 16                                 # pantalla de 8"
    m.box(sx0 - 3, sx1 + 3, y, y + 0.4, sz0 - 3, sz1 + 3, BLACK)
    m.box(sx0, sx1, y + 0.4, y + 0.6, sz0, sz1, 0xFFB9BEC3)                      # fondo gris (como la pantalla real)
    yy = y + 0.6
    m.box(sx0, sx1, yy, yy + 0.15, sz1 - 14, sz1, TFT_HDR)                      # cabecera
    m.box(sx1 - 46, sx1 - 2, yy, yy + 0.15, sz0 + 2, sz1 - 16, 0xFF3A3F45)      # menú lateral
    for i in range(8):
        m.box(sx1 - 43, sx1 - 5, yy + 0.15, yy + 0.3, sz1 - 30 - i * 19, sz1 - 19 - i * 19, 0xFF4E555C)
    for r in range(3):                                                          # casillas de valores
        for c in range(5):
            x = sx0 + 10 + c * 32; z = sz1 - 42 - r * 34
            m.box(x, x + 24, yy, yy + 0.15, z, z + 14, 0xFFE6E8EA)
    m.box(sx0, sx1 - 48, yy, yy + 0.15, sz0 + 2, sz0 + 16, 0xFFE8A317)          # barra de alarmas
    for i in range(6):                                                          # softkeys bajo la pantalla
        key(m, sx0 + 4 + i * ((sx1 - sx0) / 6), 30, (sx1 - sx0) / 6 - 8, 18, y, KEY_G)
    # cruz de navegación + ENTER, ESC/HOME y paro a la derecha
    cx, cz = W - 36, H * 0.55
    for dx, dz in ((0, 20), (0, -20), (-20, 0), (20, 0)):
        key(m, cx + dx - 8, cz + dz - 8, 16, 16, y, KEY_G)
    key(m, cx - 8, cz - 8, 16, 16, y, 0xFF2E9E4D)
    key(m, W - 56, H - 46, 40, 16, y, KEY); key(m, W - 56, H - 68, 40, 16, y, KEY)
    key(m, W - 58, 24, 44, 30, y, ESD, t=4)
    for i, col in enumerate((LED_G, LED_Y, LED_R)):
        m.box(W - 56 + i * 15, W - 50 + i * 15, y, y + 0.6, 62, 66, col)
    rear_body(m, W, H, D, bez, (14, 14), SHEET, rows=2, plugs=16)


# ---------------------------------------------------------------- ProTech-TPS
def build_protech(m, W, H, D):
    """ProTech-TPS (03371): marco negro con 3 módulos A/B/C, cada uno con pantalla de 4,2" y teclado."""
    bez = 8
    m.box(0, W, 0, 3, 0, H, BLACK)                                              # chapa frontal con aletas
    for x0, x1 in ((0, 12), (W - 12, W)):                                       # ranuras de fijación laterales
        for k in range(3):
            z = H * (0.2 + 0.3 * k)
            m.box(x0 + 3, x1 - 3, 3, 3.2, z - 3, z + 3, HOLE)
    m.box(14, W - 14, 3, bez, 6, H - 6, FRAME)                                  # marco
    y = bez
    m.box(30, W - 30, y, y + 0.4, H - 56, H - 18, 0xFFD9DCDF)                   # franja superior (sin logo)
    m.box(W - 120, W - 70, y + 0.4, y + 0.6, H - 46, H - 28, 0xFF5A6068)        # placa de aviso
    m.cyl_y(W - 48, H - 37, 13, y, y + 3, 0xFFB0B5BA, 24)                       # tapón redondo (arriba a la dcha.)
    mw = (W - 60 - 2 * 16) / 3
    for k in range(3):
        mx = 30 + k * (mw + 16)
        m.box(mx, mx + mw, y, y + 1.2, 40, H - 66, PANEL)                        # placa del módulo
        yy = y + 1.2
        # pantalla de 4,2"
        m.box(mx + 8, mx + mw - 8, yy, yy + 0.3, H - 140, H - 74, 0xFF9AA0A6)
        m.box(mx + 10, mx + mw - 10, yy + 0.3, yy + 0.5, H - 138, H - 76, TFT_LCD)
        m.box(mx + 12, mx + mw - 12, yy + 0.5, yy + 0.65, H - 84, H - 79, 0xFF6A7077)
        m.box(mx + 25, mx + mw - 25, yy + 0.5, yy + 0.65, H - 100, H - 90, 0xFF2B2F33)   # «Speed RPM»
        m.box(mx + 28, mx + mw - 28, yy + 0.5, yy + 0.65, H - 120, H - 104, 0xFF1F2226)  # «1875»
        m.box(mx + 12, mx + mw - 12, yy + 0.5, yy + 0.65, H - 136, H - 130, 0xFFB0B5BA)  # rótulos softkeys
        # 4 softkeys negras
        sw = (mw - 20) / 4
        for i in range(4):
            key(m, mx + 10 + i * sw + 1, H - 160, sw - 4, 14, yy, KEY)
        # cruz rojo oscuro: ESC, ↑, HOME / ←, ENTER, → / RESET (verde), ↓, START (verde)
        cx = mx + mw / 2; kw = 15
        m.box(cx - 30, cx + 30, yy, yy + 0.8, H - 240, H - 168, BLACK)
        for (dx, dz, col) in ((-24, 0, KEY_RED), (0, 0, KEY_RED), (24, 0, KEY_RED),
                              (-17, -24, KEY_RED), (0, -24, KEY_RED), (17, -24, KEY_RED),
                              (-24, -48, KEY_GREEN), (0, -48, KEY_RED), (24, -48, KEY_GREEN)):
            key(m, cx + dx - kw / 2 - (3 if dx in (-24, 24) else 0), H - 186 + dz, kw + (6 if dx in (-24, 24) else 0), 14, yy + 0.8, col)
        # barra de LEDs (TRIPPED / UNIT HEALTH / ALARM) y teclas VIEW
        m.box(mx + 8, mx + mw - 8, yy, yy + 0.8, 56, 86, BLACK)
        for i, col in enumerate((LED_R, LED_G, LED_Y)):
            lx = mx + 20 + i * (mw - 40) / 2
            m.cyl_y(lx, 80, 1.8, yy + 0.8, yy + 1.6, col, 10)
        key(m, mx + 13, 59, 16, 11, yy + 0.8, KEY_RED); key(m, mx + mw - 29, 59, 16, 11, yy + 0.8, KEY_RED)
        m.box(mx + mw * 0.3, mx + mw * 0.7, yy, yy + 0.2, 45, 49, 0xFF6A7077)   # rótulo «MODULE A/B/C»
    # caja trasera: tres módulos enchufables con sus bornes y fuentes
    yb = -(D - bez)
    for k in range(3):
        mx = 30 + k * (mw + 16)
        m.box(mx - 4, mx + mw + 4, yb + 6, 0, 24, H - 24, SHEET)
        plug_row(m, mx + 6, mx + mw - 6, yb - 3, yb + 6, 40, 56, 8)
        plug_row(m, mx + 6, mx + mw - 6, yb - 3, yb + 6, 66, 82, 8)
        plug_row(m, mx + 6, mx + mw - 6, yb - 3, yb + 6, H - 60, H - 44, 8, TB_BLACK)
        m.box(mx + 10, mx + mw - 10, yb + 2, yb + 6, H * 0.45, H * 0.6, 0xFF6A7077)   # placa de datos
    for zc in (H * 0.25, H * 0.75):                                             # garras de fijación
        for xs in (26, W - 32):
            m.box(xs, xs + 6, -24, -3, zc - 10, zc + 10, ZINC)


# ---------------------------------------------------------------- RTCnet / LinkNet HT
def build_rtcnet(m, W, H, D):
    """RTCnet / LinkNet HT (03402): caja negra para carril, tapa con etiqueta, bornes enchufables arriba y abajo."""
    m.box(2, W - 2, 0, D * 0.75, 0, H, 0xFF22262A)
    m.box(6, W - 6, D * 0.75, D, 16, H - 16, 0xFF2B3036)                         # tapa frontal escalonada
    for top in (False, True):                                                    # bornes enchufables verdes
        z0 = H - 15 if top else 0
        m.box(6, W - 6, D * 0.25, D * 0.9, z0, z0 + 15, TB_GREEN)
        for i in range(10):
            x = 6 + (i + 0.5) * (W - 12) / 10
            m.cyl_y(x, z0 + 7.5, 1.5, D * 0.9 - 0.2, D * 0.9 + 0.5, SCREW, 10)
            ze = z0 + 15 if top else z0
            m.box(x - 2.5, x + 2.5, D * 0.35, D * 0.7, ze - 0.2 if top else ze - 0.1, ze + 0.1 if top else ze + 0.2, HOLE)
    m.box(10, W - 10, D, D + 0.3, H * 0.52, H * 0.8, WHITE)                      # etiqueta de canales
    for i in range(6): m.box(14, W * 0.6, D + 0.3, D + 0.4, H * 0.76 - i * 6, H * 0.76 - i * 6 + 2, 0xFF9AA0A6)
    for i, col in enumerate((LED_G, LED_G, LED_Y, LED_R)):
        m.box(12 + i * 9, 16 + i * 9, D, D + 0.6, H * 0.44, H * 0.46, col)
    m.box(W - 34, W - 12, D - 10, D + 0.5, H * 0.3, H * 0.42, 0xFF8C9298)        # conector de red RJ45
    m.box(W - 31, W - 15, D, D + 0.6, H * 0.32, H * 0.4, HOLE)
    m.box(12, 30, D, D + 0.4, H * 0.3, H * 0.36, 0xFF6A7077)                     # selector de dirección
    m.box(W * 0.15, W * 0.85, -0.01, 3, H * 0.5 - 20, H * 0.5 + 20, 0xFF4A5058)  # pie de carril DIN


FAMILIES = {
    'ww505': build_505,
    'wweasygen': lambda m, W, H, D: build_easygen(m, W, H, D, False),
    'wweasygenxt': lambda m, W, H, D: build_easygen(m, W, H, D, True),
    'wwflex': build_flex,
    'wwprotech': build_protech,
    'rtcnet': build_rtcnet,
}
