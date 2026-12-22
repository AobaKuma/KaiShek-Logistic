using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// Rank insignia (軍銜章) description. Either a texture (<see cref="texPath"/>) or a composition of
    /// elements drawn procedurally, top to bottom: stars, plum blossoms, chevrons, rockers, bars.
    /// </summary>
    public class ROCA_Insignia
    {
        public string texPath;

        public int stars;
        public int blossoms;
        public int chevrons;
        /// <summary>Thin stripes under the chevrons (士官長).</summary>
        public int rockers;
        /// <summary>Horizontal bars (兵的槓 / 軍官肩章的槓).</summary>
        public int bars;

        public Color color = new Color(0.86f, 0.72f, 0.32f);
        public Color boardColor = new Color(0.22f, 0.26f, 0.16f);

        [Unsaved]
        private Texture2D texInt;
        [Unsaved]
        private bool texResolved;

        public Texture2D Tex
        {
            get
            {
                if (!texResolved)
                {
                    texResolved = true;
                    if (!texPath.NullOrEmpty())
                    {
                        texInt = ContentFinder<Texture2D>.Get(texPath, reportFailure: false);
                    }
                }
                return texInt;
            }
        }
    }

    /// <summary>Generates white shape textures at startup and draws insignia from them.</summary>
    [StaticConstructorOnStartup]
    public static class ROCAInsignia
    {
        public static readonly Texture2D Star;
        public static readonly Texture2D Blossom;
        public static readonly Texture2D Chevron;

        private const float BarHeightFrac = 0.09f;
        private const float RowGapFrac = 0.05f;

        static ROCAInsignia()
        {
            Star = Generate(64, 64, StarShape);
            Blossom = Generate(64, 64, BlossomShape);
            Chevron = Generate(128, 64, ChevronShape);
        }

        // ------------------------------------------------------------------ texture generation

        private delegate bool Shape(float x, float y);

        /// <summary>White-on-transparent mask, 4x4 supersampled. Shape coords: x in [-1,1], y in [-h/w, h/w], y up.</summary>
        private static Texture2D Generate(int w, int h, Shape shape)
        {
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            Color[] px = new Color[w * h];
            const int ss = 4;
            float aspect = (float)h / w;
            for (int py = 0; py < h; py++)
            {
                for (int pxi = 0; pxi < w; pxi++)
                {
                    int hit = 0;
                    for (int sy = 0; sy < ss; sy++)
                    {
                        for (int sx = 0; sx < ss; sx++)
                        {
                            float u = (pxi + (sx + 0.5f) / ss) / w;
                            float v = (py + (sy + 0.5f) / ss) / h;
                            if (shape(u * 2f - 1f, (v * 2f - 1f) * aspect))
                            {
                                hit++;
                            }
                        }
                    }
                    px[py * w + pxi] = new Color(1f, 1f, 1f, hit / (float)(ss * ss));
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, true);
            return tex;
        }

        private static readonly Vector2[] StarPoly = BuildStar();

        private static Vector2[] BuildStar()
        {
            Vector2[] pts = new Vector2[10];
            for (int i = 0; i < 10; i++)
            {
                float r = i % 2 == 0 ? 0.95f : 0.38f;
                float a = Mathf.PI / 2f + i * Mathf.PI / 5f;
                pts[i] = new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r - 0.05f);
            }
            return pts;
        }

        private static bool StarShape(float x, float y)
        {
            bool inside = false;
            for (int i = 0, j = StarPoly.Length - 1; i < StarPoly.Length; j = i++)
            {
                Vector2 a = StarPoly[i];
                Vector2 b = StarPoly[j];
                if ((a.y > y) != (b.y > y) && x < (b.x - a.x) * (y - a.y) / (b.y - a.y) + a.x)
                {
                    inside = !inside;
                }
            }
            return inside;
        }

        /// <summary>Plum blossom (梅花): five round petals around a center with a hollow stamen ring.</summary>
        private static bool BlossomShape(float x, float y)
        {
            float d0 = x * x + y * y;
            // hollow ring in the middle so the flower reads as a flower
            if (d0 < 0.13f * 0.13f)
            {
                return true;
            }
            if (d0 < 0.22f * 0.22f)
            {
                return false;
            }
            if (d0 < 0.42f * 0.42f)
            {
                return true;
            }
            for (int k = 0; k < 5; k++)
            {
                float a = Mathf.PI / 2f + k * 2f * Mathf.PI / 5f;
                float cx = Mathf.Cos(a) * 0.55f;
                float cy = Mathf.Sin(a) * 0.55f;
                float dx = x - cx;
                float dy = y - cy;
                if (dx * dx + dy * dy < 0.4f * 0.4f)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Upward chevron (V). Coords: x in [-1,1], y in [-0.5,0.5].</summary>
        private static bool ChevronShape(float x, float y)
        {
            const float thick = 0.11f;
            Vector2 p = new Vector2(x, y);
            Vector2 apex = new Vector2(0f, 0.32f);
            return SegDist(p, new Vector2(-0.9f, -0.32f), apex) < thick
                   || SegDist(p, apex, new Vector2(0.9f, -0.32f)) < thick;
        }

        private static float SegDist(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }

        // ------------------------------------------------------------------ drawing

        private enum RowKind
        {
            Stars,
            Blossoms,
            Chevron,
            Bar,
        }

        /// <summary>Draws the insignia patch for a rank into rect (any size; ~3:2 looks best).</summary>
        public static void Draw(Rect rect, ROCA_RankDef rank)
        {
            ROCA_Insignia ins = rank?.insignia;
            if (ins == null)
            {
                return;
            }
            if (ins.Tex != null)
            {
                GUI.DrawTexture(rect, ins.Tex, ScaleMode.ScaleToFit);
                return;
            }

            Widgets.DrawBoxSolid(rect, ins.boardColor);
            Color old = GUI.color;
            GUI.color = new Color(ins.color.r, ins.color.g, ins.color.b, 0.55f);
            Widgets.DrawBox(rect, 2);
            GUI.color = old;

            Rect inner = rect.ContractedBy(rect.height * 0.12f);

            List<RowKind> rows = new List<RowKind>();
            if (ins.stars > 0)
            {
                rows.Add(RowKind.Stars);
            }
            if (ins.blossoms > 0)
            {
                rows.Add(RowKind.Blossoms);
            }
            for (int i = 0; i < ins.chevrons; i++)
            {
                rows.Add(RowKind.Chevron);
            }
            for (int i = 0; i < ins.rockers + ins.bars; i++)
            {
                rows.Add(RowKind.Bar);
            }
            if (rows.Count == 0)
            {
                return;
            }

            // relative heights: icon rows = 1, chevron rows = 0.5, bars = BarHeightFrac*... normalised below
            float unit = inner.height;
            float Height(RowKind k) => k switch
            {
                RowKind.Stars => 1f,
                RowKind.Blossoms => 1f,
                RowKind.Chevron => 0.42f,
                _ => BarHeightFrac * 2.2f,
            };
            float total = 0f;
            foreach (RowKind k in rows)
            {
                total += Height(k);
            }
            total += RowGapFrac * 2f * (rows.Count - 1);
            float scale = unit / Mathf.Max(total, 1f);
            // icon rows shouldn't be wider than the patch allows
            int maxIcons = Mathf.Max(ins.stars, ins.blossoms);
            if (maxIcons > 0)
            {
                scale = Mathf.Min(scale, inner.width / (maxIcons * 1.1f));
            }
            float usedH = total * scale;
            float y = inner.y + (inner.height - usedH) / 2f;

            GUI.color = ins.color;
            foreach (RowKind k in rows)
            {
                float h = Height(k) * scale;
                switch (k)
                {
                    case RowKind.Stars:
                        DrawIconRow(inner, y, h, ins.stars, Star);
                        break;
                    case RowKind.Blossoms:
                        DrawIconRow(inner, y, h, ins.blossoms, Blossom);
                        break;
                    case RowKind.Chevron:
                        {
                            float w = Mathf.Min(inner.width * 0.8f, h * 2f);
                            GUI.DrawTexture(new Rect(inner.center.x - w / 2f, y, w, h), Chevron);
                            break;
                        }
                    default:
                        {
                            float w = inner.width * 0.8f;
                            GUI.DrawTexture(new Rect(inner.center.x - w / 2f, y, w, h), BaseContent.WhiteTex);
                            break;
                        }
                }
                y += h + RowGapFrac * 2f * scale;
            }
            GUI.color = old;
        }

        private static void DrawIconRow(Rect inner, float y, float size, int count, Texture2D tex)
        {
            float gap = size * 0.1f;
            float w = count * size + (count - 1) * gap;
            float x = inner.center.x - w / 2f;
            for (int i = 0; i < count; i++)
            {
                GUI.DrawTexture(new Rect(x + i * (size + gap), y, size, size), tex);
            }
        }
    }
}
