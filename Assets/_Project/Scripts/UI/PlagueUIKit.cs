using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace UmbraReach.Plague
{
    public enum FontRole
    {
        Body,      // NotoSans-Regular: dense narrative prose, tutorial, inspector descriptions
        BodyBold,  // NotoSans-Bold: emphasized body text
        Display,   // Kenney Future: hero titles, stage banners, modal headers, archetypes
        Numeric    // Kenney Future Narrow: HUD numbers, BP, timers, channel tags, compact badges/buttons
    }

    /// <summary>
    /// UI Toolkit helpers shared by every Plague screen (theme: Assets/UI/UmbraReach.uss + UmbraUITheme).
    ///
    /// Typography architecture (zero missing glyphs, zero letter-spacing glitches):
    ///  • Display  = Kenney Future SDF (90 pt, 9 px pad) -> fallback to NotoSans-Bold/Regular
    ///  • Numeric  = Kenney Future Narrow SDF (90 pt, 9 px pad) -> fallback to NotoSans-Bold/Regular
    ///  • Body     = NotoSans-Regular / NotoSans-Bold SDF (90 pt, 9 px pad)
    ///  • Every label/button resets letterSpacing = 0 and wordSpacing = 0.
    /// </summary>
    public static class PlagueUIKit
    {
        private static FontAsset _regular, _bold, _display, _numeric;
        private static bool _fontsTried;

        public static FontAsset Regular { get { EnsureFonts(); return _regular; } }
        public static FontAsset Bold    { get { EnsureFonts(); return _bold ?? _regular; } }
        public static FontAsset Display { get { EnsureFonts(); return _display ?? Bold; } }
        public static FontAsset Numeric { get { EnsureFonts(); return _numeric ?? Bold; } }

        private static void EnsureFonts()
        {
            if (_fontsTried && _regular != null) return;
            _fontsTried = true;
            _regular = MakeSdf("Fonts/NotoSans-Regular", null);
            _bold    = MakeSdf("Fonts/NotoSans-Bold", _regular != null ? new[] { _regular } : null);
            var fallbacks = new List<FontAsset>();
            if (_bold != null) fallbacks.Add(_bold);
            if (_regular != null) fallbacks.Add(_regular);
            FontAsset[] fbArr = fallbacks.Count > 0 ? fallbacks.ToArray() : null;

            _display = MakeSdf("Fonts/Kenney Future", fbArr);
            _numeric = MakeSdf("Fonts/Kenney Future Narrow", fbArr);

            if (_regular == null) Debug.LogWarning("[UmbraReach] Resources/Fonts/NotoSans-Regular.ttf missing.");
            if (_display == null) Debug.LogWarning("[UmbraReach] Resources/Fonts/Kenney Future.ttf missing — falling back to NotoSans-Bold.");
            if (_numeric == null) Debug.LogWarning("[UmbraReach] Resources/Fonts/Kenney Future Narrow.ttf missing — falling back to NotoSans-Bold.");
        }

        private static FontAsset MakeSdf(string resource, FontAsset[] fallbacks)
        {
            var font = UnityEngine.Resources.Load<Font>(resource);
            if (font == null) return null;
            var fa = FontAsset.CreateFontAsset(font, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
            if (fa != null)
            {
                fa.name = font.name + " SDF (runtime)";
                if (fallbacks != null && fallbacks.Length > 0)
                    fa.fallbackFontAssetTable = new List<FontAsset>(fallbacks);
            }
            return fa;
        }

        public static void ApplyFont(VisualElement e, FontRole role)
        {
            FontAsset fa;
            switch (role)
            {
                case FontRole.Display:  fa = Display; break;
                case FontRole.Numeric:  fa = Numeric; break;
                case FontRole.BodyBold: fa = Bold; break;
                default:                fa = Regular; break;
            }
            if (fa != null)
            {
                e.style.unityFontDefinition = new StyleFontDefinition(fa);
                e.style.unityFontStyleAndWeight = FontStyle.Normal;
            }
            else if (role != FontRole.Body)
            {
                e.style.unityFontStyleAndWeight = FontStyle.Bold;
            }
            e.style.letterSpacing = 0;
            e.style.wordSpacing = 0;
        }

        public static void ApplyFont(VisualElement e, bool bold) =>
            ApplyFont(e, bold ? FontRole.BodyBold : FontRole.Body);

        public static VisualElement Root(UIDocument doc, StyleSheet theme)
        {
            VisualElement docRoot = doc != null ? doc.rootVisualElement : null;
            if (docRoot == null) return null;
            docRoot.Clear();
            docRoot.pickingMode = PickingMode.Ignore;
            docRoot.style.position = Position.Absolute;
            docRoot.style.left = 0; docRoot.style.right = 0; docRoot.style.top = 0; docRoot.style.bottom = 0;
            if (theme != null && !docRoot.styleSheets.Contains(theme)) docRoot.styleSheets.Add(theme);
            var root = new VisualElement { pickingMode = PickingMode.Ignore };
            root.AddToClassList("ur-root");
            ApplyFont(root, FontRole.Body);
            docRoot.Add(root);
            return root;
        }

        public static VisualElement Box(VisualElement parent, bool row = false, bool picking = false)
        {
            var e = new VisualElement { pickingMode = picking ? PickingMode.Position : PickingMode.Ignore };
            e.style.flexDirection = row ? FlexDirection.Row : FlexDirection.Column;
            parent?.Add(e);
            return e;
        }

        /// <summary>Single-line label with explicit FontRole.</summary>
        public static Label Text(VisualElement parent, string text, int size, FontRole role, Color? color = null)
        {
            var l = new Label(text) { pickingMode = PickingMode.Ignore };
            l.style.fontSize = size;
            ApplyFont(l, role);
            if (color.HasValue) l.style.color = color.Value;
            l.style.whiteSpace = WhiteSpace.NoWrap;
            l.style.overflow = Overflow.Hidden;
            l.style.textOverflow = TextOverflow.Ellipsis;
            l.style.marginLeft = 0; l.style.marginRight = 0; l.style.marginTop = 0; l.style.marginBottom = 0;
            l.style.paddingLeft = 0; l.style.paddingRight = 0; l.style.paddingTop = 0; l.style.paddingBottom = 0;
            parent?.Add(l);
            return l;
        }

        /// <summary>Single-line label (backward-compatible bool bold overload).</summary>
        public static Label Text(VisualElement parent, string text, int size = 16, bool bold = false, Color? color = null) =>
            Text(parent, text, size, bold ? FontRole.BodyBold : FontRole.Body, color);

        /// <summary>Wrapping narrative paragraph (always crisp NotoSans Body for high small-size legibility).</summary>
        public static Label Para(VisualElement parent, string text, int size = 14, Color? color = null)
        {
            Label l = Text(parent, text, size, FontRole.Body, color);
            l.style.whiteSpace = WhiteSpace.Normal;
            l.style.overflow = Overflow.Visible;
            l.style.textOverflow = TextOverflow.Clip;
            l.style.flexShrink = 0;
            return l;
        }

        /// <summary>Styled chamfered button with Kenney Future Narrow sci-fi font and hover/click audio.</summary>
        public static Button Btn(VisualElement parent, string text, Action onClick, bool primary = false, float width = 0f, float height = 40f, int fontSize = 14)
        {
            var b = new Button(() =>
            {
                PlagueUtil.Sfx(a => a.PlayUiClick());
                onClick?.Invoke();
            }) { text = text };
            b.RegisterCallback<PointerEnterEvent>(_ => PlagueUtil.Sfx(a => a.PlayUiHover()));
            b.AddToClassList("ur-btn");
            if (primary) b.AddToClassList("ur-btn-primary");
            ApplyFont(b, FontRole.Numeric);
            b.style.fontSize = fontSize;
            b.style.whiteSpace = WhiteSpace.NoWrap;
            b.style.unityTextAlign = TextAnchor.MiddleCenter;
            b.style.paddingLeft = 8; b.style.paddingRight = 8; b.style.paddingTop = 0; b.style.paddingBottom = 0;
            b.style.marginTop = 0; b.style.marginBottom = 0; b.style.marginLeft = 0; b.style.marginRight = 0;
            b.style.height = height;
            if (width > 0f) { b.style.width = width; b.style.minWidth = width; }
            b.style.flexShrink = 0;
            UmbraUITheme.ApplyChamferButton(b, primary);
            parent?.Add(b);
            return b;
        }

        public static (VisualElement track, VisualElement fill) Bar(VisualElement parent, Color fillColor, float height = 14f)
        {
            var track = new VisualElement { pickingMode = PickingMode.Ignore };
            track.AddToClassList("ur-bar-track");
            track.style.height = height;
            track.style.flexShrink = 0;
            track.style.marginTop = 4; track.style.marginBottom = 0;
            var fill = new VisualElement { pickingMode = PickingMode.Ignore };
            fill.AddToClassList("ur-bar-fill");
            fill.style.width = Length.Percent(0);
            fill.style.backgroundColor = fillColor;
            fill.style.backgroundImage = new StyleBackground(UmbraUITheme.BarFillTex);
            var cap = new VisualElement { pickingMode = PickingMode.Ignore };
            cap.style.position = Position.Absolute;
            cap.style.right = 0; cap.style.top = 0; cap.style.bottom = 0;
            cap.style.width = 3;
            cap.style.backgroundColor = new Color(1f, 1f, 1f, 0.82f);
            fill.Add(cap);
            track.Add(fill);
            parent?.Add(track);
            return (track, fill);
        }

        public static void Pad(VisualElement e, float v, float h)
        {
            e.style.paddingTop = v; e.style.paddingBottom = v; e.style.paddingLeft = h; e.style.paddingRight = h;
        }

        public static void Border(VisualElement e, Color c, float w = 1f, float radius = 8f)
        {
            e.style.borderTopColor = c; e.style.borderBottomColor = c; e.style.borderLeftColor = c; e.style.borderRightColor = c;
            e.style.borderTopWidth = w; e.style.borderBottomWidth = w; e.style.borderLeftWidth = w; e.style.borderRightWidth = w;
            e.style.borderTopLeftRadius = radius; e.style.borderTopRightRadius = radius;
            e.style.borderBottomLeftRadius = radius; e.style.borderBottomRightRadius = radius;
        }

        public static Vector2 ScreenToPanel(VisualElement anyInPanel, Vector2 screen)
        {
            if (anyInPanel?.panel == null) return screen;
            return RuntimePanelUtils.ScreenToPanel(anyInPanel.panel, new Vector2(screen.x, Screen.height - screen.y));
        }
    }
}
