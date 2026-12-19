"""Builds docs/images/architecture.svg, the README diagram, with an order moving through it.

Usage: python docs/images/make_architecture_svg.py docs/images/architecture.svg
"""
import sys
T = 13.0
INK, BLUE, ORANGE, GREEN, PURPLE, RED, GREY = "#e6edf3", "#4dabf7", "#ff922b", "#51cf66", "#b197fc", "#ff6b6b", "#8b949e"
CARD, MUTED = "#161b22", "#8b949e"
out = []
def add(s): out.append(s)

def box(x, y, w, h, title, sub, stroke, fill, dashed=False):
    dash = ' stroke-dasharray="6 5"' if dashed else ""
    add(f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="10" fill="{fill}" stroke="{stroke}" stroke-width="2"{dash}/>')
    cx = x + w / 2
    add(f'<text x="{cx}" y="{y + h / 2 - 4}" text-anchor="middle" class="t" fill="{stroke}">{title}</text>')
    add(f'<text x="{cx}" y="{y + h / 2 + 16}" text-anchor="middle" class="s">{sub}</text>')

def line(pid, d, color, dashed=False):
    dash = ' stroke-dasharray="6 5"' if dashed else ""
    add(f'<path id="{pid}" d="{d}" fill="none" stroke="{color}" stroke-width="2"{dash} marker-end="url(#a-{color[1:]})"/>')

def label(x, y, text, color, anchor="middle"):
    add(f'<text x="{x}" y="{y}" text-anchor="{anchor}" class="l" fill="{color}">{text}</text>')

def window(start, end):
    """keyTimes that keep something hidden, show it from start to end, then hide it."""
    a, b = start / T, end / T
    e = 0.001
    return f"0;{a:.4f};{a + e:.4f};{b:.4f};{b + e:.4f};1", "0;0;1;1;0;0"

def dot(pid, start, end, color):
    a, b = start / T, end / T
    times, values = window(start, end)
    add(f'<g opacity="0"><circle r="11" fill="{color}" opacity="0.25"/><circle r="6" fill="{color}"/>'
        f'<animateMotion dur="{T}s" repeatCount="indefinite" calcMode="linear" keyPoints="0;0;1;1" keyTimes="0;{a:.4f};{b:.4f};1">'
        f'<mpath xlink:href="#{pid}"/></animateMotion>'
        f'<animate attributeName="opacity" dur="{T}s" repeatCount="indefinite" keyTimes="{times}" values="{values}"/></g>')

def shown(start, end, inner):
    times, values = window(start, end)
    add(f'<g opacity="0"><animate attributeName="opacity" dur="{T}s" repeatCount="indefinite" keyTimes="{times}" values="{values}"/>{inner}</g>')

add('<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" viewBox="0 0 1310 800" width="1310" height="800" '
    'font-family="Segoe UI, -apple-system, Helvetica, Arial, sans-serif">')
add('<style>.t{font-size:17px;font-weight:600}.s{font-size:13px;fill:#8b949e}.l{font-size:13px}'
    '.h{font-size:12px;font-weight:700;letter-spacing:1px}.c{font-size:16px;fill:#e6edf3}</style>')
add("<defs>")
for c in (INK, BLUE, ORANGE, GREEN, PURPLE, GREY):
    add(f'<marker id="a-{c[1:]}" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">'
        f'<path d="M0,0 L10,5 L0,10 z" fill="{c}"/></marker>')
add("</defs>")
add('<rect x="1" y="1" width="1308" height="798" rx="14" fill="#0d1117" stroke="#30363d"/>')

add(f'<rect x="290" y="50" width="730" height="180" rx="12" fill="#4dabf7" fill-opacity="0.07" stroke="{BLUE}" stroke-width="1.5" stroke-dasharray="6 5"/>')
add(f'<text x="306" y="74" class="h" fill="{BLUE}">ORDER PLANE · AZURE FUNCTIONS</text>')

box(40, 110, 170, 80, "GrabFood", "Delivery platform", GREEN, CARD)
box(305, 110, 170, 80, "Webhook", "Receives orders", BLUE, CARD)
box(570, 110, 170, 80, "Message queue", "Azure Service Bus", BLUE, CARD)
box(835, 110, 170, 80, "Order processor", "Delivers each order once", BLUE, CARD)
box(1100, 110, 170, 80, "Restaurant POS", "Point of sale", RED, CARD)
box(305, 330, 170, 80, "Relay database", "Azure SQL", ORANGE, CARD)
box(30, 500, 160, 80, "Support team", "Signs in with Microsoft", MUTED, CARD)
box(305, 500, 170, 80, "Operations portal", "ASP.NET Core + React", PURPLE, CARD)
box(305, 630, 170, 70, "AI assistant", "Coming in Phase 2", GREY, CARD, dashed=True)

line("p-in", "M214,150 H301", INK)
line("p-save", "M370,194 V326", ORANGE)
line("p-commit", "M410,326 V194", ORANGE)
line("p-pub", "M479,150 H566", INK)
line("p-deliver", "M744,150 H831", INK)
line("p-create", "M1009,138 H1096", INK)
line("p-health", "M1009,172 H1096", GREEN, dashed=True)
line("p-retry", "M920,106 V90 H655 V106", GREEN, dashed=True)
line("p-result", "M960,194 V395 H479", ORANGE)
line("p-sweep", "M479,345 H655 V194", GREEN, dashed=True)
line("p-reads", "M390,496 V414", PURPLE)
line("p-ask", "M194,540 H301", PURPLE)
line("p-rerun", "M479,540 H1000 V234", PURPLE)
line("p-ai", "M390,626 V584", GREY, dashed=True)

label(257, 140, "order", INK)
label(362, 264, "1. save", ORANGE, "end")
label(418, 264, "2. committed", ORANGE, "start")
label(522, 140, "3. publish", INK)
label(787, 140, "deliver", INK)
label(1052, 128, "create", INK)
label(787, 82, "POS failed: retry later, waiting longer each time", GREEN)
label(1185, 214, "POS down: check until", GREEN)
label(1185, 230, "it answers, then resume", GREEN)
label(952, 300, "result recorded", ORANGE, "end")
label(663, 282, "missed publish:", GREEN, "start")
label(663, 298, "sent again", GREEN, "start")
label(398, 460, "reads", PURPLE, "start")
label(247, 528, "why · next step", PURPLE)
label(740, 528, "re-run (admin, audited)", PURPLE)

add(f'<rect x="1060" y="320" width="235" height="130" rx="10" fill="#161b22" stroke="#30363d"/>')
add(f'<text x="1076" y="346" class="h" fill="#8b949e">NOW</text>')
captions = [
    (0.0, 1.0, "A new order arrives", "from GrabFood"),
    (1.0, 3.0, "Saved to the database", "first, then committed"),
    (3.0, 5.0, "Only then published", "and delivered"),
    (5.0, 7.1, "Created in the POS,", "result recorded"),
    (7.1, 8.2, "Next order: the POS", "is down"),
    (8.2, 10.3, "Nothing is lost:", "it retries later"),
    (10.3, 12.9, "POS answers again:", "the order goes through"),
]
for start, end, one, two in captions:
    shown(start, end, f'<text x="1076" y="378" class="c">{one}</text><text x="1076" y="402" class="c">{two}</text>')

dot("p-in", 0.0, 1.0, INK)
dot("p-save", 1.0, 2.0, ORANGE)
dot("p-commit", 2.0, 3.0, ORANGE)
dot("p-pub", 3.0, 4.0, INK)
dot("p-deliver", 4.0, 5.0, INK)
dot("p-create", 5.0, 6.0, INK)
dot("p-result", 6.0, 7.0, ORANGE)
dot("p-create", 7.2, 8.0, INK)
dot("p-retry", 8.2, 9.4, GREEN)
dot("p-deliver", 9.4, 10.2, GREEN)
dot("p-health", 10.4, 11.1, GREEN)
dot("p-create", 11.3, 12.1, INK)

ok = f'<text x="1185" y="100" text-anchor="middle" class="l" fill="{GREEN}" font-weight="700">✓ order created</text>'
shown(6.0, 7.1, ok)
shown(12.1, 12.9, ok)
shown(8.0, 11.1, f'<rect x="1100" y="110" width="170" height="80" rx="10" fill="#ff6b6b" fill-opacity="0.15" stroke="{RED}" stroke-width="3"/>'
      f'<text x="1185" y="100" text-anchor="middle" class="l" fill="{RED}" font-weight="700">✕ POS down</text>')

keys = [(INK, "an order's path"), (ORANGE, "stored in the database"), (GREEN, "recovers by itself"), (PURPLE, "support and admin")]
x = 560
for color, text in keys:
    add(f'<circle cx="{x}" cy="760" r="6" fill="{color}"/><text x="{x + 12}" y="765" class="l" fill="#8b949e">{text}</text>')
    x += 32 + len(text) * 7
add("</svg>")
open(sys.argv[1], "w", encoding="utf-8").write("\n".join(out))
