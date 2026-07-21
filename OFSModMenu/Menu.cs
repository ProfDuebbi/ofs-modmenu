using System;
using System.Collections.Generic;
using MelonLoader;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using Il2CppTMPro;

namespace OFSModMenu
{
    public enum RowKind { Header, Toggle, Slider, Action, Info }

    // Eine Zeile im Menue. Die Werte haengen an Delegates, damit das Menue
    // nichts ueber die einzelnen Cheats wissen muss.
    public class Row
    {
        public RowKind Kind;
        public string Label;

        public Func<bool> GetBool;
        public Action<bool> SetBool;

        public Func<float> GetFloat;
        public Action<float> SetFloat;
        public float Min, Max, Step;
        public string Prefix = "x";
        public string NumFormat = "0.0";

        public Action Do;
        public Func<string> InfoText;

        // Laufzeit-Referenzen auf die UI-Objekte
        public RectTransform Rect;
        public Image Bg;
        public UiText LabelTxt;
        public UiText ValueTxt;
        public RectTransform BarTrack;
        public RectTransform BarFill;

        public bool Selectable { get { return Kind == RowKind.Toggle || Kind == RowKind.Slider || Kind == RowKind.Action; } }

        public static Row Header(string label) { return new Row { Kind = RowKind.Header, Label = label }; }

        public static Row Toggle(string label, Func<bool> get, Action<bool> set)
        { return new Row { Kind = RowKind.Toggle, Label = label, GetBool = get, SetBool = set }; }

        public static Row Slider(string label, Func<float> get, Action<float> set, float min, float max, float step,
                                 string prefix = "x", string numFormat = "0.0")
        { return new Row { Kind = RowKind.Slider, Label = label, GetFloat = get, SetFloat = set, Min = min, Max = max, Step = step, Prefix = prefix, NumFormat = numFormat }; }

        public static Row Action(string label, Action doIt)
        { return new Row { Kind = RowKind.Action, Label = label, Do = doIt }; }

        public static Row Info(string label, Func<string> text)
        { return new Row { Kind = RowKind.Info, Label = label, InfoText = text }; }
    }

    // Duennes Wrapper-Objekt: bevorzugt TextMeshPro (das Spiel nutzt es),
    // faellt auf das alte UI.Text zurueck falls kein TMP-Font auffindbar ist.
    public class UiText
    {
        private TextMeshProUGUI _tmp;
        private Text _legacy;
        public RectTransform Rect;

        public UiText(GameObject go, TMP_FontAsset tmpFont, Font osFont, float size, Color color, bool rightAligned)
        {
            Rect = go.GetComponent<RectTransform>();
            if (Rect == null) Rect = go.AddComponent<RectTransform>();

            if (tmpFont != null)
            {
                _tmp = go.AddComponent<TextMeshProUGUI>();
                _tmp.font = tmpFont;
                _tmp.fontSize = size;
                _tmp.color = color;
                _tmp.richText = false;
                _tmp.enableWordWrapping = false;
                _tmp.alignment = rightAligned ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft;
            }
            else
            {
                _legacy = go.AddComponent<Text>();
                _legacy.font = osFont;
                _legacy.fontSize = (int)size;
                _legacy.color = color;
                _legacy.horizontalOverflow = HorizontalWrapMode.Overflow;
                _legacy.verticalOverflow = VerticalWrapMode.Overflow;
                _legacy.alignment = rightAligned ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
            }
        }

        public void Set(string s)
        {
            if (_tmp != null) _tmp.text = s;
            else if (_legacy != null) _legacy.text = s;
        }

        public void SetColor(Color c)
        {
            if (_tmp != null) _tmp.color = c;
            else if (_legacy != null) _legacy.color = c;
        }
    }

    public static class Menu
    {
        // Layout
        const float PanelX = 48f, PanelY = 48f, PanelW = 470f;
        const float TitleH = 40f, RowH = 26f, HeaderH = 30f, PadX = 16f, FooterH = 34f;
        const float LabelW = 190f, BarW = 140f, BarH = 8f, ValueW = 92f;

        // Farben
        static readonly Color ColPanel = new Color(0.05f, 0.06f, 0.07f, 0.94f);
        static readonly Color ColAccent = new Color(1f, 0.62f, 0.16f, 1f);
        static readonly Color ColTitleBg = new Color(1f, 0.62f, 0.16f, 0.16f);
        static readonly Color ColSel = new Color(1f, 0.62f, 0.16f, 0.20f);
        static readonly Color ColClear = new Color(0f, 0f, 0f, 0f);
        static readonly Color ColText = new Color(0.88f, 0.90f, 0.92f, 1f);
        static readonly Color ColDim = new Color(0.55f, 0.58f, 0.62f, 1f);
        static readonly Color ColOn = new Color(0.35f, 0.85f, 0.40f, 1f);
        static readonly Color ColOff = new Color(0.75f, 0.30f, 0.28f, 1f);
        static readonly Color ColTrack = new Color(1f, 1f, 1f, 0.13f);

        static GameObject _root;
        static RectTransform _panel;
        static List<Row> _rows;
        static int _sel = -1;
        static bool _visible;
        static float _repeat;

        static TMP_FontAsset _tmpFont;
        static Font _osFont;

        static CursorLockMode _savedLock;
        static bool _savedCursor;

        public static bool Visible { get { return _visible; } }
        public static bool Built { get { return _root != null; } }

        public static void Init(List<Row> rows)
        {
            _rows = rows;
            _sel = FirstSelectable();
        }

        static int FirstSelectable()
        {
            for (int i = 0; i < _rows.Count; i++) if (_rows[i].Selectable) return i;
            return -1;
        }

        // ---------- Aufbau ----------

        static void PickFont()
        {
            try
            {
                var all = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
                TMP_FontAsset first = null;
                for (int i = 0; i < all.Length; i++)
                {
                    var f = all[i];
                    if (f == null) continue;
                    if (first == null) first = f;
                    // Dynamische Atlanten koennen fehlende Zeichen nachladen -> bevorzugt
                    if (f.atlasPopulationMode == AtlasPopulationMode.Dynamic) { _tmpFont = f; break; }
                }
                if (_tmpFont == null) _tmpFont = first;
            }
            catch (Exception e) { MelonLogger.Warning("TMP-Font-Suche fehlgeschlagen: " + e.Message); }

            if (_tmpFont == null)
            {
                try { _osFont = Font.CreateDynamicFontFromOSFont("Segoe UI", 16); }
                catch (Exception e) { MelonLogger.Error("Kein Font verfuegbar: " + e.Message); }
            }
            MelonLogger.Msg(_tmpFont != null
                ? "Font: TMP '" + _tmpFont.name + "'"
                : (_osFont != null ? "Font: OS-Fallback" : "Font: KEINER"));
        }

        static GameObject NewUI(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<RectTransform>();
            return go;
        }

        static void Place(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
        }

        static Image AddImage(GameObject go, Color c)
        {
            var img = go.AddComponent<Image>();
            img.color = c;
            img.raycastTarget = false;
            return img;
        }

        public static void Build()
        {
            PickFont();

            _root = new GameObject("OFS_ModMenu");
            UnityEngine.Object.DontDestroyOnLoad(_root);

            var canvas = _root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30000;

            var scaler = _root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // Hoehe aus den Zeilen berechnen
            float h = TitleH;
            for (int i = 0; i < _rows.Count; i++) h += _rows[i].Kind == RowKind.Header ? HeaderH : RowH;
            h += FooterH;

            var panelGo = NewUI("Panel", _root.transform);
            _panel = panelGo.GetComponent<RectTransform>();
            Place(_panel, PanelX, PanelY, PanelW, h);
            AddImage(panelGo, ColPanel);

            // Titelleiste
            var titleBg = NewUI("TitleBg", panelGo.transform);
            Place(titleBg.GetComponent<RectTransform>(), 0f, 0f, PanelW, TitleH);
            AddImage(titleBg, ColTitleBg);

            var titleGo = NewUI("Title", panelGo.transform);
            Place(titleGo.GetComponent<RectTransform>(), PadX, 0f, PanelW - PadX * 2f, TitleH);
            var title = new UiText(titleGo, _tmpFont, _osFont, 19f, ColAccent, false);
            title.Set("ORE FACTORY SQUAD  -  MODMENU");

            var verGo = NewUI("Ver", panelGo.transform);
            Place(verGo.GetComponent<RectTransform>(), PadX, 0f, PanelW - PadX * 2f, TitleH);
            var ver = new UiText(verGo, _tmpFont, _osFont, 13f, ColDim, true);
            ver.Set("F8");

            // Zeilen
            float y = TitleH;
            for (int i = 0; i < _rows.Count; i++)
            {
                var r = _rows[i];
                float rh = r.Kind == RowKind.Header ? HeaderH : RowH;

                var rowGo = NewUI("Row" + i, panelGo.transform);
                r.Rect = rowGo.GetComponent<RectTransform>();
                Place(r.Rect, 0f, y, PanelW, rh);
                r.Bg = AddImage(rowGo, ColClear);

                if (r.Kind == RowKind.Header)
                {
                    var hGo = NewUI("H", rowGo.transform);
                    Place(hGo.GetComponent<RectTransform>(), PadX, 0f, PanelW - PadX * 2f, rh);
                    r.LabelTxt = new UiText(hGo, _tmpFont, _osFont, 14f, ColAccent, false);
                    r.LabelTxt.Set(r.Label.ToUpperInvariant());

                    var lineGo = NewUI("Line", rowGo.transform);
                    Place(lineGo.GetComponent<RectTransform>(), PadX, rh - 7f, PanelW - PadX * 2f, 1f);
                    AddImage(lineGo, new Color(1f, 0.62f, 0.16f, 0.25f));
                }
                else
                {
                    var lGo = NewUI("L", rowGo.transform);
                    Place(lGo.GetComponent<RectTransform>(), PadX + 10f, 0f, LabelW, rh);
                    r.LabelTxt = new UiText(lGo, _tmpFont, _osFont, 15f,
                        r.Kind == RowKind.Info ? ColDim : ColText, false);
                    r.LabelTxt.Set(r.Label);

                    if (r.Kind == RowKind.Slider)
                    {
                        var trackGo = NewUI("Track", rowGo.transform);
                        r.BarTrack = trackGo.GetComponent<RectTransform>();
                        Place(r.BarTrack, PadX + 10f + LabelW, (rh - BarH) * 0.5f, BarW, BarH);
                        AddImage(trackGo, ColTrack);

                        var fillGo = NewUI("Fill", trackGo.transform);
                        r.BarFill = fillGo.GetComponent<RectTransform>();
                        Place(r.BarFill, 0f, 0f, BarW, BarH);
                        AddImage(fillGo, ColAccent);
                    }

                    var vGo = NewUI("V", rowGo.transform);
                    Place(vGo.GetComponent<RectTransform>(), PanelW - PadX - ValueW, 0f, ValueW, rh);
                    r.ValueTxt = new UiText(vGo, _tmpFont, _osFont, 15f, ColText, true);
                }

                y += rh;
            }

            // Fusszeile
            var footGo = NewUI("Foot", panelGo.transform);
            Place(footGo.GetComponent<RectTransform>(), PadX, y + 6f, PanelW - PadX * 2f, FooterH - 6f);
            var foot = new UiText(footGo, _tmpFont, _osFont, 12f, ColDim, false);
            foot.Set("Pfeiltasten waehlen/aendern  |  Enter ausloesen  |  Maus klickbar");

            _root.SetActive(false);
            MelonLogger.Msg("Menue aufgebaut (" + _rows.Count + " Zeilen).");
        }

        // ---------- Anzeige ----------

        public static void SetVisible(bool v)
        {
            if (!Built) Build();
            _visible = v;
            _root.SetActive(v);

            if (v)
            {
                _savedLock = Cursor.lockState;
                _savedCursor = Cursor.visible;
                Refresh();
            }
            else
            {
                Cursor.lockState = _savedLock;
                Cursor.visible = _savedCursor;
            }
        }

        // Der Cursor muss jeden Frame nachgesetzt werden, sonst sperrt ihn das Spiel wieder.
        public static void KeepCursorFree()
        {
            if (!_visible) return;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public static void Refresh()
        {
            if (!Built) return;
            for (int i = 0; i < _rows.Count; i++)
            {
                var r = _rows[i];
                if (r.Bg != null) r.Bg.color = (i == _sel) ? ColSel : ColClear;

                if (r.Kind == RowKind.Toggle)
                {
                    bool on = r.GetBool();
                    r.ValueTxt.Set(on ? "AN" : "AUS");
                    r.ValueTxt.SetColor(on ? ColOn : ColOff);
                }
                else if (r.Kind == RowKind.Slider)
                {
                    float v = r.GetFloat();
                    r.ValueTxt.Set(r.Prefix + v.ToString(r.NumFormat));
                    r.ValueTxt.SetColor(ColText);
                    float t = Mathf.Clamp01((v - r.Min) / (r.Max - r.Min));
                    r.BarFill.sizeDelta = new Vector2(BarW * t, BarH);
                }
                else if (r.Kind == RowKind.Action)
                {
                    r.ValueTxt.Set("[ Enter ]");
                    r.ValueTxt.SetColor(i == _sel ? ColAccent : ColDim);
                }
                else if (r.Kind == RowKind.Info)
                {
                    r.ValueTxt.Set(r.InfoText());
                    r.ValueTxt.SetColor(ColDim);
                }
            }
        }

        // ---------- Eingabe ----------

        static bool Pressed(UnityEngine.InputSystem.Controls.ButtonControl b)
        {
            return b != null && b.wasPressedThisFrame;
        }

        static bool Repeated(UnityEngine.InputSystem.Controls.ButtonControl b)
        {
            if (b == null) return false;
            if (b.wasPressedThisFrame) { _repeat = 0.40f; return true; }
            if (b.isPressed)
            {
                _repeat -= Time.unscaledDeltaTime;
                if (_repeat <= 0f) { _repeat = 0.06f; return true; }
            }
            return false;
        }

        static void MoveSel(int dir)
        {
            if (_rows.Count == 0) return;
            int i = _sel;
            for (int n = 0; n < _rows.Count; n++)
            {
                i += dir;
                if (i < 0) i = _rows.Count - 1;
                if (i >= _rows.Count) i = 0;
                if (_rows[i].Selectable) { _sel = i; return; }
            }
        }

        static void Adjust(Row r, int dir)
        {
            if (r.Kind == RowKind.Toggle) { r.SetBool(!r.GetBool()); return; }
            if (r.Kind == RowKind.Slider)
            {
                float v = r.GetFloat() + dir * r.Step;
                r.SetFloat(Mathf.Clamp(Mathf.Round(v / r.Step) * r.Step, r.Min, r.Max));
            }
        }

        static void Activate(Row r)
        {
            if (r.Kind == RowKind.Action && r.Do != null) r.Do();
            else if (r.Kind == RowKind.Toggle) r.SetBool(!r.GetBool());
        }

        // Maus: Zeile unter dem Zeiger auswaehlen, Klick auf den Balken setzt den Wert direkt.
        static void HandleMouse()
        {
            var m = Mouse.current;
            if (m == null) return;
            Vector2 p = m.position.ReadValue();

            for (int i = 0; i < _rows.Count; i++)
            {
                var r = _rows[i];
                if (!r.Selectable || r.Rect == null) continue;
                if (!RectTransformUtility.RectangleContainsScreenPoint(r.Rect, p, null)) continue;

                _sel = i;
                if (!m.leftButton.wasPressedThisFrame) return;

                if (r.Kind == RowKind.Slider && r.BarTrack != null)
                {
                    Vector2 local;
                    if (RectTransformUtility.ScreenPointToLocalPointInRectangle(r.BarTrack, p, null, out local))
                    {
                        float t = Mathf.Clamp01(local.x / BarW);
                        float v = r.Min + t * (r.Max - r.Min);
                        r.SetFloat(Mathf.Clamp(Mathf.Round(v / r.Step) * r.Step, r.Min, r.Max));
                        return;
                    }
                    // Klick daneben -> eine Stufe je nach Seite
                    Adjust(r, p.x > r.Rect.position.x ? 1 : -1);
                    return;
                }
                Activate(r);
                return;
            }
        }

        public static void HandleInput()
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            if (!_visible) return;

            if (Repeated(kb.downArrowKey)) MoveSel(1);
            else if (Repeated(kb.upArrowKey)) MoveSel(-1);
            else if (_sel >= 0)
            {
                var r = _rows[_sel];
                if (Repeated(kb.rightArrowKey)) Adjust(r, 1);
                else if (Repeated(kb.leftArrowKey)) Adjust(r, -1);
                else if (Pressed(kb.enterKey) || Pressed(kb.numpadEnterKey)) Activate(r);
            }

            HandleMouse();
            Refresh();
        }
    }
}
