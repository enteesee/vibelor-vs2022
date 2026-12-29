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

ACCENT = (47, 124, 246)
ACCENT_DARK = (31, 95, 196)
SUCCESS = (46, 160, 67)
DANGER = (209, 52, 56)
WARNING = (176, 125, 16)
WHITE = (255, 255, 255)

DARK = dict(bg=(37, 37, 38), card=(37, 37, 38), border=(63, 63, 70),
            text=(241, 241, 241), muted=(173, 173, 173), input=(30, 30, 30))
LIGHT = dict(bg=(245, 245, 245), card=(245, 245, 245), border=(204, 206, 219),
             text=(30, 30, 30), muted=(104, 104, 104), input=(255, 255, 255))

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


def logo(c, x, y, size=26):
    c.rr(x, y, size, size, 7, fill=ACCENT)
    w = c.tw("V", size * 0.58, bold=True)
    c.text(x + (size - w) / 2, y + size * 0.16, "V", size * 0.58, WHITE, bold=True)


def button(c, x, y, label, primary=False, danger=False, ghost=False, pad=12):
    w = c.tw(label, 12.5, semi=primary) + pad * 2
    h = 28
    if primary:
        c.rr(x, y, w, h, 6, fill=DANGER if danger else ACCENT,
             outline=DANGER if danger else ACCENT_DARK)
        c.text(x + pad, y + 5, label, 12.5, WHITE, semi=True)
    elif ghost:
        c.text(x + 8, y + 5, label, 12.5, blend(c.t["text"], c.t["bg"], 0.9))
        w = c.tw(label, 12.5) + 16
    else:
        c.rr(x, y, w, h, 6, fill=c.t["bg"], outline=DANGER if danger else c.t["border"])
        c.text(x + pad, y + 5, label, 12.5, DANGER if danger else c.t["text"])
    return w


def combo(c, x, y, label, w=96):
    c.rr(x, y, w, 26, 3, fill=c.t["bg"], outline=c.t["border"])
    c.text(x + 8, y + 5, label, 12)
    c.text(x + w - 18, y + 6, "▾", 11, c.t["muted"], glyph=True)
    return w


def card(c, x, y, w, h, bar=None, fill=None, outline=None, radius=10):
    c.rr(x, y, w, h, radius, fill=fill or c.t["card"], outline=outline or c.t["border"])
    if bar:
        c.d.rounded_rectangle([x * S, y * S, (x + 3) * S, (y + h) * S], radius=radius * S, fill=bar)
        c.d.rectangle([(x + 1.5) * S, y * S, (x + 3) * S, (y + h) * S], fill=bar)


def role(c, x, y, name, dot):
    c.d.ellipse([x * S, (y + 4) * S, (x + 8) * S, (y + 12) * S], fill=dot)
    c.text(x + 14, y, name.upper(), 10.5, c.t["muted"], semi=True)


def header(c, w, caption, token=True):
    logo(c, 10, 8)
    c.text(44, 6, "VibeLor", 14, semi=True)
    c.text(44, 26, caption, 11, c.t["muted"])
    labels = ["Lịch sử", "Undo", "Chat mới", "Cài đặt"]
    total = sum(c.tw(l, 12.5) + 18 for l in labels)
    x = w - 8 - total
    for l in labels:
        x += button(c, x, 8, l, ghost=True) + 2
    # toolbar
    y = 52
    c.text(10, y + 5, "Chế độ", 11.5, c.t["muted"])
    combo(c, 52, y, "Agent")
    c.text(158, y + 5, "Duyệt", 11.5, c.t["muted"])
    combo(c, 196, y, "Ask")
    if token:
        tok = "Token: 12.480 (vào 11.204 · ra 1.276)"
        c.text(w - 10 - c.tw(tok, 11.5), y + 5, tok, 11.5, c.t["muted"])
    c.d.line([10 * S, 90 * S, (w - 10) * S, 90 * S], fill=c.t["border"], width=S)
    return 98


def input_area(c, w, y, status="Xong.", dot=SUCCESS, typed=""):
    card(c, 10, y, w - 20, 86)
    if typed:
        c.wrap(22, y + 12, typed, w - 150, 12.5)
    bw = button(c, w - 10 - 12 - c.tw("Gửi", 12.5, semi=True) - 32, y + 34, "Gửi", primary=True, pad=16)
    c.text(22, y + 62, "Enter gửi · Shift+Enter xuống dòng · @duong/dan/file đính kèm file · Ctrl+Alt+I mở VibeLor",
           11, c.t["muted"])
    c.d.ellipse([12 * S, (y + 96) * S, 20 * S, (y + 104) * S], fill=dot)
    c.text(26, y + 92, status, 11.5, c.t["muted"])


# ---------------- Chat tối: đang làm việc ----------------
def chat_dark():
    w, h = 540, 758
    c = Canvas(w, h, DARK)
    y = header(c, w, "qwen3.8-flash · https://gateway-noi-bo/v1") + 6
    # thẻ người dùng (phải, accent)
    msg = "Thêm nút xuất Excel cho form báo cáo, build kiểm chứng giúp tôi"
    mw = 330
    card(c, w - 10 - mw, y, mw, 62, fill=ACCENT, outline=ACCENT_DARK, radius=12)
    c.text(w - 10 - mw + 12, y + 8, "BẠN", 10.5, blend(WHITE, ACCENT, 0.85), semi=True)
    c.wrap(w - 10 - mw + 12, y + 26, msg, mw - 24, 12.5, WHITE)
    y += 72
    # thẻ trợ lý
    card(c, 10, y, w - 20, 90)
    role(c, 22, y + 9, "VibeLor", ACCENT)
    c.wrap(22, y + 30, "Tôi đọc form báo cáo trước, thêm nút Xuất Excel dùng lại "
           "ReportExporter sẵn có, rồi build + chạy test để kiểm chứng.",
           w - 44, 12.5)
    y += 100
    # tool cards
    for title, detail in [("Đọc Forms/ReportForm.cs", None),
                          ("Sửa Forms/ReportForm.cs", "Chi tiết"),
                          ("Đã sửa Forms/ReportForm.cs", "Chi tiết"),
                          ("Build solution", None)]:
        hh = 62 if detail else 40
        card(c, 10, y, w - 20, hh, bar=ACCENT)
        c.text(24, y + 10, "⚙", 12.5, c.t["text"], glyph=True)
        c.text(44, y + 10, title, 12.5, semi=True)
        if detail:
            c.text(24, y + 36, "▸", 11, c.t["muted"], glyph=True)
            c.text(40, y + 35, detail, 11.5, c.t["muted"])
        y += hh + 8
    # thẻ tổng kết
    card(c, 10, y, w - 20, 90)
    role(c, 22, y + 9, "VibeLor", ACCENT)
    c.wrap(22, y + 30, "Xong. Nút Xuất Excel đã thêm vào form báo cáo, build thành công, "
           "test liên quan đều đạt. Bấm Undo nếu muốn hoàn tác file vừa sửa.",
           w - 44, 12.5)
    y += 108
    input_area(c, w, h - 118)
    c.save("chat-dark.png")


# ---------------- Chat sáng: thẻ chào + chip gợi ý ----------------
def chat_light():
    w, h = 540, 640
    c = Canvas(w, h, LIGHT)
    y = header(c, w, "Chưa cấu hình API — bấm Cài đặt", token=False) + 6
    card(c, 10, y, w - 20, 218)
    role(c, 22, y + 10, "VibeLor", ACCENT)
    c.text(22, y + 30, "Sẵn sàng vibe code A-Z trong Visual Studio 2022.", 13, semi=True)
    yy = c.wrap(22, y + 56,
                "Agent tự đọc/sửa/tạo file, build, test, sửa lỗi tới khi xong — duyệt diff theo Ask/AutoEdit/FullAuto.\n"
                "Chat để hỏi đáp, Plan để lập kế hoạch trước. Bôi đen code rồi chuột phải: Giải thích / Sửa lỗi / Refactor / Viết test.",
                w - 44, 12.5, c.t["muted"])
    chips = ["Giải thích solution này giúp tôi", "Build solution, tìm và sửa lỗi nếu có",
             "Viết test cho file đang mở", "Refactor file đang mở, giữ nguyên hành vi"]
    x, cy = 22, yy + 10
    for chip in chips:
        cw = c.tw(chip, 12) + 20
        if x + cw > w - 22:
            x, cy = 22, cy + 36
        c.rr(x, cy, cw, 28, 6, fill=blend(ACCENT, LIGHT["bg"], 0.15), outline=ACCENT)
        c.text(x + 10, cy + 6, chip, 12)
        x += cw + 6
    y += 230
    card(c, 10, y, w - 20, 52, bar=WARNING)
    c.wrap(24, y + 10, "Chưa có Base URL. Bấm Cài đặt để nhập API (gateway nội bộ, Qwen 3.8) trước khi chat.",
           w - 48, 12.5, c.t["muted"])
    input_area(c, w, h - 118, status="Sẵn sàng.")
    c.save("chat-light.png")


# ---------------- Settings tối ----------------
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
    w, h = 660, 740
    c = Canvas(w, h, DARK)
    logo(c, 16, 12)
    c.text(52, 10, "Cài đặt VibeLor", 15, semi=True)
    c.text(52, 32, "API OpenAI-compatible · gateway nội bộ · Qwen 3.8", 11.5, c.t["muted"])
    # thẻ API
    card(c, 14, 62, w - 28, 478)
    x, iw = 28, w - 56
    c.text(x, 74, "API", 13.5, semi=True)
    c.text(x, 94, "Chỉ gọi Base URL bạn nhập — gateway nội bộ, DashScope, OpenRouter, OpenAI…",
           11.5, c.t["muted"])
    y = field(c, x, 118, iw, "Base URL", "https://gateway-noi-bo/v1",
              "Ví dụ https://gateway-noi-bo/v1")
    y = field(c, x, y + 4, iw, "API key", "", password=True)
    c.rr(x, y + 2, 14, 14, 3, fill=c.t["bg"], outline=c.t["border"])
    c.text(x + 20, y, "Hiện key (mặc định ẩn; key lưu mã hóa DPAPI theo tài khoản Windows, không ghi log)",
           12.5)
    y = field(c, x, y + 26, iw, "Model", "qwen3.8-flash",
              "Ví dụ qwen3.8-flash — bấm Tải model để xem gateway có gì")
    c.text(x, y + 4, "Reasoning effort", 12, semi=True)
    combo(c, x, y + 24, "medium", 160)
    y += 58
    half = (iw - 14) / 2
    y1 = field(c, x, y, half, "Max output tokens mỗi lượt", "16384")
    field(c, x + half + 14, y, half, "Context window (token)", "250000")
    y2 = field(c, x, y1, half, "Temperature", "0.2")
    field(c, x + half + 14, y1, half, "Số bước agent tối đa", "40")
    c.rr(x, y2 + 4, 14, 14, 3, fill=ACCENT, outline=ACCENT)
    c.text(x + 3, y2 + 3, "✓", 11, WHITE, glyph=True)
    c.text(x + 20, y2 + 2, "Native tool-calling (tắt nếu gateway/model không hỗ trợ tools — tự dùng JSON fallback)",
           12.5)
    # thẻ Quyền agent (một phần, nội dung cuộn)
    card(c, 14, 552, w - 28, 130)
    c.text(x, 564, "Quyền agent", 13.5, semi=True)
    c.text(x, 584, "Mức tự chủ của agent khi sửa file và chạy lệnh.", 11.5, c.t["muted"])
    c.text(x, 608, "Chế độ duyệt", 12, semi=True)
    combo(c, x, 628, "Ask", 160)
    c.text(x, 660, "Ask = duyệt từng diff/lệnh · AutoEdit = tự sửa file, lệnh vẫn hỏi · FullAuto = tự làm hết (cân nhắc kỹ).",
           11.5, c.t["muted"])
    # thanh cuộn
    c.rr(w - 11, 70, 5, 596, 2, fill=blend(c.t["text"], c.t["bg"], 0.25))
    # footer
    labels = [("Kiểm tra kết nối", False), ("Tải model", False), ("Hủy", False), ("Lưu", True)]
    total = sum(c.tw(l, 12.5, semi=p) + 24 + 6 for l, p in labels) - 6
    bx = w - 14 - total
    for l, p in labels:
        bx += button(c, bx, h - 44, l, primary=p) + 6
    c.text(16, h - 38, "Kết nối OK. Gateway trả 3 model.", 12, c.t["muted"])
    c.save("settings-dark.png")


# ---------------- Approval diff tối ----------------
def approval_dark():
    w, h = 880, 580
    c = Canvas(w, h, DARK)
    c.text(16, 12, "Sửa Forms/ReportForm.cs", 14, semi=True)
    chip = "edit_file"
    cw = c.tw(chip, 11.5, mono=True) + 16
    c.rr(w - 16 - cw, 12, cw, 22, 9, fill=blend(ACCENT, DARK["bg"], 0.15), outline=ACCENT)
    c.text(w - 16 - cw + 8, 16, chip, 11.5, ACCENT, mono=True)
    c.text(16, 40, "Forms/ReportForm.cs", 12, c.t["muted"], mono=True)
    px = 16 + c.tw("Forms/ReportForm.cs", 12, mono=True) + 12
    px += c.text(px, 40, "+6", 12, SUCCESS, semi=True) + 8
    c.text(px, 40, "-2", 12, DANGER, semi=True)
    lines = [
        ("@@", "@@ -42,8 +42,12 @@ private void ReportForm_Load(object sender, EventArgs e)"),
        (" ", "     InitializeComponent();"),
        (" ", "     LoadReportData();"),
        ("-", "-    btnExport.Visible = false;"),
        ("+", "+    btnExport.Visible = true;"),
        ("+", "+    btnExport.Click += BtnExport_Click;"),
        (" ", " }"),
        (" ", ""),
        ("+", "+private void BtnExport_Click(object sender, EventArgs e)"),
        ("+", "+{"),
        ("+", "+    ReportExporter.ExportToExcel(gridReport, \"bao-cao.xlsx\");"),
        ("+", "+}"),
        (" ", ""),
        (" ", " private void LoadReportData()"),
        (" ", " {"),
        ("-", "-    gridReport.DataSource = _service.GetAll();"),
        ("+", "+    gridReport.DataSource = _service.GetAll().ToList();"),
        (" ", " }"),
        (" ", ""),
        ("@@", "@@ -88,6 +92,10 @@ private void gridReport_CellClick(object sender, DataGridViewCellEventArgs e)"),
        (" ", "     if (e.RowIndex < 0) return;"),
        (" ", "     ShowDetail(e.RowIndex);"),
        ("+", "+    btnExport.Enabled = gridReport.Rows.Count > 0;"),
        (" ", " }"),
    ]
    card(c, 14, 68, w - 28, h - 68 - 64)
    y = 78
    for idx, (kind, line) in enumerate(lines):
        c.text(24, y, str(idx + 1).rjust(4), 12,
               blend(c.t["text"], c.t["bg"], 0.4), mono=True)
        color = SUCCESS if kind == "+" else DANGER if kind == "-" else ACCENT if kind == "@@" else c.t["text"]
        if kind in "+-":
            bg = blend(SUCCESS if kind == "+" else DANGER, DARK["bg"], 0.18)
            c.d.rectangle([70 * S, (y - 1) * S, (w - 24) * S, (y + 16) * S], fill=bg)
        c.text(76, y, line, 12, color, mono=True)
        y += 17
    c.text(16, h - 40, "Enter = áp dụng · Esc = từ chối", 11.5, c.t["muted"])
    bx = w - 14
    for label, primary in [("Áp dụng", True), ("Từ chối", False)]:
        bw = c.tw(label, 12.5, semi=primary) + 24
        bx -= bw
        button(c, bx, h - 46, label, primary=primary)
        bx -= 6
    c.save("approval-diff-dark.png")


chat_dark()
chat_light()
settings_dark()
approval_dark()
