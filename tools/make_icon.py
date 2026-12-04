"""生成 MacroForge 应用图标 (app.ico)。"""
from PIL import Image, ImageDraw

S = 1024
img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
d = ImageDraw.Draw(img)

# 圆角底板
d.rounded_rectangle([0, 0, S - 1, S - 1], radius=232, fill=(17, 20, 28, 255),
                    outline=(44, 53, 72, 255), width=10)

# 内圈（柔和强调底色）
cx = cy = 512
R = 300
d.ellipse([cx - R, cy - R, cx + R, cy + R], fill=(26, 37, 60, 255))
d.ellipse([cx - R, cy - R, cx + R, cy + R], outline=(92, 140, 255, 255), width=22)

# 指针后的脉冲环
d.ellipse([cx - 176, cy - 176, cx + 176, cy + 176], outline=(110, 160, 255, 70), width=16)

# 鼠标指针（经典箭头）
arrow = [(0.18, 0.06), (0.18, 0.80), (0.38, 0.62), (0.50, 0.90),
         (0.62, 0.85), (0.50, 0.58), (0.74, 0.56)]
bx, by, bw, bh = 322, 300, 340, 470
pts = [(bx + x * bw, by + y * bh) for x, y in arrow]
d.polygon(pts, fill=(255, 255, 255, 255), outline=(236, 242, 255, 255))

# 右键提示点（强调色圆点，位于箭头右侧）
d.ellipse([cx + 150, cy + 40, cx + 214, cy + 104], fill=(92, 140, 255, 255))

img = img.resize((256, 256), Image.LANCZOS)
sizes = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256]
imgs = [img.resize((s, s), Image.LANCZOS) for s in sizes]
imgs[-1].save("app.ico", format="ICO", sizes=[(s, s) for s in sizes],
              append_images=imgs[:-1])
img.save("tools/preview.png")
print("ok")
