"""Rebuild the original VoxH artwork. Windows, Python 3.10+, Playwright and Edge."""
from pathlib import Path
from math import sin, cos, exp, pi
from playwright.sync_api import sync_playwright

out = Path(__file__).resolve().parents[1] / "docs" / "brand"
out.mkdir(parents=True, exist_ok=True)

def render(page, name, dark=False, social=False):
    w, h = (1280, 640) if social else (1600, 460)
    ink, paper, muted = ("#f3f2ee","#171816","#c2c3bd") if dark else ("#20221f","#f6f5f0","#52544e")
    accent = "#ec8959" if dark else "#cc5324"
    scale = .90 if social else 1
    offset = (h-460*scale)*.5
    svg = [f'<svg xmlns="http://www.w3.org/2000/svg" width="{w}" height="{h}" viewBox="0 0 {w} {h}">',
           '<title>VoxH · Real-time dictation for Windows</title>',
           f'<rect width="100%" height="100%" fill="{paper}"/>',
           f'<g transform="translate(0 {offset}) scale({scale})">']
    # Phase-shifted cross sections of a sound wave. Vary line density at the folds.
    for i in range(68):
        v = i/67
        points = []
        for x in range(490, 1640, 3):
            t = (x-490)/1110
            env = .05 + .96*exp(-((t-.615)/.295)**2)
            r = (v-.5)*2
            y = (226 + 31*cos(6*t+1) + (122 if not social else 165)*env*sin(10*t-2*v+1.96)
                 + (99 if not social else 137)*env*r*cos(7.3*t+v*1.36-.54) + r*15*sin(8*t))
            points.append(f'{x},{y:.1f}')
        path = "M" + " ".join(points)
        svg.append(f'<path d="{path}" fill="none" stroke="url(#wave)" stroke-width="1.45" opacity="{.69 if dark else .85}"/>')
    svg.append(f'''<defs><linearGradient id="wave">
      <stop stop-color="{ink}" stop-opacity="0"/><stop offset=".20" stop-color="{ink}" stop-opacity=".15"/>
      <stop offset=".54" stop-color="{ink}" stop-opacity=".93"/><stop offset="1" stop-color="{ink}" stop-opacity=".47"/>
      </linearGradient></defs>
      <g fill="{ink}" font-family="Segoe UI, sans-serif">
      <g transform="translate(74 55) scale(1.14)">
      <path d="M7 16h9l4.25 22L31.5 16h9L24 48h-9.5Z M29 28h17l-1.5 8H27Z M48 16h9l-8 32h-9Z"/>
      </g>
      <text x="72" y="247" font-size="146" font-weight="700" letter-spacing="-10">VoxH</text>
      <rect x="426" y="151" width="6" height="103" rx="2" fill="{accent}"/>
      <text x="83" y="308" font-size="34" font-weight="400" letter-spacing="-.8">Real-time dictation for Windows</text>
      <g stroke="{muted}" fill="none" stroke-width="1.4">
        <rect x="84" y="357" width="80" height="46" rx="9"/><rect x="209" y="357" width="48" height="46" rx="9"/>
      </g>
      <g font-weight="600" font-size="23" text-anchor="middle">
        <text x="124" y="388">Win</text><text x="186" y="387" fill="{muted}">+</text><text x="233" y="388">H</text>
      </g></g></g></svg>''')
    markup = ''.join(svg)
    page.set_viewport_size(dict(width=w, height=h))
    page.set_content('<style>body{margin:0}svg{display:block}</style>'+markup)
    page.screenshot(path=str(out / (name+'.png')))

if __name__ == '__main__':
    with sync_playwright() as p:
        browser = p.chromium.launch(channel="msedge", headless=True)
        page = browser.new_page(offline=True)
        render(page, "cover")
        render(page, "cover-dark", True)
        render(page, "social", False, True)
        browser.close()
