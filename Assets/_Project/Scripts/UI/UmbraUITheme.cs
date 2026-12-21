using UnityEngine;
using UnityEngine.UIElements;

namespace UmbraReach.Plague
{
    /// <summary>
    /// Procedural TRAPPIST-1e sci-fi UI theme generator (zero external image assets).
    /// Synthesizes and caches crisp 9-sliced chamfered glass panel frames, beveled buttons,
    /// glossy progress bar fills, menu scrim gradient, sun/eclipse icons, and diamond pips at runtime.
    /// </summary>
    public static class UmbraUITheme
    {
        // ---- Official TRAPPIST-1e Sci-Fi Palette ------------------------------------------------
        public static readonly Color GlassDeep   = new Color(0.027f, 0.075f, 0.110f, 0.91f); // #07131CE8
        public static readonly Color GlassStrong = new Color(0.020f, 0.055f, 0.084f, 0.95f); // #050E15F2
        public static readonly Color Cyan        = new Color(0.180f, 0.878f, 0.941f, 1.00f); // #2EE0F0
        public static readonly Color Violet      = new Color(0.714f, 0.361f, 1.000f, 1.00f); // #B65CFF
        public static readonly Color Amber       = new Color(1.000f, 0.702f, 0.278f, 1.00f); // #FFB347
        public static readonly Color Crimson     = new Color(1.000f, 0.302f, 0.376f, 1.00f); // #FF4D60
        public static readonly Color Mint        = new Color(0.247f, 0.878f, 0.588f, 1.00f); // #3FE096
        public static readonly Color TextPrimary = new Color(0.925f, 0.953f, 0.969f, 1.00f);
        public static readonly Color TextMuted   = new Color(0.640f, 0.755f, 0.810f, 1.00f);

        private static Texture2D _panelTex;
        private static Texture2D _btnTex;
        private static Texture2D _barFillTex;
        private static Texture2D _scrimLeftTex;
        private static Texture2D _sunIconTex;
        private static Texture2D _eclipseIconTex;
        private static Texture2D _diamondIconTex;

        public static Texture2D PanelTex       { get { EnsureGenerated(); return _panelTex; } }
        public static Texture2D ButtonTex      { get { EnsureGenerated(); return _btnTex; } }
        public static Texture2D BarFillTex     { get { EnsureGenerated(); return _barFillTex; } }
        public static Texture2D ScrimLeftTex   { get { EnsureGenerated(); return _scrimLeftTex; } }
        public static Texture2D SunIconTex     { get { EnsureGenerated(); return _sunIconTex; } }
        public static Texture2D EclipseIconTex { get { EnsureGenerated(); return _eclipseIconTex; } }
        public static Texture2D DiamondIconTex { get { EnsureGenerated(); return _diamondIconTex; } }

        private static void EnsureGenerated()
        {
            if (_panelTex != null) return;
            _panelTex       = BuildChamferedFrame(64, chamfer: 8, borderPx: 2, bracketLen: 11, fillAlpha: 0.92f, sheen: 0.14f);
            _btnTex         = BuildChamferedFrame(48, chamfer: 6, borderPx: 1, bracketLen: 7,  fillAlpha: 0.88f, sheen: 0.18f);
            _barFillTex     = BuildBarGloss(32, 16);
            _scrimLeftTex   = BuildLeftScrim(128);
            _sunIconTex     = BuildSunIcon(32);
            _eclipseIconTex = BuildEclipseIcon(32);
            _diamondIconTex = BuildDiamondIcon(24);
        }

        /// <summary>Applies the 9-sliced chamfered deep-slate glass panel look with corner brackets.</summary>
        public static void ApplyGlassPanel(VisualElement e, Color accentBorder, bool strong = false)
        {
            if (e == null) return;
            e.style.backgroundColor = strong ? GlassStrong : GlassDeep;
            e.style.backgroundImage = new StyleBackground(PanelTex);
            e.style.unitySliceLeft = 14;
            e.style.unitySliceRight = 14;
            e.style.unitySliceTop = 14;
            e.style.unitySliceBottom = 14;
            e.style.unityBackgroundImageTintColor = new Color(
                Mathf.Lerp(0.18f, accentBorder.r, 0.65f),
                Mathf.Lerp(0.28f, accentBorder.g, 0.65f),
                Mathf.Lerp(0.36f, accentBorder.b, 0.65f),
                0.96f);
            PlagueUIKit.Border(e, new Color(accentBorder.r, accentBorder.g, accentBorder.b, 0.42f), 1f, 4f);
        }

        /// <summary>Applies chamfered beveled texture + slice to a button.</summary>
        public static void ApplyChamferButton(Button b, bool primary)
        {
            if (b == null) return;
            b.style.backgroundImage = new StyleBackground(ButtonTex);
            b.style.unitySliceLeft = 10;
            b.style.unitySliceRight = 10;
            b.style.unitySliceTop = 10;
            b.style.unitySliceBottom = 10;
            b.style.unityBackgroundImageTintColor = primary
                ? new Color(Cyan.r, Cyan.g, Cyan.b, 0.38f)
                : new Color(Cyan.r, Cyan.g, Cyan.b, 0.22f);
        }

        // ============================================================================================
        // Procedural Texture Generators (crisp pixel-accurate RGBA32, Clamp, Bilinear)
        // ============================================================================================

        private static Texture2D BuildChamferedFrame(int size, int chamfer, int borderPx, int bracketLen, float fillAlpha, float sheen)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = $"Umbra_Chamfer_{size}",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            Color baseFill = new Color(0.08f, 0.16f, 0.23f, fillAlpha);
            for (int y = 0; y < size; y++)
            {
                float ny = (float)y / (size - 1); // 0 = bottom, 1 = top
                for (int x = 0; x < size; x++)
                {
                    int dx = Mathf.Min(x, size - 1 - x);
                    int dy = Mathf.Min(y, size - 1 - y);
                    int diag = dx + dy;

                    if (diag < chamfer)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }

                    bool onChamferEdge = diag < chamfer + borderPx;
                    bool onRectEdge = dx < borderPx || dy < borderPx;
                    bool inCornerBracket =
                        ((dx < 3 && dy >= chamfer && dy < chamfer + bracketLen) ||
                         (dy < 3 && dx >= chamfer && dx < chamfer + bracketLen) ||
                         onChamferEdge);

                    if (inCornerBracket)
                    {
                        tex.SetPixel(x, y, new Color(0.85f, 0.96f, 1f, 0.92f));
                    }
                    else if (onRectEdge)
                    {
                        float edgeAlpha = y >= size - 3 ? 0.72f : 0.48f;
                        tex.SetPixel(x, y, new Color(0.65f, 0.88f, 0.96f, edgeAlpha));
                    }
                    else
                    {
                        // Subtle top-edge glass sheen highlight
                        float topGlow = Mathf.Pow(Mathf.Clamp01((ny - 0.55f) / 0.45f), 2.2f) * sheen;
                        float innerRim = (dx == borderPx || dy == borderPx) ? 0.05f : 0f;
                        tex.SetPixel(x, y, new Color(
                            Mathf.Clamp01(baseFill.r + topGlow + innerRim),
                            Mathf.Clamp01(baseFill.g + topGlow + innerRim),
                            Mathf.Clamp01(baseFill.b + topGlow * 1.1f + innerRim),
                            baseFill.a));
                    }
                }
            }
            tex.Apply(false, false);
            return tex;
        }

        private static Texture2D BuildBarGloss(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = "Umbra_BarGloss",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            for (int y = 0; y < h; y++)
            {
                float ny = (float)y / (h - 1);
                float shade = ny > 0.55f ? Mathf.Lerp(1.0f, 1.18f, (ny - 0.55f) / 0.45f)
                                         : Mathf.Lerp(0.76f, 1.0f, ny / 0.55f);
                for (int x = 0; x < w; x++)
                    tex.SetPixel(x, y, new Color(shade, shade, shade, 1f));
            }
            tex.Apply(false, false);
            return tex;
        }

        private static Texture2D BuildLeftScrim(int w)
        {
            var tex = new Texture2D(w, 2, TextureFormat.RGBA32, false)
            {
                name = "Umbra_LeftScrim",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            for (int x = 0; x < w; x++)
            {
                float u = (float)x / (w - 1);
                // Smooth cinematic gradient: deep navy on left -> completely clear by right edge
                float a = Mathf.Pow(1f - Mathf.SmoothStep(0f, 1f, u), 1.35f) * 0.88f;
                Color c = new Color(0.016f, 0.043f, 0.072f, a);
                tex.SetPixel(x, 0, c);
                tex.SetPixel(x, 1, c);
            }
            tex.Apply(false, false);
            return tex;
        }

        private static Texture2D BuildSunIcon(int n)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false)
            {
                name = "Umbra_SunIcon",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            float mid = (n - 1) * 0.5f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x - mid) / mid, dy = (y - mid) / mid;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float ang = Mathf.Atan2(dy, dx);
                    float core = Mathf.SmoothStep(0.46f, 0.36f, r);
                    float rayMask = Mathf.SmoothStep(0.96f, 0.78f, r) * Mathf.SmoothStep(0.54f, 0.62f, r);
                    float rays = Mathf.Pow(0.5f + 0.5f * Mathf.Cos(ang * 8f), 6f) * rayMask;
                    float a = Mathf.Clamp01(core + rays * 0.9f);
                    tex.SetPixel(x, y, new Color(1f, 0.93f, 0.68f, a));
                }
            tex.Apply(false, false);
            return tex;
        }

        private static Texture2D BuildEclipseIcon(int n)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false)
            {
                name = "Umbra_EclipseIcon",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            float mid = (n - 1) * 0.5f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x - mid) / mid, dy = (y - mid) / mid;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float corona = Mathf.Exp(-Mathf.Pow((r - 0.64f) / 0.14f, 2f));
                    float rim = Mathf.Exp(-Mathf.Pow((r - 0.56f) / 0.06f, 2f));
                    float disc = Mathf.SmoothStep(0.54f, 0.46f, r);
                    if (disc > 0.65f)
                        tex.SetPixel(x, y, new Color(0.05f, 0.08f, 0.15f, 0.96f));
                    else
                        tex.SetPixel(x, y, new Color(1f, Mathf.Lerp(0.58f, 0.85f, rim), 0.25f, Mathf.Clamp01(corona * 0.85f + rim)));
                }
            tex.Apply(false, false);
            return tex;
        }

        private static Texture2D BuildDiamondIcon(int n)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false)
            {
                name = "Umbra_DiamondIcon",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            float mid = (n - 1) * 0.5f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = (Mathf.Abs(x - mid) + Mathf.Abs(y - mid)) / mid;
                    float fill = Mathf.SmoothStep(0.88f, 0.76f, d);
                    float sheen = Mathf.SmoothStep(0.45f, 0.15f, d) * 0.35f;
                    tex.SetPixel(x, y, new Color(1f, Mathf.Clamp01(0.76f + sheen), Mathf.Clamp01(0.32f + sheen), fill));
                }
            tex.Apply(false, false);
            return tex;
        }
    }
}
