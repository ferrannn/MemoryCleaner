"""从设计稿 PNG 生成 MemoryCleaner 多尺寸 app.ico。

设计稿是 1024x1024 无 alpha 的图（近黑背景）。提供两种导出：
  A. 原样：保持不透明黑底（设计稿原始观感）
  B. 抠透明：从四边 flood-fill 抠掉近黑背景，得到透明底（贴合"透明背景"需求）

ICO 容器手工拼接（PNG 压缩条目，Vista+ 支持），每尺寸独立渲染。
"""
import io
import os
import struct
import sys
from PIL import Image

SIZES = [16, 20, 24, 32, 48, 64, 128, 256]


def crop_rounded(img: Image.Image, radius_ratio: float = 0.22, fit: float = 0.96) -> Image.Image:
    """把 1024 源图在内容四周留 fit 余量后，套圆角方形底板到画布中央（留透明边）。

    设计稿本身带底板；此处仅把宽高统一到各目标尺寸并粗切圆角，避免多出黑边。
    保持相对简单：直接 resize + 可选圆角遮罩。
    """
    return img


def prepare(png_path: str, mode: str) -> Image.Image:
    """按 mode 把源 PNG 处理到最终 RGBA：
      A 原样 / B flood 抠近黑 / D 裁边+清右下角 / E = B + 只保留最大连通分量（清除孤立水印岛）。
    """
    src = Image.open(png_path).convert("RGBA")
    if mode == "A":
        return src
    if mode == "B":
        return remove_near_black_border(src, threshold=32)
    if mode == "D":
        left, top, right, bottom = content_bbox(src, 25)
        pad = 2
        src = src.crop((max(0, left - pad), max(0, top - pad),
                        min(src.width, right + pad + 1), min(src.height, bottom + pad + 1)))
        src = remove_near_black_border(src, threshold=40)
        return clear_bottom_right_corner(src, size=180)
    # E：先抠黑（B 样式透明底），再保留最大连通分量——孤立于主体之外的
    # 残留物（白色水印/logo 岛）会被一并清除，只留一个图标。
    src = remove_near_black_border(src, threshold=32)
    return keep_largest_component(src)


def content_bbox(img: Image.Image, thr: int):
    px, w, h = img.load(), img.width, img.height
    minx, miny, maxx, maxy = w, h, -1, -1
    for y in range(h):
        for x in range(w):
            r, g, b, a = px[x, y]
            if a > 0 and max(r, g, b) > thr:
                if x < minx: minx = x
                if x > maxx: maxx = x
                if y < miny: miny = y
                if y > maxy: maxy = y
    if maxx < 0:
        return (0, 0, w - 1, h - 1)
    return (minx, miny, maxx, maxy)


def clear_bottom_right_corner(img: Image.Image, size: int = 180) -> Image.Image:
    """把右下角 size×size 区域置透明（去除叠在角落的即梦水印）。"""
    w, h = img.size
    out = img.copy()
    px = out.load()
    for y in range(max(0, h - size), h):
        for x in range(max(0, w - size), w):
            px[x, y] = (0, 0, 0, 0)
    return out


def keep_largest_component(img: Image.Image) -> Image.Image:
    """保留 alpha>0 的最大 8-连通分量，其余全部置透明。

    抠掉近黑背景后，主体之外的残留（白色水印/logo 小岛，周围已是透明）会成为
    独立的小连通分量；本函数只留下最大的那一个（=图标本体），水印岛随之消失。
    """
    from collections import deque
    w, h = img.size
    px = img.load()
    alpha = [[1 if px[x, y][3] > 0 else 0 for x in range(w)] for y in range(h)]
    visited = [[False] * w for _ in range(h)]
    best = []
    for y in range(h):
        for x in range(w):
            if alpha[y][x] and not visited[y][x]:
                comp = []
                q = deque([(x, y)]); visited[y][x] = True
                while q:
                    cx, cy = q.popleft(); comp.append((cx, cy))
                    for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1),
                                   (1, 1), (1, -1), (-1, 1), (-1, -1)):
                        nx, ny = cx + dx, cy + dy
                        if 0 <= nx < w and 0 <= ny < h and alpha[ny][nx] and not visited[ny][nx]:
                            visited[ny][nx] = True; q.append((nx, ny))
                if len(comp) > len(best):
                    best = comp
    if not best:
        return img
    out = img.copy()
    opx = out.load()
    keep = set(best)  # 内存可接受（≤1M 元组；可优化为二维布尔，先求正确）
    for y in range(h):
        for x in range(w):
            if (x, y) not in keep:
                opx[x, y] = (0, 0, 0, 0)
    return out


def make_ico(png_path: str, mode: str) -> bytes:
    src = prepare(png_path, mode)

    blobs = []
    for sz in SIZES:
        img = src.resize((sz, sz), Image.LANCZOS)
        buf = io.BytesIO()
        img.save(buf, format="PNG")
        blobs.append(buf.getvalue())

    count = len(blobs)
    header = struct.pack("<HHH", 0, 1, count)
    entries = []
    offset = 6 + 16 * count
    for i, sz in enumerate(SIZES):
        w = 0 if sz >= 256 else sz
        entries.append(struct.pack("<BBBBHHII", w, h := w, 0, 0, 1, 32, len(blobs[i]), offset))
        offset += len(blobs[i])
    return header + b"".join(entries) + b"".join(blobs)


def make_preview(png_path: str, mode: str) -> Image.Image:
    """平铺 16/32/48/256 四档，方便肉眼检查各尺寸清晰度。"""
    src = prepare(png_path, mode)

    cells = [(16, 24), (32, 24), (48, 24), (256, 32)]
    total_w = 16 + sum(cw + pad for cw, pad in cells)
    total_h = 64
    canvas = Image.new("RGBA", (total_w, total_h), (240, 240, 246, 255))
    x = 16
    for cw, pad in cells:
        t = src.resize((cw, cw), Image.LANCZOS)
        canvas.paste(t, (x, 8), t)
        x += cw + pad
    return canvas


def remove_near_black_border(img: Image.Image, threshold: int = 32) -> Image.Image:
    """从四条边缘 flood-fill：与边缘连通且 max(R,G,B)<threshold 的像素变透明。

    只抠边缘连通的近黑背景，不影响主体内部细节。
    使用显式栈 BFS（避免递归深度问题）。
    """
    w, h = img.size
    px = img.load()
    from collections import deque

    transparent = bytearray(w * h)
    q = deque()
    # 边缘点入队
    for x in range(w):
        for y in (0, h - 1):
            if is_near_black(px[x, y], threshold):
                q.append((x, y))
    for y in range(h):
        for x in (0, w - 1):
            if is_near_black(px[x, y], threshold):
                q.append((x, y))
    seen = set()
    while q:
        x, y = q.popleft()
        if (x, y) in seen or not (0 <= x < w and 0 <= y < h):
            continue
        seen.add((x, y))
        if not is_near_black(px[x, y], threshold):
            continue
        transparent[y * w + x] = 1
        for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            nx, ny = x + dx, y + dy
            if 0 <= nx < w and 0 <= ny < h and (nx, ny) not in seen:
                q.append((nx, ny))

    out = img.copy()
    opx = out.load()
    for yy in range(h):
        row = yy * w
        for xx in range(w):
            if transparent[row + xx]:
                opx[xx, yy] = (0, 0, 0, 0)
    return out


def is_near_black(pixel, threshold):
    r, g, b = pixel[:3]
    return r < threshold and g < threshold and b < threshold


def main():
    png = sys.argv[1]
    outdir = os.path.dirname(os.path.abspath(__file__))
    for mode in ("A", "B", "D", "E"):
        ico = make_ico(png, mode)
        out = os.path.join(outdir, f"app-{mode}.ico")
        with open(out, "wb") as f:
            f.write(ico)
        print(f"{mode}: {out}  {len(ico)} bytes")
        prev = make_preview(png, mode)
        pout = os.path.join(outdir, f"icon_preview_{mode}.png")
        prev.save(pout)
        print(f"{mode} preview: {pout}  {prev.size}")


if __name__ == "__main__":
    main()
