using System;
using UnityEngine;

// FR-13 / FR-14 / FR-15: grafika panelu personálu kreslená v kóde (netreba importovať obrázky).
// Štýl je rovnaký ako okno vylepšenia (UpgradePopup): tmavé drevo so zlatým okrajom.
public static class StaffUiSprites
{
    public static readonly Color Wood = new Color(0.16f, 0.1f, 0.06f, 0.98f);
    public static readonly Color WoodTop = new Color(0.28f, 0.18f, 0.1f, 0.98f);
    public static readonly Color Gold = new Color(0.93f, 0.72f, 0.28f, 1f);
    public static readonly Color GoldLight = new Color(1f, 0.9f, 0.55f, 1f);
    public static readonly Color TitleColor = new Color(0.98f, 0.86f, 0.45f, 1f);
    public static readonly Color ValueColor = new Color(1f, 0.97f, 0.88f, 1f);
    public static readonly Color SubColor = new Color(0.91f, 0.84f, 0.69f, 1f);
    public static readonly Color OutlineColor = new Color(0.16f, 0.08f, 0.03f, 0.95f);
    public static readonly Color FreeColor = new Color(0.45f, 0.95f, 0.5f, 1f);
    public static readonly Color BusyColor = new Color(0.75f, 0.72f, 0.66f, 1f);

    static Sprite panel, row, green, gray, woodButton, starFull, starEmpty, person, badge, chip;

    public static Sprite Panel => Get(ref panel, () => RoundRect(200, 200, 46f, 7f, Wood, WoodTop, Gold, GoldLight));
    public static Sprite Row => Get(ref row, () => RoundRect(120, 64, 18f, 2.5f,
        new Color(0f, 0f, 0f, 0.28f), new Color(0f, 0f, 0f, 0.22f),
        new Color(0.93f, 0.72f, 0.28f, 0.35f), new Color(0.93f, 0.72f, 0.28f, 0.45f)));
    public static Sprite Green => Get(ref green, () => RoundRect(120, 80, 20f, 4f,
        new Color(0f, 0.72f, 0.14f, 1f), new Color(0.24f, 1f, 0.39f, 1f),
        new Color(0.04f, 0.48f, 0.11f, 1f), new Color(0.04f, 0.48f, 0.11f, 1f)));
    public static Sprite Gray => Get(ref gray, () => RoundRect(120, 80, 20f, 4f,
        new Color(0.36f, 0.36f, 0.36f, 1f), new Color(0.55f, 0.55f, 0.55f, 1f),
        new Color(0.26f, 0.26f, 0.26f, 1f), new Color(0.26f, 0.26f, 0.26f, 1f)));
    public static Sprite WoodButton => Get(ref woodButton, () => RoundRect(120, 80, 20f, 4f, Wood, WoodTop, Gold, GoldLight));
    public static Sprite StarFull => Get(ref starFull, () => Star(GoldLight, Gold));
    public static Sprite StarEmpty => Get(ref starEmpty, () => Star(new Color(0.35f, 0.27f, 0.18f, 1f), new Color(0.22f, 0.15f, 0.09f, 1f)));
    public static Sprite Person => Get(ref person, () => PersonIcon());
    public static Sprite Badge => Get(ref badge, () => Circle(new Color(0.85f, 0.2f, 0.16f, 1f), Color.white));
    // krémový krúžok s tmavohnedým okrajom (ako ikonky budov H / R / B / P)
    public static readonly Color ChipLetter = new Color(0.29f, 0.12f, 0.04f, 1f);
    public static Sprite Chip => Get(ref chip, () => Circle(new Color(1f, 0.98f, 0.95f, 1f), ChipLetter));

    // Projekt má vypnutý Domain Reload: textúry sa po Play móde zničia, preto Unity "== null" (nie "??").
    static Sprite Get(ref Sprite cache, Func<Sprite> create)
    {
        if (cache == null) cache = create();
        return cache;
    }

    // ---------------- tvary ----------------

    static Sprite RoundRect(int width, int height, float radius, float rim,
                            Color fillBottom, Color fillTop, Color rimDark, Color rimLight)
    {
        var tex = NewTexture(width, height);
        var pixels = new Color[width * height];
        var half = new Vector2(width * 0.5f, height * 0.5f);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                var p = new Vector2(x + 0.5f - half.x, y + 0.5f - half.y);
                float dist = SdRoundBox(p, half, radius);
                float coverage = Mathf.Clamp01(0.9f - dist);
                if (coverage <= 0f) continue;
                var fill = Color.Lerp(fillBottom, fillTop, Mathf.Clamp01((p.y + half.y) / height));
                var rimColor = p.y > 0f ? rimLight : rimDark;
                float rimT = Mathf.Clamp01(dist + rim + 0.5f);
                var color = Color.Lerp(fill, rimColor, rimT);
                color.a *= coverage;
                pixels[y * width + x] = color;
            }
        }
        float border = radius + 2f;
        return Finish(tex, pixels, width, height, new Vector4(border, border, border, border));
    }

    // Päťcípa hviezda (font nemusí mať znak ★, preto ju kreslíme).
    static Sprite Star(Color fill, Color edge)
    {
        const int size = 64;
        var outer = new Vector2[5];
        var inner = new Vector2[5];
        for (int i = 0; i < 5; i++)
        {
            float a = Mathf.PI / 2f + i * 2f * Mathf.PI / 5f;
            float b = a + Mathf.PI / 5f;
            outer[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 0.48f;
            inner[i] = new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * 0.2f;
        }
        var poly = new Vector2[10];
        for (int i = 0; i < 5; i++) { poly[i * 2] = outer[i]; poly[i * 2 + 1] = inner[i]; }

        return Draw(size, (u, v) =>
        {
            var p = new Vector2(u - 0.5f, v - 0.47f);
            if (!InPolygon(p, poly)) return Color.clear;
            // tmavší okraj: zmenšená hviezda = výplň
            var small = new Vector2(p.x / 0.82f, p.y / 0.82f);
            return InPolygon(small, poly) ? fill : edge;
        });
    }

    // Ikonka "zamestnanec": hlava + ramená v zlatom krúžku.
    static Sprite PersonIcon()
    {
        return Draw(96, (u, v) =>
        {
            var p = new Vector2(u - 0.5f, v - 0.5f);
            float d = p.magnitude;
            if (d > 0.48f) return Color.clear;
            if (d > 0.42f) return Gold;
            bool head = (p - new Vector2(0f, 0.11f)).magnitude < 0.13f;
            var q = p - new Vector2(0f, -0.2f);
            bool body = q.y < 0.12f && (q.x * q.x) / (0.25f * 0.25f) + (q.y * q.y) / (0.17f * 0.17f) < 1f && p.y > -0.4f;
            if (head || body) return GoldLight;
            return Color.Lerp(Wood, WoodTop, v);
        });
    }

    static Sprite Circle(Color fill, Color edge)
    {
        return Draw(48, (u, v) =>
        {
            float d = new Vector2(u - 0.5f, v - 0.5f).magnitude;
            if (d > 0.48f) return Color.clear;
            return d > 0.40f ? edge : fill;
        });
    }

    // ---------------- pomocné ----------------

    static Sprite Draw(int size, Func<float, float, Color> fn)
    {
        var tex = NewTexture(size, size);
        var pixels = new Color[size * size];
        const int ss = 3;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Color sum = Color.clear;
                for (int sy = 0; sy < ss; sy++)
                {
                    for (int sx = 0; sx < ss; sx++)
                    {
                        var c = fn((x + (sx + 0.5f) / ss) / size, (y + (sy + 0.5f) / ss) / size);
                        sum.r += c.r * c.a; sum.g += c.g * c.a; sum.b += c.b * c.a; sum.a += c.a;
                    }
                }
                float n = ss * ss;
                pixels[y * size + x] = sum.a > 0f
                    ? new Color(sum.r / sum.a, sum.g / sum.a, sum.b / sum.a, sum.a / n)
                    : Color.clear;
            }
        }
        return Finish(tex, pixels, size, size, Vector4.zero);
    }

    static bool InPolygon(Vector2 p, Vector2[] poly)
    {
        bool inside = false;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
        {
            if (((poly[i].y > p.y) != (poly[j].y > p.y)) &&
                (p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x))
                inside = !inside;
        }
        return inside;
    }

    static Texture2D NewTexture(int width, int height)
    {
        var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        return tex;
    }

    static Sprite Finish(Texture2D tex, Color[] pixels, int width, int height, Vector4 border)
    {
        tex.SetPixels(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0f, 0f, width, height), new Vector2(0.5f, 0.5f), 100f, 0,
                             SpriteMeshType.FullRect, border);
    }

    static float SdRoundBox(Vector2 point, Vector2 half, float radius)
    {
        var q = new Vector2(Mathf.Abs(point.x), Mathf.Abs(point.y)) - half + new Vector2(radius, radius);
        return Mathf.Min(Mathf.Max(q.x, q.y), 0f) +
               new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude - radius;
    }
}
