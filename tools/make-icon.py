"""生成 MemoryCleaner 新图标 app.ico（内存条主题，现代渐变风格）。

设计：
- 背景：深蓝→靛紫 对角渐变圆角方块（Win11 风格）
- 主体：白色内存条（RAM stick）竖置，带 3 个芯片块 + 金色触点
- 简洁、高对比，16px 仍可辨认

输出：app.ico（多尺寸 16/20/24/32/48/64/128/256，全部 32bit）
"""
from PIL import Image, ImageDraw
import os

SIZE = 512  # 设计基准

def lerp(a, b, t):
    return tuple(int(a[i] + (b[i] - a[i]) * t) for i in range(3))

def make_icon(size: int) -> Image.Image:
    img = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    s = size

    # ---- 圆角方形背景：对角渐变 ----
    # 渐变底色（在稍大画布上生成后裁剪成圆角）
    grad = Image.new("RGBA", (s, s))
    gd = ImageDraw.Draw(grad)
    top_left = (38, 70, 190)      # #2646BE
    bottom_right = (120, 45, 190) # #782DBE
    for y in range(s):
        t = y / s
        color = lerp(top_left, bottom_right, t)
        gd.line([(0, y), (s, y)], fill=color)

    # 圆角遮罩
    mask = Image.new("L", (s, s), 0)
    md = ImageDraw.Draw(mask)
    radius = int(s * 0.22)
    md.rounded_rectangle([0, 0, s - 1, s - 1], radius=radius, fill=255)
    img.paste(grad, (0, 0), mask)

    # ---- 高光：左上角轻微提亮 ----
    glow = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    gd2 = ImageDraw.Draw(glow)
    gd2.ellipse([-s*0.3, -s*0.4, s*0.7, s*0.5], fill=(255, 255, 255, 36))
    img.alpha_composite(glow)

    # ---- 内存条主体（白色圆角竖条） ----
    # 比例基于 512 基准
    def scale(v): return int(v * s / 512)

    bar_w = scale(150)
    bar_h = scale(300)
    bar_x = (s - bar_w) // 2
    bar_y = scale(95)
    bar_r = scale(22)

    bar = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    bd = ImageDraw.Draw(bar)
    bd.rounded_rectangle([bar_x, bar_y, bar_x + bar_w, bar_y + bar_h],
                         radius=bar_r, fill=(255, 255, 255, 245))
    img.alpha_composite(bar)

    # ---- 内存条左侧高光条（增强立体感） ----
    highlight = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    hd = ImageDraw.Draw(highlight)
    hd.rounded_rectangle([bar_x + scale(10), bar_y + scale(10),
                          bar_x + scale(26), bar_y + bar_h - scale(10)],
                         radius=scale(6), fill=(255, 255, 255, 90))
    img.alpha_composite(highlight)

    # ---- 芯片块（内存条上 3 个深色小矩形，带高光上沿） ----
    chip_w = scale(86)
    chip_h = scale(34)
    chip_x = bar_x + (bar_w - chip_w) // 2
    for i, y_off in enumerate([scale(38), scale(88), scale(138)]):
        cy = bar_y + y_off
        chip = Image.new("RGBA", (s, s), (0, 0, 0, 0))
        cd = ImageDraw.Draw(chip)
        cd.rounded_rectangle([chip_x, cy, chip_x + chip_w, cy + chip_h],
                             radius=scale(6), fill=(30, 35, 60, 235))
        # 芯片上沿高光
        cd.rounded_rectangle([chip_x + scale(4), cy + scale(3),
                              chip_x + chip_w - scale(4), cy + scale(9)],
                             radius=scale(2), fill=(255, 255, 255, 40))
        img.alpha_composite(chip)

    # ---- 金色触点（底部 6 个金条；小尺寸画不下则跳过细节） ----
    gold_top = (255, 200, 90)
    gold_bottom = (220, 150, 40)
    contact_h = scale(78)
    contact_y = bar_y + bar_h - contact_h + scale(6)
    n = 6
    gap = scale(8)
    cw = (bar_w - gap * (n + 1)) // n
    if cw >= 3 and contact_h >= 4:
        for i in range(n):
            cx = bar_x + gap + i * (cw + gap)
            contact = Image.new("RGBA", (s, s), (0, 0, 0, 0))
            ctd = ImageDraw.Draw(contact)
            grad_c = Image.new("RGBA", (cw, contact_h))
            gcd = ImageDraw.Draw(grad_c)
            for yy in range(contact_h):
                gcd.line([(0, yy), (cw, yy)], fill=lerp(gold_top, gold_bottom, yy / contact_h))
            ctd.rounded_rectangle([0, 0, cw - 1, contact_h - 1], radius=scale(3), fill=(255, 255, 255, 255))
            contact.paste(grad_c, (0, 0), Image.new("L", (cw, contact_h), 255))
            img.alpha_composite(contact, (cx, contact_y))

    # ---- 底部内阴影（增加立体感） ----
    shadow = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    sd = ImageDraw.Draw(shadow)
    sd.rounded_rectangle([0, 0, s - 1, s - 1], radius=radius, outline=(0, 0, 0, 60), width=scale(6))
    img.alpha_composite(shadow)

    return img


def main():
    out = os.path.join(os.path.dirname(__file__), "app.ico")
    # 预览大图（供人工检查）
    preview = make_icon(256)
    preview.save(os.path.join(os.path.dirname(__file__), "icon_preview_256.png"))

    sizes = [16, 20, 24, 32, 48, 64, 128, 256]

    # Pillow 的 ICO 多尺寸保存不可靠（只写入 1 个条目），手动构造 ICO 容器：
    # 每个尺寸渲染为 PNG 字节（Vista+ 支持 PNG 压缩条目），按 ICO 格式拼接。
    import io, struct
    blobs = []
    for sz in sizes:
        img = make_icon(sz)
        buf = io.BytesIO()
        img.save(buf, format="PNG")
        blobs.append(buf.getvalue())

    count = len(blobs)
    header = struct.pack("<HHH", 0, 1, count)
    entries = []
    offset = 6 + 16 * count
    for i, sz in enumerate(sizes):
        w = 0 if sz >= 256 else sz   # ICO 格式：256 用 0 表示
        h = 0 if sz >= 256 else sz
        entries.append(struct.pack(
            "<BBBBHHII", w, h, 0, 0, 1, 32, len(blobs[i]), offset))
        offset += len(blobs[i])

    with open(out, "wb") as f:
        f.write(header)
        for e in entries:
            f.write(e)
        for b in blobs:
            f.write(b)

    print(f"已生成 {out}")
    print(f"尺寸: {sizes}")
    print(f"大小: {os.path.getsize(out)} bytes")


if __name__ == "__main__":
    main()
