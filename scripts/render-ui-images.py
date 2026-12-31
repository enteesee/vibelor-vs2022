# -*- coding: utf-8 -*-
"""Dựng ảnh minh họa giao diện VibeLor từ layout/màu/chữ trong code UI
(Theme.cs / ChatControl.cs / SettingsWindow.cs / ApprovalDialog.cs).
KHÔNG phải screenshot Visual Studio thật — mỗi ảnh có dòng ghi rõ ở chân ảnh."""
import os
from PIL import Image, ImageDraw, ImageFont

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "docs", "images")
os.makedirs(OUT, exist_ok=True)
S = 2  # vẽ ở tỉ lệ 2x cho nét

REG = "/usr/share/fonts/truetype/noto/NotoSans-Regular.ttf"
SEMI = "/usr/share/fonts/truetype/noto/NotoSans-SemiBold.ttf"
BOLD = "/usr/share/fonts/truetype/noto/NotoSans-Bold.ttf"
MONO = "/usr/share/fonts/truetype/dejavu/DejaVuSansMono.ttf"
MONOB = "/usr/share/fonts/truetype/dejavu/DejaVuSansMono-Bold.ttf"
GLYPH = "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf"

ACCENT = (43, 114, 230)       # #2B72E6 (Theme.Accent)
ACCENT_DARK = (30, 88, 184)   # #1E58B8 (Theme.AccentDark)
SUCCESS = (46, 160, 67)       # #2EA043 (Theme.Success)
DANGER = (229, 72, 77)        # #E5484D (Theme.Danger)
WARNING = (212, 148, 26)      # #D4941A (Theme.Warning)
WHITE = (255, 255, 255)

DARK = dict(bg=(37, 37, 38), card=(41, 41, 43), border=(57, 57, 60),
            text=(241, 241, 241), muted=(168, 168, 173), input=(58, 58, 62),
            code=(30, 30, 34))
LIGHT = dict(bg=(245, 245, 245), card=(247, 247, 247), border=(219, 219, 221),
             text=(30, 30, 30), muted=(110, 110, 115), input=(238, 238, 240),
             code=(238, 238, 240))
ACCENT2 = (109, 92, 246)  # đầu gradient logo/nút chính

CAPTION = "Ảnh minh họa dựng lại từ code UI — không phải screenshot Visual Studio thật."


def font(path, size):
    return ImageFont.truetype(path, int(size * S))


def blend(fg, bg, alpha):
    return tuple(int(f * alpha + b * (1 - alpha)) for f, b in zip(fg, bg))


class Canvas:
    def __init__(self, w, h, theme):
        self.w, self.h, self.t = w, h, theme
        self.img = Image.new("RGB", (w * S, (h + 30) * S), theme["bg"])
        self.d = ImageDraw.Draw(self.img, "RGBA")
        # chân ảnh ghi rõ nguồn gốc
        self.d.rectangle([0, h * S, w * S, (h + 30) * S], fill=blend(theme["text"], theme["bg"], 0.08))
        self.text(12, h + 8, CAPTION, 11, theme["muted"])

    def rr(self, x, y, w, h, r, fill=None, outline=None, width=1):
        self.d.rounded_rectangle([x * S, y * S, (x + w) * S, (y + h) * S],
                                 radius=r * S, fill=fill, outline=outline, width=int(width * S))

    def text(self, x, y, s, size=12.5, color=None, bold=False, semi=False, mono=False, glyph=False):
        f = font(GLYPH if glyph else MONO if mono else BOLD if bold else SEMI if semi else REG, size)
        self.d.text((x * S, y * S), s, font=f, fill=color or self.t["text"])
        return self.d.textlength(s, font=f) / S

    def tw(self, s, size=12.5, bold=False, semi=False, mono=False):
        f = font(MONO if mono else BOLD if bold else SEMI if semi else REG, size)
        return self.d.textlength(s, font=f) / S

    def wrap(self, x, y, s, maxw, size=12.5, color=None, bold=False, semi=False, lh=None, mono=False):
        lh = lh or size * 1.45
        for para in s.split("\n"):
            words, line = para.split(" "), ""
            for wd in words:
                trial = (line + " " + wd).strip()
                if self.tw(trial, size, bold, semi, mono) > maxw and line:
                    self.text(x, y, line, size, color, bold, semi, mono)
                    y += lh
                    line = wd
                else:
                    line = trial
            self.text(x, y, line, size, color, bold, semi, mono)
            y += lh
        return y

    def save(self, name):
        path = os.path.join(OUT, name)
        self.img.save(path)
        print(path, self.img.size)


def logo(c, x, y, size=28):
    c.rr(x, y, size, size, 8, fill=blend(ACCENT2, ACCENT, 0.45))
    w = c.tw("V", size * 0.56, bold=True)
    c.text(x + (size - w) / 2, y + size * 0.16, "V", size * 0.56, WHITE, bold=True)


def button(c, x, y, label, primary=False, danger=False, ghost=False, pad=12, disabled=False):
    sz = 12 if ghost else 12.5
    w = c.tw(label, sz, semi=primary) + (14 if ghost else pad * 2)
    h = 24 if ghost else 28
    alpha = 0.42 if disabled else 1.0
    if primary:
        fill = blend(DANGER if danger else ACCENT, c.t["bg"], alpha)
        out = blend(DANGER if danger else ACCENT_DARK, c.t["bg"], alpha)
        fg = blend(WHITE, fill, alpha if disabled else 1.0)
        c.rr(x, y, w, h, 6, fill=fill, outline=out)
        c.text(x + pad, y + 5, label, sz, fg, semi=True)
    elif ghost:
        c.text(x + 7, y + 4, label, sz, blend(c.t["text"], c.t["bg"], 0.92 * alpha))
    else:
        c.rr(x, y, w, h, 8, fill=c.t["input"], outline=DANGER if danger else c.t["border"])
        c.text(x + pad, y + 5, label, sz, DANGER if danger else c.t["text"])
    return w


def combo(c, x, y, label, w=84, h=26):
    c.rr(x, y, w, h, 9, fill=c.t["input"], outline=c.t["border"])
    c.text(x + 8, y + h / 2 - 8, label, 12)
    c.text(x + w - 16, y + h / 2 - 7, "▾", 10.5, c.t["muted"], glyph=True)
    return w


def card(c, x, y, w, h, bar=None, fill=None, outline=None, radius=10):
    c.rr(x, y, w, h, radius, fill=fill or c.t["card"], outline=outline or c.t["border"])
    if bar:
        c.d.rounded_rectangle([(x + 1) * S, (y + 1) * S, (x + 4) * S, (y + h - 1) * S], radius=(radius - 1) * S, fill=bar)
        c.d.rectangle([(x + 2.5) * S, (y + 1) * S, (x + 4) * S, (y + h - 1) * S], fill=bar)


def badge(c, x, y, label, fg=ACCENT):
    w = c.tw(label, 9.5, semi=True) + 14
    c.rr(x, y, w, 17, 8, fill=blend(ACCENT, c.t["card"], 0.16))
    c.text(x + 7, y + 3, label, 9.5, fg, semi=True)
    return w


def role(c, x, y, name, dot, badge_label=None):
    c.rr(x, y, 20, 20, 6, fill=blend(ACCENT2, ACCENT, 0.45) if dot == ACCENT else dot)
    iw = c.tw(name[:1], 11, bold=True)
    c.text(x + (20 - iw) / 2, y + 3, name[:1], 11, WHITE, bold=True)
    nw = c.text(x + 27, y + 2, name, 12, semi=True)
    if badge_label:
        badge(c, x + 27 + nw + 8, y + 2, badge_label)


def header(c, w, caption, token=True):
    logo(c, 12, 10)
    c.text(49, 8, "VibeLor", 15, semi=True)
    c.text(49, 29, caption, 11, c.t["muted"])
    bw = button(c, w - 12 - c.tw("Cài đặt", 12) - 14, 12, "Cài đặt", ghost=True)
    labels = ["Chat mới", "Lịch sử", "Undo", "Checkpoint"]
    x, y = 6, 46
    for l in labels:
        x += button(c, x, y, l, ghost=True) + 2
    c.d.line([12 * S, 78 * S, (w - 12) * S, 78 * S], fill=c.t["border"], width=S)
    return 86


def mention_chip(c, x, y, label):
    w = c.tw(label, 11, mono=True) + 16
    c.rr(x, y, w, 20, 9, fill=blend(ACCENT, c.t["card"], 0.16))
    c.text(x + 8, y + 4, label, 11, ACCENT, mono=True)
    return w


def queue_tray(c, x, y, w, items, paused=False, editing=-1):
    """Khay hàng đợi ngay trên ô nhập: header + mỗi mục 1 dòng đầu,
    mục đầu nhãn Tiếp nền nhấn, nút đẩy lên/sửa/xóa icon nhỏ."""
    rows = len(items)
    tray_h = 26 + rows * 26 + 6
    c.rr(x, y, w, tray_h, 10, fill=c.t["input"], outline=c.t["border"])
    if editing >= 0:
        head = "Đang sửa mục #%d — Enter lưu · Esc hủy" % (editing + 1)
        hc = c.t["muted"]
    elif paused:
        head = "Hàng đợi tạm dừng (%d) — đã bấm Dừng" % rows
        hc = WARNING
    else:
        head = "Hàng đợi (%d)" % rows
        hc = c.t["muted"]
    c.text(x + 9, y + 5, head, 11, hc, semi=True)
    if paused and editing < 0:
        c.text(x + w - 128, y + 5, "▶ Tiếp tục", 11, ACCENT, semi=True, glyph=True)
    if rows >= 2:
        c.text(x + w - 52, y + 5, "Xóa hết", 11, c.t["muted"])
    ry = y + 26
    for i, label in enumerate(items):
        if i == 0:
            c.rr(x + 4, ry - 2, w - 8, 24, 7, fill=blend(ACCENT, c.t["card"], 0.16))
        if i == editing:
            c.rr(x + 4, ry - 2, w - 8, 24, 7, outline=ACCENT)
        tag = "Sửa" if i == editing else "Tiếp" if i == 0 else str(i + 1)
        c.text(x + 11, ry + 2, tag, 10,
               ACCENT if i == 0 or i == editing else c.t["muted"], semi=True)
        # cắt dòng đầu vừa khung, chừa chỗ nút icon
        maxw = w - 150
        shown = label
        while shown and c.tw(shown, 12) > maxw:
            shown = shown[:-1]
        if shown != label:
            shown = shown.rstrip() + "…"
        c.text(x + 43, ry + 2, shown, 12)
        bx = x + w - 82
        if i > 0:
            c.text(bx, ry + 1, "↑", 13, c.t["muted"], glyph=True)
        c.text(bx + 26, ry + 1, "✎", 12, c.t["muted"], glyph=True)
        c.text(bx + 52, ry + 1, "×", 14, c.t["muted"], glyph=True)
        ry += 26
    return tray_h + 8


def fake_screenshot(c, x, y, w, h):
    """Thumbnail gia lap anh chup man hinh loi: nen toi, dong chu, vach do."""
    c.rr(x, y, w, h, 9, fill=(30, 30, 34), outline=blend(c.t["border"], c.t["bg"], 0.7))
    for i, ww in enumerate((0.72, 0.55, 0.64)):
        c.d.rounded_rectangle([(x + 6) * S, (y + 7 + i * 9) * S,
                               (x + 6 + (w - 12) * ww) * S, (y + 11 + i * 9) * S],
                              radius=2 * S, fill=(120, 125, 135))
    c.d.rounded_rectangle([(x + 6) * S, (y + h - 13) * S, (x + w - 10) * S, (y + h - 9) * S],
                          radius=2 * S, fill=DANGER)


def attach_tray(c, x, y, attachments):
    """Khay dinh kem tren o nhap: thumbnail anh 52x52 + nut x, chip file
    badge duoi + ten + size + x, dong hint vision nho ben duoi."""
    cx = x
    for att in attachments:
        if att[0] == "image":
            fake_screenshot(c, cx, y, 52, 52)
            c.d.ellipse([(cx + 40) * S, (y + 3) * S, (cx + 55) * S, (y + 18) * S],
                        fill=(20, 20, 22, 190))
            c.text(cx + 44.5, y + 3.5, "×", 11, WHITE, glyph=True)
            cx += 58
        else:
            name, size = att[1], att[2]
            ext = name.rsplit(".", 1)[-1].upper()
            bw = c.tw(ext, 10, semi=True) + 12
            chip_w = 8 + bw + 7 + c.tw(name, 11.5) + 7 + c.tw(size, 10.5) + 22
            c.rr(cx, y + 10, chip_w, 32, 9, fill=c.t["input"],
                 outline=blend(c.t["border"], c.t["bg"], 0.8))
            c.rr(cx + 7, y + 17, bw, 18, 5, fill=blend(ACCENT, c.t["card"], 0.18))
            c.text(cx + 13, y + 20, ext, 10, ACCENT, semi=True)
            tx = cx + 7 + bw + 7
            tx += c.text(tx, y + 18, name, 11.5) + 7
            tx += c.text(tx, y + 20, size, 10.5, c.t["muted"]) + 4
            c.text(tx, y + 17, "×", 13, c.t["muted"], glyph=True)
            cx += chip_w + 6
    c.text(x, y + 58, "Ảnh gửi kèm dạng vision cho model.", 10.5, c.t["muted"])
    return 84


def composer(c, x, y, w, typed="", chips=(), running=False, queue=(),
             paused=False, editing=-1, placeholder=None, attachments=()):
    """Composer: khay hàng đợi (khi có) → chip @file/lệnh → ô nhập → vạch
    ngăn → toolbar @ / + pill model/chế độ/duyệt GỌN (cao 28, hẹp) + nút
    Gửi ô vuông bo góc kiểu logo 28 (không tròn xoe). Đang xử lý nút Gửi
    vẫn hiện để gửi vào hàng đợi; Dừng nằm ở thanh trạng thái."""
    top = y + 10
    if attachments:
        top += attach_tray(c, x + 12, top, attachments)
    if queue:
        top += queue_tray(c, x + 12, top, w - 24, queue, paused, editing)
    if chips:
        cx = x + 12
        for chip in chips:
            cx += mention_chip(c, cx, top, chip) + 6
        top += 27
    text_y = top
    if typed:
        c.wrap(x + 14, text_y, typed, w - 28, 13)
    else:
        c.text(x + 14, text_y,
               placeholder or "Mô tả việc cần làm, hoặc hỏi VibeLor…",
               13, c.t["muted"])
    div_y = text_y + 38
    c.d.line([(x + 12) * S, div_y * S, (x + w - 12) * S, div_y * S],
             fill=blend(c.t["border"], c.t["card"], 0.55), width=S)
    bar_y = div_y + 7
    for i, glyph in enumerate(("+", "@", "/")):
        gx = x + 8 + i * 26
        gw = c.tw(glyph, 13, semi=True)
        c.text(gx + (24 - gw) / 2, bar_y + 5, glyph, 13, c.t["muted"], semi=True)
    px = x + 88
    px += combo(c, px, bar_y, "qwen3.8-flash", 104, h=28) + 4
    px += combo(c, px, bar_y, "Agent", 60, h=28) + 4
    combo(c, px, bar_y, "Ask", 74, h=28)
    # nút Gửi/Lưu ô vuông bo góc 8 kiểu logo, 28x28 thẳng hàng pill gọn
    sx = x + w - 12 - 28
    cx, cy = sx + 14, bar_y + 14
    fill = blend(ACCENT2, ACCENT, 0.45) if typed or attachments or editing >= 0 else blend(ACCENT, c.t["card"], 0.42)
    c.rr(sx, bar_y, 28, 28, 8, fill=fill)
    fg = WHITE if typed or attachments or editing >= 0 else blend(WHITE, fill, 0.7)
    if editing >= 0:
        c.d.line([((cx - 5) * S, (cy + 0.5) * S), ((cx - 1.5) * S, (cy + 4) * S),
                  ((cx + 5.5) * S, (cy - 4.5) * S)], fill=fg, width=int(2 * S), joint="curve")
    else:
        c.d.line([(cx * S, (cy + 5.5) * S), (cx * S, (cy - 5.5) * S)],
                 fill=fg, width=int(1.9 * S))
        c.d.line([((cx - 5) * S, (cy - 0.5) * S), (cx * S, (cy - 5.5) * S),
                  ((cx + 5) * S, (cy - 0.5) * S)], fill=fg, width=int(1.9 * S), joint="curve")
    return (bar_y + 28 + 8) - y


def input_area(c, w, y, status="Xong.", dot=SUCCESS, typed="", token="<redacted>",
               chips=(), queue=(), paused=False, editing=-1, running=False,
               placeholder=None, attachments=()):
    queue_h = (26 + len(queue) * 26 + 6 + 8) if queue else 0
    attach_h = 84 if attachments else 0
    card_h = 10 + attach_h + queue_h + (27 if chips else 0) + 38 + 7 + 28 + 8
    card(c, 10, y, w - 20, card_h, radius=16)
    composer(c, 10, y, w - 20, typed=typed, chips=chips, queue=queue,
             paused=paused, editing=editing, placeholder=placeholder,
             attachments=attachments)
    sy = y + card_h + 8
    c.d.ellipse([14 * S, (sy + 4) * S, 22 * S, (sy + 12) * S], fill=dot)
    c.text(28, sy, status, 11.5, c.t["muted"])
    rx = w - 14
    if token:
        rx -= c.tw(token, 11)
        c.text(rx, sy, token, 11, c.t["muted"])
        rx -= 12
    if running:
        # nút Dừng ở thanh trạng thái, tách khỏi nút Gửi
        c.text(rx - c.tw("■ Dừng", 11.5, semi=True), sy, "■ Dừng", 11.5,
               DANGER, semi=True, glyph=True)


# ---------------- Chat tối: yêu cầu / trả lời+code / hành động ----------------
def action_group(c, x, y, w, rows):
    """Khối hành động gom nhóm: mỗi hành động MỘT dòng ~26px — chấm trạng
    thái + tên hành động + file/lệnh mono rút gọn + +thêm/-bớt + trạng thái
    + pill Chi tiết/Diff màu accent (bấm mới xổ). Không badge/chip/dòng
    kết quả riêng như thẻ cũ ~100px/hành động."""
    def row_h(r):
        h = 26
        if r.get("body"):
            h += 8 + len(r["body"]) * 16 + 8
        return h
    total = sum(row_h(r) for r in rows) + (len(rows) - 1)
    card(c, x, y, w, total, radius=10, fill=c.t["bg"], outline=c.t["bg"])
    ry = y
    for i, r in enumerate(rows):
        if i > 0:
            c.d.line([(x + 24) * S, ry * S, (x + w - 8) * S, ry * S],
                     fill=blend(c.t["border"], c.t["card"], 0.55), width=S)
            ry += 1
        cy = ry + 13
        c.d.ellipse([(x + 9) * S, (cy - 3.5) * S, (x + 16) * S, (cy + 3.5) * S],
                    fill=r["color"])
        lx = x + 24
        lx += c.text(lx, ry + 5, r["label"], 12, semi=True) + 8
        # phía phải: pill Chi tiết/Diff + trạng thái + thống kê
        rx = x + w - 7
        if r.get("pill"):
            pw = c.tw(r["pill"], 11, semi=True) + 24
            rx -= pw
            c.rr(rx, ry + 3, pw, 20, 8, fill=blend(ACCENT, c.t["card"], 0.16))
            c.text(rx + 8, ry + 6, r["pill"], 11, ACCENT, semi=True)
            # chevron vector: > khi thu, v khi xổ
            chx, chy = rx + pw - 11, cy
            if r.get("body"):
                c.d.line([((chx - 4) * S, (chy - 2) * S), (chx * S, (chy + 2.5) * S),
                          ((chx + 4) * S, (chy - 2) * S)], fill=ACCENT, width=int(1.6 * S), joint="curve")
            else:
                c.d.line([((chx - 2) * S, (chy - 4) * S), ((chx + 2.5) * S, chy * S),
                          ((chx - 2) * S, (chy + 4) * S)], fill=ACCENT, width=int(1.6 * S), joint="curve")
            rx -= 8
        sw = c.tw(r["state"], 11, semi=True)
        rx -= sw
        c.text(rx, ry + 6, r["state"], 11, r["color"], semi=True)
        if r.get("stats"):
            stats_w = c.tw(r["stats"][0], 11, semi=True) + 5 + c.tw(r["stats"][1], 11, semi=True)
            rx -= stats_w + 8
            sx = rx
            sx += c.text(sx, ry + 6, r["stats"][0], 11, SUCCESS, semi=True) + 5
            c.text(sx, ry + 6, r["stats"][1], 11, DANGER, semi=True)
        if r.get("detail"):
            maxw = rx - 8 - lx
            shown = r["detail"]
            while shown and c.tw(shown, 11, mono=True) > maxw:
                shown = shown[:-1]
            if shown != r["detail"]:
                shown = shown.rstrip() + "…"
            if shown:
                c.text(lx, ry + 6, shown, 11, c.t["muted"], mono=True)
        ry += 26
        if r.get("body"):
            bh = len(r["body"]) * 16 + 12
            card(c, x + 24, ry + 1, w - 32, bh, fill=c.t["code"], radius=8)
            by = ry + 7
            for kind, line in r["body"]:
                color = SUCCESS if kind == "+" else DANGER if kind == "-" else c.t["text"]
                if kind in "+-":
                    bg = blend(SUCCESS if kind == "+" else DANGER, c.t["code"], 0.18)
                    c.d.rectangle([(x + 30) * S, (by - 1) * S, (x + w - 14) * S, (by + 14) * S], fill=bg)
                c.text(x + 34, by, line, 11, color, mono=True)
                by += 16
            ry += bh + 4
    return y + total + 8


def chat_dark():
    w, h = 540, 732
    c = Canvas(w, h, DARK)
    y = header(c, w, "qwen3.8-flash · https://gateway-noi-bo/v1") + 2
    card(c, 12, y, w - 24, 74, fill=blend(ACCENT, DARK["bg"], 0.08),
         outline=DARK["bg"])
    role(c, 24, y + 9, "Bạn", SUCCESS, "YÊU CẦU")
    c.wrap(24, y + 36, "Thêm nút xuất Excel cho form báo cáo, build kiểm chứng giúp tôi",
           w - 48, 12.5)
    y += 84
    card(c, 12, y, w - 24, 168, fill=DARK["bg"], outline=DARK["bg"])
    role(c, 24, y + 9, "VibeLor", ACCENT, "TRẢ LỜI")
    c.wrap(24, y + 36, "Tôi dùng lại ReportExporter sẵn có, gắn vào nút btnExport:",
           w - 48, 12.5)
    card(c, 24, y + 62, w - 48, 92, fill=DARK["code"], radius=8)
    c.text(34, y + 68, "csharp", 10.5, c.t["muted"], mono=True)
    # icon sao chép (hai tờ giấy chồng nhau) thay chữ
    c.rr(w - 52, y + 66, 9, 9, 2, outline=c.t["muted"])
    c.rr(w - 56, y + 70, 9, 9, 2, fill=DARK["code"], outline=c.t["muted"])
    code = ["btnExport.Click += (s, e) =>",
            "    ReportExporter.ExportToExcel(",
            "        gridReport, \"bao-cao.xlsx\");"]
    cy = y + 88
    for line in code:
        c.text(34, cy, line, 11.5, (190, 220, 255), mono=True)
        cy += 18
    y += 178
    y = action_group(c, 12, y, w - 24, [
        dict(label="Đọc file", detail="Forms/ReportForm.cs", state="Xong",
             color=SUCCESS, pill="Chi tiết"),
        dict(label="Tìm trong code", detail='"ReportExporter"', state="Xong",
             color=SUCCESS, pill="Chi tiết"),
        dict(label="Sửa file", detail="Forms/ReportForm.cs", state="Xong",
             color=SUCCESS, stats=("+6", "-2"), pill="Diff"),
        dict(label="Tạo file", detail="Forms/ExportHelper.cs", state="Xong",
             color=SUCCESS, stats=("+18", "-0"), pill="Diff"),
        dict(label="Build", detail="solution", state="Đang chạy…", color=ACCENT),
    ])
    input_area(c, w, h - 232, status="Build…  •  42s  •  model đang phản hồi  •  hàng đợi 2",
               dot=ACCENT, running=True,
               queue=("Rà lại @Forms/ReportForm.cs sau khi build xong",
                      "Viết test cho nút xuất Excel  (+2 dòng)"),
               placeholder="AI đang xử lý — gõ tiếp, Enter để vào hàng đợi…")
    c.save("chat-dark.png")


# ---------------- Chat sáng: chào + submenu chuột phải ----------------
def chat_light():
    w, h = 540, 700
    c = Canvas(w, h, LIGHT)
    y = header(c, w, "qwen3.8-flash · gateway nội bộ") + 2
    card(c, 12, y, w - 24, 92, fill=blend(ACCENT, LIGHT["bg"], 0.08), outline=LIGHT["bg"])
    c.text(24, y + 9, "Sẵn sàng — mô tả việc cần làm ở ô dưới rồi Enter.", 12.5, semi=True)
    c.text(w - 36, y + 7, "×", 15, c.t["muted"], glyph=True)
    c.wrap(24, y + 31,
           "Nút + / Ctrl+V / kéo-thả để đính kèm ảnh, file · lệnh tắt /fix /test /review /explain /comment · đang xử lý vẫn gửi tiếp vào hàng đợi.",
           w - 72, 11.5, c.t["muted"], lh=16)
    chips = ["Giải thích solution", "Build + sửa lỗi", "Viết test"]
    x, cy = 24, y + 62
    for chip in chips:
        cw = c.tw(chip, 11.5) + 16
        c.rr(x, cy, cw, 22, 8, fill=blend(ACCENT, LIGHT["bg"], 0.12), outline=blend(ACCENT, LIGHT["bg"], 0.5))
        c.text(x + 8, cy + 4, chip, 11.5)
        x += cw + 6
    y += 104
    # menu chuột phải minh họa
    card(c, 24, y, 210, 166, fill=LIGHT["card"])
    c.text(38, y + 10, "VibeLor  >", 12.5, semi=True)
    items = ["Giải thích đoạn chọn", "Viết chú thích cho đoạn chọn",
             "Sửa lỗi đoạn chọn", "Refactor đoạn chọn", "Viết test cho đoạn chọn"]
    iy = y + 38
    for it in items:
        if "chú thích" in it:
            c.rr(30, iy - 3, 198, 24, 5, fill=blend(ACCENT, LIGHT["bg"], 0.16))
        c.text(38, iy, it, 12)
        iy += 24
    c.text(252, y + 10, "Chuột phải chỉ 1 dòng VibeLor,", 12, c.t["muted"])
    c.text(252, y + 30, "hover xổ đủ tính năng.", 12, c.t["muted"])
    input_area(c, w, h - 128, status="Sẵn sàng.")
    c.save("chat-light.png")


# ---------------- Demo riêng form nhập prompt (composer) ----------------
def composer_demo():
    w, h = 560, 875
    c = Canvas(w, h, DARK)
    logo(c, 16, 14)
    c.text(54, 12, "Form nhập prompt — composer + hàng đợi", 15, semi=True)
    c.text(54, 34, "Khay queue trên ô nhập · nút Gửi bo góc logo · pill model/action gọn",
           11.5, c.t["muted"])
    y = 62
    c.text(16, y, "Chưa gõ gì (nút gửi mờ):", 12, c.t["muted"], semi=True)
    card(c, 16, y + 22, w - 32, 91, radius=16)
    composer(c, 16, y + 22, w - 32)
    y += 129
    c.text(16, y, "AI đang xử lý — tin gửi tiếp vào hàng đợi (sửa/xóa/đẩy lên đầu):",
           12, c.t["muted"], semi=True)
    card(c, 16, y + 22, w - 32, 209, radius=16)
    composer(c, 16, y + 22, w - 32, running=True,
             queue=("Rà lại @Forms/ReportForm.cs sau khi build xong",
                    "Viết test cho nút xuất Excel  (+2 dòng)",
                    "/review toàn bộ thay đổi vừa rồi"),
             placeholder="AI đang xử lý — gõ tiếp, Enter để vào hàng đợi…")
    y += 247
    c.text(16, y, "Đang sửa mục #2 (nội dung trong ô nhập, nút tick Lưu, Esc hủy):",
           12, c.t["muted"], semi=True)
    card(c, 16, y + 22, w - 32, 183, radius=16)
    composer(c, 16, y + 22, w - 32, editing=1,
             queue=("Rà lại @Forms/ReportForm.cs sau khi build xong",
                    "Viết test cho nút xuất Excel"),
             typed="Viết test cho nút xuất Excel, gồm trường hợp grid rỗng")
    y += 221
    c.text(16, y, "Đã bấm Dừng — hàng đợi tạm dừng, bấm Tiếp tục mới chạy:",
           12, c.t["muted"], semi=True)
    card(c, 16, y + 22, w - 32, 183, radius=16)
    composer(c, 16, y + 22, w - 32, paused=True,
             queue=("Rà lại @Forms/ReportForm.cs sau khi build xong",
                    "Viết test cho nút xuất Excel"),
             placeholder="Mô tả việc cần làm, hoặc hỏi VibeLor…")
    c.save("composer-demo.png")


# ---------------- Demo riêng khối hành động gọn ----------------
def action_demo():
    w, h = 560, 528
    c = Canvas(w, h, DARK)
    logo(c, 16, 14)
    c.text(54, 12, "Hành động AI — một dòng mỗi việc, gom một khối", 15, semi=True)
    c.text(54, 34, "Chỉ tên hành động + trạng thái; pill Chi tiết/Diff bấm mới xổ · lỗi tự xổ",
           11.5, c.t["muted"])
    y = 62
    c.text(16, y, "Một prompt chạy 7 hành động (theme tối):", 12, c.t["muted"], semi=True)
    y = action_group(c, 16, y + 22, w - 32, [
        dict(label="Đọc file", detail="Forms/ReportForm.cs", state="Xong",
             color=SUCCESS, pill="Chi tiết"),
        dict(label="Tìm trong code", detail='"btnExport"', state="Xong",
             color=SUCCESS, pill="Chi tiết"),
        dict(label="Sửa file", detail="Forms/ReportForm.cs", state="Xong",
             color=SUCCESS, stats=("+6", "-2"), pill="Diff",
             body=[("-", "-    btnExport.Visible = false;"),
                   ("+", "+    btnExport.Visible = true;"),
                   ("+", "+    btnExport.Click += BtnExport_Click;")]),
        dict(label="Build", detail="solution", state="Xong",
             color=SUCCESS, pill="Chi tiết"),
        dict(label="Chạy test", detail="ReportTests", state="Lỗi",
             color=DANGER, pill="Chi tiết",
             body=[(" ", "FAIL Export_GridRong: Expected 0 rows, got 1")]),
        dict(label="Sửa file", detail="Forms/ExportHelper.cs", state="Đang chạy…",
             color=ACCENT),
        dict(label="Git status", state="Xong", color=SUCCESS, pill="Chi tiết"),
    ]) + 6
    c.text(16, y, "Cùng khối ở theme sáng:", 12, c.t["muted"], semi=True)
    # vẽ khối sáng trên nền sáng riêng
    ly = y + 22
    c.rr(16, ly, w - 32, 3 * 26 + 2 + 16, 12, fill=LIGHT["bg"], outline=LIGHT["border"])
    saved = c.t
    c.t = LIGHT
    action_group(c, 24, ly + 8, w - 48, [
        dict(label="Đọc file", detail="Forms/ReportForm.cs", state="Xong",
             color=SUCCESS, pill="Chi tiết"),
        dict(label="Sửa file", detail="Forms/ReportForm.cs", state="Xong",
             color=SUCCESS, stats=("+6", "-2"), pill="Diff"),
        dict(label="Build", detail="solution", state="Đang chạy…", color=ACCENT),
    ])
    c.t = saved
    c.save("action-demo.png")


# ---------------- Settings tối: preset + list model + pill duyệt ----------------
def field(c, x, y, w, label, value, hint=None, password=False):
    c.text(x, y, label, 12, semi=True)
    c.rr(x, y + 20, w, 30, 6, fill=c.t["bg"], outline=c.t["border"])
    c.text(x + 8, y + 27, "••••••••••••" if password else value, 12.5)
    yy = y + 54
    if hint:
        c.text(x, yy, hint, 11.5, c.t["muted"])
        yy += 18
    return yy


def settings_dark():
    w, h = 660, 980
    c = Canvas(w, h, DARK)
    logo(c, 16, 12)
    c.text(52, 10, "Cài đặt VibeLor", 15, semi=True)
    c.text(52, 32, "API OpenAI-compatible · chọn model từ list · timeout rõ ràng",
           11.5, c.t["muted"])
    card(c, 14, 62, w - 34, 560)
    x, iw = 28, w - 62
    c.text(x, 74, "API", 13.5, semi=True)
    c.text(x, 96, "Nhà cung cấp", 12, semi=True)
    combo(c, x, 116, "Tùy chỉnh — gateway nội bộ", 300)
    y = field(c, x, 152, iw, "Base URL", "https://gateway-noi-bo/v1")
    y = field(c, x, y + 2, iw, "API key", "", password=True)
    # Model + nút Chọn + panel list đang xổ
    c.text(x, y + 2, "Model", 12, semi=True)
    c.rr(x, y + 22, iw - 92, 30, 6, fill=c.t["bg"], outline=ACCENT)
    c.text(x + 8, y + 29, "qwen3.8-flash", 12.5)
    button(c, x + iw - 84, y + 23, "Chọn v", primary=True, pad=12)
    py = y + 58
    card(c, x, py, iw, 150, fill=DARK["input"], radius=8)
    c.rr(x + 10, py + 10, iw - 150, 26, 6, fill=DARK["bg"], outline=c.t["border"])
    c.text(x + 18, py + 15, "Tìm model…", 11.5, c.t["muted"])
    c.text(x + iw - 128, py + 15, "[ ] Hiện tất cả", 11.5, c.t["muted"])
    models = [("qwen3.8-flash", True), ("qwen3.8-plus", False),
              ("qwen-coder-plus", False), ("deepseek-v3", False)]
    my = py + 46
    for name, sel in models:
        if sel:
            c.rr(x + 8, my - 3, iw - 16, 24, 5, fill=blend(ACCENT, DARK["bg"], 0.35))
        c.text(x + 16, my, ("✓ " if sel else "   ") + name, 12,
               WHITE if sel else c.t["text"], mono=True)
        my += 25
    y = py + 160
    c.text(x, y, "Đã tải 4 model từ gateway — bấm để chọn, vẫn gõ tay được.",
           11.5, SUCCESS)
    y += 24
    half = (iw - 14) / 2
    y1 = field(c, x, y, half, "Timeout chờ phản hồi (giây)", "120")
    field(c, x + half + 14, y, half, "Timeout im lặng stream (giây)", "120")
    y2 = field(c, x, y1, half, "Max output tokens mỗi lượt", "16384")
    field(c, x + half + 14, y1, half, "Context window (token)", "250000")
    # Quyền agent: pill duyệt
    card(c, 14, 634, w - 34, 240)
    c.text(x, 646, "Quyền agent", 13.5, semi=True)
    c.text(x, 668, "Chế độ duyệt — bấm chọn, không tick thì hỏi confirm từng thay đổi.",
           11.5, c.t["muted"])
    pills = ["Ask", "AutoEdit", "FullAuto", "Custom"]
    px = x
    for i, label in enumerate(pills):
        pw = c.tw(label, 12.5, semi=True) + 30
        if i == 3:
            c.rr(px, 692, pw, 30, 15, fill=blend(ACCENT2, ACCENT, 0.45))
            c.text(px + 15, 698, label, 12.5, WHITE, semi=True)
        else:
            c.rr(px, 692, pw, 30, 15, fill=DARK["input"], outline=c.t["border"])
            c.text(px + 15, 698, label, 12.5)
        px += pw + 8
    ticks = [("Sửa file có sẵn", True), ("Tạo file mới", True),
             ("Xóa file", False), ("Chạy lệnh terminal", False),
             ("Build / chạy test", True)]
    ty = 736
    for label, on in ticks:
        c.rr(x, ty + 2, 14, 14, 3, fill=ACCENT if on else c.t["bg"],
             outline=ACCENT if on else c.t["border"])
        if on:
            c.text(x + 3, ty + 1, "✓", 11, WHITE, glyph=True)
        c.text(x + 20, ty, label, 12.5)
        ty += 24
    c.text(16, h - 70, "Kết nối OK. Đã tải 4 model — chọn trong list ở trên.",
           12, SUCCESS)
    labels = [("Kiểm tra kết nối", False), ("Khôi phục mặc định", False),
              ("Hủy", False), ("Lưu", True)]
    total = sum(c.tw(l, 12.5, semi=p) + 24 + 6 for l, p in labels) - 6
    bx = w - 14 - total
    for l, p in labels:
        bx += button(c, bx, h - 42, l, primary=p) + 6
    c.save("settings-dark.png")


# ---------------- Approval diff tối ----------------
def approval_dark():
    w, h = 880, 545
    c = Canvas(w, h, DARK)
    role(c, 16, 12, "VibeLor", ACCENT, "CẦN XÁC NHẬN")
    c.text(16, 42, "AI cần xác nhận — Sửa file", 15, semi=True)
    chip = "edit_file"
    cw = c.tw(chip, 11.5, mono=True) + 16
    c.rr(w - 16 - cw, 40, cw, 22, 9, fill=blend(ACCENT, DARK["bg"], 0.15), outline=ACCENT)
    c.text(w - 16 - cw + 8, 44, chip, 11.5, ACCENT, mono=True)
    c.text(16, 70, "Forms/ReportForm.cs", 12, c.t["muted"], mono=True)
    px = 16 + c.tw("Forms/ReportForm.cs", 12, mono=True) + 12
    px += c.text(px, 70, "+6", 12, SUCCESS, semi=True) + 8
    c.text(px, 70, "-2", 12, DANGER, semi=True)
    lines = [
        ("@@", "@@ -42,8 +42,12 @@ private void ReportForm_Load(...)"),
        (" ", "     InitializeComponent();"),
        ("-", "-    btnExport.Visible = false;"),
        ("+", "+    btnExport.Visible = true;"),
        ("+", "+    btnExport.Click += BtnExport_Click;"),
        (" ", " }"),
        ("+", "+private void BtnExport_Click(object sender, EventArgs e)"),
        ("+", "+{"),
        ("+", "+    ReportExporter.ExportToExcel(gridReport, \"bao-cao.xlsx\");"),
        ("+", "+}"),
        (" ", " private void LoadReportData()"),
        ("-", "-    gridReport.DataSource = _service.GetAll();"),
        ("+", "+    gridReport.DataSource = _service.GetAll().ToList();"),
        (" ", " }"),
    ]
    card(c, 14, 96, w - 28, h - 96 - 110, fill=DARK["code"])
    y = 108
    for idx, (kind, line) in enumerate(lines):
        c.text(24, y, str(idx + 1).rjust(3), 12,
               blend(c.t["text"], c.t["bg"], 0.4), mono=True)
        color = SUCCESS if kind == "+" else DANGER if kind == "-" else ACCENT if kind == "@@" else c.t["text"]
        if kind in "+-":
            bg = blend(SUCCESS if kind == "+" else DANGER, DARK["bg"], 0.16)
            c.d.rectangle([66 * S, (y - 1) * S, (w - 24) * S, (y + 16) * S], fill=bg)
        c.text(74, y, line, 12, color, mono=True)
        y += 18
    ty = h - 92
    c.rr(16, ty + 2, 15, 15, 3, fill=DARK["bg"], outline=c.t["border"])
    c.text(38, ty, "Tự duyệt loại này từ nay (Sửa file) — đổi lại trong Cài đặt > Quyền agent",
           12.5)
    c.text(16, h - 40, "Enter = áp dụng · Esc = từ chối", 11.5, c.t["muted"])
    bx = w - 14
    for label, primary in [("Áp dụng", True), ("Từ chối", False)]:
        bw = c.tw(label, 12.5, semi=primary) + 28
        bx -= bw
        button(c, bx, h - 48, label, primary=primary, pad=14)
        bx -= 8
    c.save("approval-diff-dark.png")


# ---------------- Hộp chọn phương án ----------------
def choice_dark():
    w, h = 640, 470
    c = Canvas(w, h, DARK)
    role(c, 18, 14, "VibeLor", ACCENT, "CẦN BẠN CHỌN")
    c.wrap(18, 48, "Form báo cáo nên xuất Excel bằng thư viện nào?",
           w - 36, 14, semi=True)
    options = [
        ("Dùng ReportExporter sẵn có", "Không thêm package, đúng chuẩn code hiện tại.", True),
        ("Thêm EPPlus", "Định dạng đẹp hơn nhưng thêm dependency + license.", False),
        ("Xuất CSV thay Excel", "Đơn giản nhất, mất định dạng cột.", False),
    ]
    y = 92
    for i, (label, desc, rec) in enumerate(options):
        card(c, 18, y, w - 36, 84, bar=ACCENT if rec else None)
        c.d.ellipse([34 * S, (y + 16) * S, 62 * S, (y + 44) * S],
                    fill=blend(ACCENT2, ACCENT, 0.45))
        nw = c.tw(str(i + 1), 13, bold=True)
        c.text(48 - nw / 2, y + 21, str(i + 1), 13, WHITE, bold=True)
        lw = c.text(76, y + 14, label, 13, semi=True)
        if rec:
            badge(c, 76 + lw + 10, y + 13, "KHUYẾN NGHỊ", SUCCESS)
        c.wrap(76, y + 40, desc, w - 130, 12, c.t["muted"])
        y += 96
    c.text(18, h - 44, "Bấm chọn phương án · phím 1–3 · Esc hủy (không tự chọn mặc định)",
           11.5, c.t["muted"])
    c.save("choice-dark.png")


# ---------------- Demo chọn/copy từng đoạn trong chat ----------------
def select_copy_demo():
    w, h = 560, 500
    c = Canvas(w, h, DARK)
    logo(c, 16, 14)
    c.text(54, 12, "Chọn/copy từng đoạn như text thường", 15, semi=True)
    c.text(54, 34, "Kéo dê bôi đen đoạn cần lấy · Ctrl+C · chuột phải Sao chép đoạn chọn",
           11.5, c.t["muted"])
    y = 62
    card(c, 16, y, w - 32, 252)
    role(c, 28, y + 10, "VibeLor", ACCENT, "TRẢ LỜI")
    # đoạn văn với vùng chọn accent phủ từ giữa dòng 1 tới giữa dòng 3
    lines = [
        "Nguyên nhân là nút btnExport bị ẩn trong",
        "ReportForm_Load, nên người dùng không thấy",
        "để bấm. Tôi đã bật lại nút và gắn sự kiện",
        "xuất Excel dùng ReportExporter sẵn có.",
    ]
    ly = y + 40
    sel = blend(ACCENT, DARK["card"], 0.55)
    for i, line in enumerate(lines):
        if i == 0:
            x0 = 28 + c.tw("Nguyên nhân là nút ", 12.5)
            c.d.rectangle([x0 * S, (ly - 1) * S, (28 + c.tw(line, 12.5) + 3) * S, (ly + 17) * S], fill=sel)
        elif i == 1:
            c.d.rectangle([28 * S, (ly - 1) * S, (28 + c.tw(line, 12.5) + 3) * S, (ly + 17) * S], fill=sel)
        elif i == 2:
            x1 = 28 + c.tw("để bấm. Tôi đã bật lại nút", 12.5)
            c.d.rectangle([28 * S, (ly - 1) * S, x1 * S, (ly + 17) * S], fill=sel)
        c.text(28, ly, line, 12.5)
        ly += 19
    # code block, chọn riêng một đoạn code
    cy = ly + 10
    card(c, 28, cy, w - 56, 104, fill=DARK["code"], radius=8)
    c.text(38, cy + 7, "csharp", 10.5, c.t["muted"], mono=True)
    c.rr(w - 66, cy + 6, 9, 9, 2, outline=c.t["muted"])
    c.rr(w - 70, cy + 10, 9, 9, 2, fill=DARK["code"], outline=c.t["muted"])
    c.d.line([28 * S, (cy + 26) * S, (w - 28) * S, (cy + 26) * S],
             fill=c.t["border"], width=S)
    code = ["btnExport.Visible = true;",
            "btnExport.Click += BtnExport_Click;",
            "ReportExporter.ExportToExcel(grid);"]
    ky = cy + 34
    for i, line in enumerate(code):
        if i == 1:
            c.d.rectangle([36 * S, (ky - 1) * S,
                           (38 + c.tw(line, 11.5, mono=True)) * S, (ky + 16) * S],
                          fill=blend(ACCENT, DARK["code"], 0.55))
        c.text(38, ky, line, 11.5, (190, 220, 255), mono=True)
        ky += 19
    # menu chuột phải nổi cạnh vùng chọn
    mx, my = w - 252, y + 158
    card(c, mx, my, 224, 76, fill=DARK["input"], radius=8)
    c.rr(mx + 5, my + 6, 214, 30, 6, fill=blend(ACCENT, DARK["input"], 0.35))
    c.text(mx + 16, my + 12, "Sao chép đoạn chọn", 12.5, WHITE)
    c.text(mx + 16, my + 44, "Sao chép toàn bộ tin nhắn", 12.5)
    yy = y + 268
    c.text(16, yy, "Kéo qua nhiều đoạn văn trong cùng câu trả lời cũng được;",
           12, c.t["muted"])
    c.text(16, yy + 20, "trong code block / chi tiết hành động / diff chọn riêng từng đoạn.",
           12, c.t["muted"])
    c.text(16, yy + 48, "Đang bôi đen khi AI còn stream: chữ không bị dựng lại dưới tay,",
           12, c.t["muted"])
    c.text(16, yy + 68, "bỏ chọn xong hiển thị tự cập nhật bù.", 12, c.t["muted"])
    c.save("select-copy-demo.png")


# ---------------- Demo Luật của tôi: thêm rule + bật/tắt từng rule ----------------
def rules_demo():
    w, h = 620, 700
    c = Canvas(w, h, DARK)
    logo(c, 16, 14)
    c.text(54, 12, "Luật của tôi (Rules)", 15, semi=True)
    c.text(54, 34, "Cài đặt > Luật của tôi · chỉ rule đang bật AI mới áp dụng",
           11.5, c.t["muted"])
    card(c, 16, 62, w - 32, 486)
    x = 30
    c.text(x, 76, "Luật của tôi (Rules)", 13.5, semi=True)
    c.wrap(x, 98, "Rule đang BẬT được nạp vào mỗi lượt để AI áp dụng (mọi solution). "
                  "Tắt rule nào thì AI không thấy rule đó.", w - 60, 11.5, c.t["muted"])
    c.text(x, 140, "Đang bật: 2/3 rule — AI áp dụng các rule đang bật", 12, ACCENT, semi=True)
    rules = [
        ("Chú thích tiếng Việt", "Luôn viết chú thích (comment) bằng tiếng Việt, giải thích ý định.", True),
        ("Không đổi tên public", "Không đổi tên biến/hàm public nếu chưa hỏi tôi.", True),
        ("Ưu tiên EPPlus", "Xuất Excel thì dùng EPPlus thay ReportExporter.", False),
    ]
    y = 166
    for title, content, on in rules:
        alpha = 1.0 if on else 0.55
        card(c, x, y, w - 60, 76, fill=DARK["input"], radius=10)
        # tick Bật
        c.rr(x + 10, y + 12, 15, 15, 3, fill=ACCENT if on else DARK["bg"],
             outline=ACCENT if on else c.t["border"])
        if on:
            c.text(x + 13, y + 11, "✓", 11, WHITE, glyph=True)
        c.text(x + 30, y + 11, "Bật", 12, blend(c.t["text"], DARK["input"], alpha))
        # ô tiêu đề
        c.rr(x + 66, y + 8, w - 60 - 66 - 42, 28, 8, fill=DARK["card"], outline=c.t["border"])
        c.text(x + 74, y + 14, title, 12.5, blend(c.t["text"], DARK["card"], alpha))
        c.text(x + w - 60 - 28, y + 12, "×", 15, c.t["muted"], glyph=True)
        # ô nội dung
        c.rr(x + 10, y + 42, w - 80, 26, 8, fill=DARK["card"], outline=c.t["border"])
        shown = content
        while shown and c.tw(shown, 12) > w - 100:
            shown = shown[:-1]
        if shown != content:
            shown = shown.rstrip() + "…"
        c.text(x + 18, y + 48, shown, 12, blend(c.t["text"], DARK["card"], alpha))
        y += 86
    bx = x
    bx += button(c, bx, y + 2, "+ Thêm rule", primary=True) + 8
    bx += button(c, bx, y + 2, "Bật tất cả", ghost=True) + 4
    button(c, bx, y + 2, "Tắt tất cả", ghost=True)
    y += 44
    c.text(x, y, "File luật dự án trong workspace (AGENTS.md / .vibelor/rules)",
           12, semi=True)
    y += 24
    for label, on in [("AGENTS.md", True), (".vibelor/rules/style.md", False)]:
        c.rr(x, y + 2, 14, 14, 3, fill=ACCENT if on else DARK["bg"],
             outline=ACCENT if on else c.t["border"])
        if on:
            c.text(x + 3, y + 1, "✓", 11, WHITE, glyph=True)
        c.text(x + 20, y, label, 12, blend(c.t["text"], DARK["card"], 1.0 if on else 0.55),
               mono=True)
        y += 24
    c.text(16, 566, "Bật/tắt áp dụng từ lượt tiếp theo, không cần chat mới;",
           12, c.t["muted"])
    c.text(16, 586, "đang chạy mà lưu thì lượt hiện tại giữ nguyên, lượt sau mới ăn rule mới.",
           12, c.t["muted"])
    c.save("rules-demo.png")


def git_demo():
    w, h = 680, 760
    c = Canvas(w, h, DARK)
    logo(c, 16, 14)
    c.text(54, 12, "Git", 15, semi=True)
    c.text(54, 34, "Panel Git · mọi thao tác ghi qua hộp duyệt", 11.5, c.t["muted"])
    # trạng thái repo
    card(c, 16, 62, w - 32, 64, bar=ACCENT)
    c.text(32, 74, "main...origin/main [ahead 1, behind 2] | 3 file thay đổi chưa commit",
           12.5, semi=True)
    c.text(32, 98, "Thao tác nguy hiểm (force push, reset --hard, clean) luôn hỏi từng lần.",
           11.5, c.t["muted"])
    y = 142
    def section(title):
        nonlocal y
        c.text(16, y, title, 13, semi=True)
        y += 26
    def row(labels):
        nonlocal y
        x = 16
        for label, primary in labels:
            x += button(c, x, y, label, primary=primary, ghost=not primary) + 8
        y += 44
    section("Đồng bộ remote — pull code mới nhất / merge / push")
    c.rr(16, y, 110, 30, 8, fill=DARK["input"], outline=c.t["border"])
    c.text(26, y + 7, "origin", 12, mono=True)
    c.rr(138, y, 150, 30, 8, fill=DARK["input"], outline=c.t["border"])
    c.text(148, y + 7, "main", 12, mono=True)
    c.text(300, y + 7, "remote / branch (trống = upstream)", 11.5, c.t["muted"])
    y += 42
    row([("Fetch", False), ("Pull mới nhất", True), ("Pull (merge)", False),
         ("Push", True), ("Push -u", False)])
    section("Stage + commit")
    c.rr(16, y, w - 32, 30, 8, fill=DARK["input"], outline=c.t["border"])
    c.text(26, y + 7, "Sửa lỗi đăng nhập khi token hết hạn", 12)
    y += 42
    row([("Stage tất cả", False), ("Commit", True), ("Stash cất", False), ("Stash lấy ra", False)])
    section("Branch + merge")
    c.rr(16, y, 260, 30, 8, fill=DARK["input"], outline=c.t["border"])
    c.text(26, y + 7, "feature/login", 12, mono=True)
    c.text(240, y + 7, "▾", 12, c.t["muted"], glyph=True)
    y += 42
    row([("Chuyển branch", False), ("Merge vào branch hiện tại", True), ("Xóa branch", False)])
    section("Xem (không cần duyệt)")
    row([("Làm mới", False), ("Status", False), ("Diff", False), ("Log", False),
         ("Remote", False), ("Tag", False), ("Stash", False)])
    section("Nguy hiểm — luôn hỏi từng lần")
    x = 16
    for label in ["Push ép (force-with-lease)", "Clean xem thử", "Clean thật", "Reset --hard HEAD"]:
        x += button(c, x, y, label, danger=True, ghost=True) + 8
    y += 48
    # kết quả
    card(c, 16, y, w - 32, 96, fill=DARK["code"])
    c.text(30, y + 12, "OK: pull", 12, SUCCESS, mono=True)
    c.text(30, y + 34, "Updating 9f31c2a..b77e10d  Fast-forward", 12, mono=True)
    c.text(30, y + 56, "Sau pull: main...origin/main | working tree sạch", 12, mono=True)
    c.save("git-demo.png")


def attach_demo():
    w, h = 560, 640
    c = Canvas(w, h, DARK)
    logo(c, 16, 14)
    c.text(54, 12, "Đính kèm ảnh / file — paste, nút +, kéo-thả", 15, semi=True)
    c.text(54, 34, "Ctrl+V dán ảnh chụp màn hình không cần lưu file · thumbnail + chip file, bấm × để gỡ",
           11.5, c.t["muted"])
    y = 62
    # welcome gon + X
    c.text(16, y, "Chat mới: hướng dẫn gọn 2 dòng + 3 nút nhanh + nút × đóng:", 12, c.t["muted"], semi=True)
    wy = y + 22
    card(c, 16, wy, w - 32, 92, fill=blend(ACCENT, DARK["bg"], 0.08), outline=DARK["bg"])
    c.text(28, wy + 9, "Sẵn sàng — mô tả việc cần làm ở ô dưới rồi Enter.", 12.5, semi=True)
    c.text(w - 40, wy + 7, "×", 15, c.t["muted"], glyph=True)
    c.wrap(28, wy + 31,
           "Nút + / Ctrl+V / kéo-thả để đính kèm ảnh, file · lệnh tắt /fix /test /review /explain /comment · đang xử lý vẫn gửi tiếp vào hàng đợi.",
           w - 84, 11.5, c.t["muted"], lh=16)
    x = 28
    for chip in ["Giải thích solution", "Build + sửa lỗi", "Viết test"]:
        cw = c.tw(chip, 11.5) + 16
        c.rr(x, wy + 62, cw, 22, 8, fill=blend(ACCENT, DARK["bg"], 0.14), outline=blend(ACCENT, DARK["bg"], 0.5))
        c.text(x + 8, wy + 66, chip, 11.5)
        x += cw + 6
    y = wy + 92 + 18
    # tin user trong suot + thumbnail
    c.text(16, y, "Tin đã gửi: thẻ trong suốt hòa nền, ảnh hiện thumbnail bấm xem lớn:", 12, c.t["muted"], semi=True)
    uy = y + 22
    card(c, 16, uy, w - 32, 108, fill=blend(ACCENT, DARK["bg"], 0.08), outline=DARK["bg"])
    role(c, 28, uy + 9, "Bạn", SUCCESS, "YÊU CẦU")
    c.text(28, uy + 34, "Lỗi này là sao, sửa giúp tôi", 12.5)
    fake_screenshot(c, 28, uy + 56, 74, 44)
    y = uy + 108 + 18
    # composer co dinh kem
    c.text(16, y, "Composer: khay đính kèm trên ô nhập, nút + trước @ / :", 12, c.t["muted"], semi=True)
    cy = y + 22
    card(c, 16, cy, w - 32, 175, radius=16)
    composer(c, 16, cy, w - 32, typed="Xem ảnh lỗi và log đính kèm, tìm nguyên nhân",
             attachments=(("image",), ("file", "error.log", "12,4 KB")))
    c.save("attach-demo.png")



chat_dark()
git_demo()
rules_demo()
select_copy_demo()
chat_light()
action_demo()
composer_demo()
attach_demo()
settings_dark()
approval_dark()
choice_dark()
