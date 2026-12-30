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

DARK = dict(bg=(37, 37, 38), card=(45, 45, 48), border=(69, 69, 74),
            text=(241, 241, 241), muted=(168, 168, 173), input=(58, 58, 62),
            code=(30, 30, 34))
LIGHT = dict(bg=(245, 245, 245), card=(252, 252, 252), border=(205, 205, 208),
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


def composer(c, x, y, w, typed="", chips=(), running=False):
    """Composer: một thẻ liền mạch — chip @file/lệnh (khi có) → ô nhập
    → vạch ngăn → toolbar @ / + pill model/chế độ/duyệt + nút Gửi/Dừng tròn.
    Cả hàng toolbar cao 32, nút tròn 32 căn thẳng hàng, icon vector trùng tâm
    (1.2.18 sửa nút 34 bo 8 lệch hàng ở 1.2.17). Đang xử lý: cùng ô đổi Dừng."""
    top = y + 12
    if chips:
        cx = x + 12
        for chip in chips:
            cx += mention_chip(c, cx, top, chip) + 6
        top += 27
    text_y = top
    if typed:
        c.wrap(x + 14, text_y, typed, w - 28, 13)
    else:
        c.text(x + 14, text_y, "Mô tả việc cần làm, hoặc hỏi VibeLor…",
               13, c.t["muted"])
    div_y = text_y + 40
    c.d.line([(x + 12) * S, div_y * S, (x + w - 12) * S, div_y * S],
             fill=blend(c.t["border"], c.t["card"], 0.55), width=S)
    bar_y = div_y + 8
    # nút nhanh @ và / (ghost, chữ mờ) — cao 32 thẳng hàng toolbar
    for i, glyph in enumerate(("@", "/")):
        gx = x + 8 + i * 30
        gw = c.tw(glyph, 14, semi=True)
        c.text(gx + (28 - gw) / 2, bar_y + 6, glyph, 14, c.t["muted"], semi=True)
    px = x + 70
    px += combo(c, px, bar_y, "qwen3.8-flash", 132, h=32) + 6
    px += combo(c, px, bar_y, "Agent", 70, h=32) + 6
    combo(c, px, bar_y, "Ask", 84, h=32)
    # nút Gửi/Dừng tròn 32, cùng ô: đang xử lý đổi ô vuông Dừng tại chỗ
    sx = x + w - 12 - 32
    cx, cy = sx + 16, bar_y + 16
    if running:
        c.d.ellipse([sx * S, bar_y * S, (sx + 32) * S, (bar_y + 32) * S],
                    fill=c.t["input"], outline=DANGER, width=S)
        c.rr(cx - 5, cy - 5, 10, 10, 2, fill=DANGER)
    else:
        fill = blend(ACCENT2, ACCENT, 0.45) if typed else blend(ACCENT, c.t["card"], 0.42)
        c.d.ellipse([sx * S, bar_y * S, (sx + 32) * S, (bar_y + 32) * S], fill=fill)
        fg = WHITE if typed else blend(WHITE, fill, 0.7)
        # mũi tên vector trùng tâm nút (không glyph chữ lệch metric font)
        c.d.line([(cx * S, (cy + 5.5) * S), (cx * S, (cy - 5.5) * S)],
                 fill=fg, width=int(1.9 * S))
        c.d.line([((cx - 5) * S, (cy - 0.5) * S), (cx * S, (cy - 5.5) * S),
                  ((cx + 5) * S, (cy - 0.5) * S)], fill=fg, width=int(1.9 * S), joint="curve")
    return (bar_y + 32 + 8) - y


def input_area(c, w, y, status="Xong.", dot=SUCCESS, typed="", token="Token 8.420 · ~3% context",
               chips=()):
    # chiều cao thẻ: chip (27) + chữ (34) + ngăn/toolbar (50) + đệm
    card_h = 12 + (27 if chips else 0) + 40 + 8 + 32 + 8
    card(c, 10, y, w - 20, card_h, radius=16)
    composer(c, 10, y, w - 20, typed=typed, chips=chips)
    sy = y + card_h + 8
    c.d.ellipse([14 * S, (sy + 4) * S, 22 * S, (sy + 12) * S], fill=dot)
    c.text(28, sy, status, 11.5, c.t["muted"])
    if token:
        c.text(w - 14 - c.tw(token, 11), sy, token, 11, c.t["muted"])


# ---------------- Chat tối: yêu cầu / trả lời+code / hành động ----------------
def action_card(c, w, y, label, tool, state, state_color, detail=None, stats=None):
    hh = 64 if detail else 46
    card(c, 12, y, w - 24, hh, bar=state_color)
    badge(c, 24, y + 9, "HÀNH ĐỘNG", WARNING)
    c.text(112, y + 9, label, 12.5, semi=True)
    tw = c.tw(tool, 11, mono=True) + 14
    c.rr(w - 24 - tw, y + 8, tw, 19, 9, fill=blend(ACCENT, c.t["card"], 0.14))
    c.text(w - 24 - tw + 7, y + 11, tool, 11, ACCENT, mono=True)
    c.text(24, y + 30, state, 11.5, state_color, semi=True)
    x = 24 + c.tw(state, 11.5, semi=True) + 10
    if stats:
        x += c.text(x, y + 30, stats[0], 11.5, SUCCESS, semi=True) + 7
        x += c.text(x, y + 30, stats[1], 11.5, DANGER, semi=True) + 12
    if detail:
        c.text(x, y + 30, "> " + detail, 11.5, c.t["muted"])
    return y + hh + 8


def chat_dark():
    w, h = 540, 800
    c = Canvas(w, h, DARK)
    y = header(c, w, "qwen3.8-flash · https://gateway-noi-bo/v1") + 2
    card(c, 12, y, w - 24, 74, fill=blend(ACCENT, DARK["bg"], 0.16),
         outline=blend(ACCENT, DARK["bg"], 0.45))
    role(c, 24, y + 9, "Bạn", SUCCESS, "YÊU CẦU")
    c.wrap(24, y + 36, "Thêm nút xuất Excel cho form báo cáo, build kiểm chứng giúp tôi",
           w - 48, 12.5)
    y += 84
    card(c, 12, y, w - 24, 168)
    role(c, 24, y + 9, "VibeLor", ACCENT, "TRẢ LỜI")
    c.wrap(24, y + 36, "Tôi dùng lại ReportExporter sẵn có, gắn vào nút btnExport:",
           w - 48, 12.5)
    card(c, 24, y + 62, w - 48, 92, fill=DARK["code"], radius=8)
    c.text(34, y + 68, "csharp", 10.5, c.t["muted"], mono=True)
    c.text(w - 86, y + 68, "Sao chép", 10.5, ACCENT, semi=True)
    code = ["btnExport.Click += (s, e) =>",
            "    ReportExporter.ExportToExcel(",
            "        gridReport, \"bao-cao.xlsx\");"]
    cy = y + 88
    for line in code:
        c.text(34, cy, line, 11.5, (190, 220, 255), mono=True)
        cy += 18
    y += 178
    y = action_card(c, w, y, "Đọc file", "read_file", "Xong", SUCCESS,
                    "Forms/ReportForm.cs")
    y = action_card(c, w, y, "Sửa file", "edit_file", "Xong", SUCCESS,
                    "Xem diff", ("+6", "-2"))
    y = action_card(c, w, y, "Build", "build_solution", "Đang chạy…", ACCENT,
                    "MSBuild VS2022")
    input_area(c, w, h - 158, status="Build…  •  42s  •  model đang phản hồi",
               dot=ACCENT,
               typed="Xong build thì rà lại @Forms/ReportForm.cs giúp tôi",
               chips=("@Forms/ReportForm.cs",))
    c.save("chat-dark.png")


# ---------------- Chat sáng: chào + submenu chuột phải ----------------
def chat_light():
    w, h = 540, 700
    c = Canvas(w, h, LIGHT)
    y = header(c, w, "qwen3.8-flash · gateway nội bộ") + 2
    card(c, 12, y, w - 24, 196)
    role(c, 24, y + 10, "VibeLor", ACCENT, "SẴN SÀNG")
    c.text(24, y + 38, "Sẵn sàng vibe code A-Z trong Visual Studio 2022.", 13, semi=True)
    yy = c.wrap(24, y + 64,
                "Agent tự đọc/sửa/tạo file, build, test, sửa lỗi tới khi xong.\n"
                "Bôi đen code > chuột phải > VibeLor xổ: Giải thích / Viết chú thích / Sửa lỗi / Refactor / Viết test.",
                w - 48, 12.5, c.t["muted"])
    chips = ["Giải thích solution này", "Build và sửa lỗi", "/fix", "/comment"]
    x, cy = 24, yy + 8
    for chip in chips:
        cw = c.tw(chip, 12) + 20
        if x + cw > w - 24:
            x, cy = 24, cy + 36
        c.rr(x, cy, cw, 28, 8, fill=blend(ACCENT, LIGHT["bg"], 0.12), outline=ACCENT)
        c.text(x + 10, cy + 6, chip, 12)
        x += cw + 6
    y += 208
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
    w, h = 560, 545
    c = Canvas(w, h, DARK)
    logo(c, 16, 14)
    c.text(54, 12, "Form nhập prompt — composer mới", 15, semi=True)
    c.text(54, 34, "Một thẻ liền mạch · chip ngữ cảnh · toolbar trong thẻ · nút gửi tròn",
           11.5, c.t["muted"])
    c.text(16, 66, "Chưa gõ gì (nút gửi mờ):", 12, c.t["muted"], semi=True)
    card(c, 16, 88, w - 32, 102, radius=16)
    composer(c, 16, 88, w - 32)
    c.text(16, 206, "Đang gõ, có @file + lệnh tắt (chip hiện, nút gửi sáng):",
           12, c.t["muted"], semi=True)
    card(c, 16, 228, w - 32, 129, radius=16)
    composer(c, 16, 228, w - 32,
             typed="/fix lỗi null khi bấm xuất Excel ở @Forms/ReportForm.cs",
             chips=("/fix", "@Forms/ReportForm.cs"))
    c.text(16, 373, "Đang xử lý (cùng ô đổi nút Dừng, Cài đặt/Lịch sử vẫn mở được):",
           12, c.t["muted"], semi=True)
    card(c, 16, 395, w - 32, 102, radius=16)
    composer(c, 16, 395, w - 32, running=True)
    c.text(16, 512, "Enter gửi · Shift+Enter xuống dòng · @ đính kèm · / lệnh tắt",
           11.5, c.t["muted"])
    c.save("composer-demo.png")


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


chat_dark()
chat_light()
composer_demo()
settings_dark()
approval_dark()
choice_dark()
