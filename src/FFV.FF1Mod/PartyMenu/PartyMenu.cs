using System;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace FFV.FF1Mod;

// MO-5: FFI-style New Game party screen, built in code, FFV assets only (character sprites through
// FFV's CharacterImageController, text when none load). Layout measured from FFI's screens (1920x1080 units). States follow FFI's controller:
//   Select   : 2x2 slots, each with a Name box and a Class box; "Done" below.
//   Class    : grid of classes (here the five FFV characters with their default jobs) + description.
//   Name     : popup with a text field; typing on the keyboard only (as in FFI's PC version).
//   NameOk   : "Use this name?" Yes / No.
//   Error    : "You must name all characters." Close.
//   Start    : 2x2 party, "Begin the game with this party?" Yes / No (cursor on No) -> onStart(choices).
// Keys (FFI key bar): Confirm Enter/Cross, Back Backspace/Circle, Done Tab/Triangle, Suggested Names Q/Square.
internal sealed class PartyMenu
{
    private struct Entry
    {
        public int Status, Job;
        public string Char, JobName, Desc;
    }

    private static readonly Entry[] FfvRoster =
    {
        new() { Status = 1, Job = 20, Char = "Bartz", JobName = "Mystic Knight", Desc = "Imbues a blade with magic spells." },
        new() { Status = 2, Job = 5,  Char = "Lenna", JobName = "White Mage",    Desc = "Heals and protects allies with white magic." },
        new() { Status = 3, Job = 3,  Char = "Galuf", JobName = "Monk",          Desc = "Fights bare-handed and strikes back when hit." },
        new() { Status = 4, Job = 2,  Char = "Faris", JobName = "Thief",         Desc = "Quick and nimble. Steals from enemies." },
        new() { Status = 5, Job = 21, Char = "Krile", JobName = "Beastmaster",   Desc = "Tames monsters and commands them in battle." },
    };

    // [NewGame] Roster = New: the six new characters, one per starting job, in FFI's grid order; no
    // character label (the sprite is the identity). Suggested names come from FFI's pool.
    private static Entry[] NewRoster()
    {
        var r = new Entry[NewCharacters.Starting.Length];
        for (int i = 0; i < r.Length; i++)
        {
            var s = NewCharacters.Starting[i];
            // Status here only picks sprites (all member rows share them); the real row is the slot's own (Choices)
            r[i] = new Entry { Status = NewCharacters.MemberStatus(0), Job = s.Job, Char = "", JobName = s.JobName, Desc = s.Desc };
        }
        return r;
    }

    private readonly Entry[] Roster;
    private readonly bool _newRoster;
    private readonly string[] _pool;
    private readonly System.Random _rng = new();

    private enum St { Select, Class, Name, NameOk, Error, Start }

    private const int MaxName = 12;   // FFI: "up to 6 full-width or 12 half-width characters"
    private const int DoneIndex = 8;  // cursor stops 0..7 = slot*2 + (0 name | 1 class), 8 = Done

    private readonly Action<PartyChoice[]> _onStart;
    private readonly int[] _entry;
    private readonly string[] _name = { "", "", "", "" };

    private St _st = St.Select;
    private int _cur;            // Select cursor
    private int _classCur;       // Class cursor (roster index)
    private int _yes;            // 0 = Yes, 1 = No (popups)
    private string _edit = "";   // name being typed
    private bool _done;

    // UI
    private readonly GameObject _canvas;
    private Text _header, _hint;
    private KeyBar _keys;
    private RectTransform _slots, _classes, _popup, _nameUi, _askUi;
    private readonly Text[] _nameT = new Text[4], _classT = new Text[4], _charT = new Text[4];
    private Text _doneT;
    private Image _cursor;
    private Text _classTop, _classTopChar;
    private readonly Text[] _rosterT = new Text[6], _rosterCharT = new Text[6];
    private Text _field, _askTitle, _askQ, _askNote, _yesT, _noT, _closeT;
    private readonly Text[] _startName = new Text[4], _startClass = new Text[4];
    private readonly Image[] _startImg = new Image[4];
    private readonly Image[] _charImg = new Image[4], _rosterImg = new Image[6];
    private readonly Vector2[] _rosterAt = new Vector2[6];   // class-screen sprite centres (cursor target)
    private Image _classTopImg, _dim;
    private Image _askLine;

    // Slot geometry (column 0 / row 0, measured from FFI).
    private const float BoxX = 537, BoxW = 240, BoxH = 61, ColDX = 831, RowDY = 244;
    private const float NameLabelY = 214, NameBoxY = 234, ClassLabelY = 327, ClassBoxY = 347;

    internal PartyMenu(Font font, Action<PartyChoice[]> onStart)
    {
        _onStart = onStart;
        _newRoster = NewCharacters.On;
        Roster = _newRoster ? NewRoster() : FfvRoster;
        _entry = _newRoster ? new[] { 0, 1, 4, 5 } : new[] { 0, 1, 2, 3 };   // FFI: Warrior, Thief, White, Black
        _pool = _newRoster ? CacheSprites.NamePool() : null;
        MenuUi.Init(font);
        var root = MenuUi.Canvas("ff1mod_party_menu", out _canvas);
        Build(root);
        Refresh();
        Plugin.L.LogInfo("[MENU] party screen open");
    }

    internal void Destroy()
    {
        if (_canvas != null) UnityEngine.Object.Destroy(_canvas);
    }

    // ---------------- build ----------------

    private void Build(RectTransform root)
    {
        var w = MenuUi.Window(root, "hdrL", 99, 59, 389, 86);
        MenuUi.Label(w, "New Game", 0, 0, 389, 86, 34, MenuUi.White, TextAnchor.MiddleCenter);
        w = MenuUi.Window(root, "hdrR", 500, 59, 1316, 86);
        _header = MenuUi.Label(w, "", 36, 0, 1260, 86, 34, MenuUi.White);

        var main = MenuUi.Window(root, "main", 99, 156, 1717, 665);
        // children of `main` use root coordinates via this offset group
        var mainGroup = MenuUi.Group(root, "mainContent");

        w = MenuUi.Window(root, "hint", 99, 832, 1717, 88);
        _hint = MenuUi.Label(w, "", 30, 0, 1650, 88, 32, MenuUi.White);
        w = MenuUi.Window(root, "keys", 99, 932, 1717, 88);
        _keys = new KeyBar(w, 30, 0, 1650, 88);

        // Select screen
        _slots = MenuUi.Group(mainGroup, "slots");
        for (int i = 0; i < 4; i++)
        {
            float dx = (i % 2) * ColDX, dy = (i / 2) * RowDY;
            _charT[i] = MenuUi.Label(_slots, "", 250 + dx, 290 + dy, 230, 60, 30, MenuUi.Grey, TextAnchor.MiddleCenter);
            _charImg[i] = SpriteImg(_slots, 365 + dx, 320 + dy, 150);
            MenuUi.Label(_slots, "Name", BoxX + dx, NameLabelY + dy - 14, 200, 32, 28, MenuUi.Cyan);   // FFI: 28 pt, gap above the box
            var nb = MenuUi.Box(_slots, "nameBox", BoxX + dx, NameBoxY + dy, BoxW, BoxH);
            _nameT[i] = MenuUi.Label(nb, "", 22, 0, BoxW - 30, BoxH, 32, MenuUi.White);
            MenuUi.Label(_slots, "Class", BoxX + dx, ClassLabelY + dy - 14, 200, 32, 28, MenuUi.Cyan);
            var cb = MenuUi.Box(_slots, "classBox", BoxX + dx, ClassBoxY + dy, BoxW, BoxH);
            _classT[i] = MenuUi.Label(cb, "", 22, 0, BoxW - 30, BoxH, 32, MenuUi.White);
        }
        _doneT = MenuUi.Label(_slots, "Done", 760, 708, 400, 50, 34, MenuUi.White, TextAnchor.MiddleCenter);

        // Class screen
        _classes = MenuUi.Group(mainGroup, "classes");
        _classTopChar = MenuUi.Label(_classes, "", 640, 222, 240, 61, 30, MenuUi.Grey, TextAnchor.MiddleCenter);
        _classTopImg = SpriteImg(_classes, 823, 234, 150);   // FFI: same size as the main screen's sprites
        MenuUi.Label(_classes, "Class", 908, 182, 200, 32, 28, MenuUi.Cyan);
        var top = MenuUi.Box(_classes, "classTop", 908, 222, 240, 61);   // FFI: 240 wide (measured)
        _classTop = MenuUi.Label(top, "", 22, 0, 210, 61, 32, MenuUi.Yellow);
        MenuUi.Line(_classes, 127, 314, 1662);
        for (int k = 0; k < Roster.Length; k++)
        {
            // FFI (measured): name centres y 381 / 618, sprite centre 74 below, sprites as big as the main screen's
            float cx = new[] { 404f, 960f, 1512f }[k % 3], ny = k < 3 ? 359 : 596;
            _rosterT[k] = MenuUi.Label(_classes, Roster[k].JobName, cx - 200, ny, 400, 44, 32, MenuUi.White, TextAnchor.MiddleCenter);
            _rosterCharT[k] = MenuUi.Label(_classes, Roster[k].Char, cx - 200, ny + 60, 400, 44, 30, MenuUi.Grey, TextAnchor.MiddleCenter);
            _rosterImg[k] = SpriteImg(_classes, cx, ny + 22 + 74, 150);
            _rosterAt[k] = new Vector2(cx, ny + 22 + 74);
            SetSprite(_rosterImg[k], _rosterCharT[k], Roster[k]);
        }

        // Popups (dim the main panel, then a window)
        _popup = MenuUi.Group(root, "popup");
        _dim = MenuUi.Img(_popup, "dim", null, new Color(0f, 0f, 0f, 0.25f));   // FFI: screen behind at ~75 % (measured)
        MenuUi.Place(_dim.rectTransform, 99, 59, 1717, 861);   // FFI dims everything but the key bar
        // The window fill is translucent: back it with black so the slots do not show through.
        var under = MenuUi.Img(_popup, "popupUnder", null, Color.black);
        MenuUi.Place(under.rectTransform, 410, 198, 1094, 579);
        var pw = MenuUi.Window(_popup, "popupWin", 410, 198, 1094, 579, popup: true);

        _nameUi = MenuUi.Group(_popup, "nameUi");
        var fb = MenuUi.Box(_nameUi, "field", 744, 379, 430, 61);
        _field = MenuUi.Label(fb, "", 24, 0, 400, 61, 32, MenuUi.White);
        MenuUi.Label(_nameUi, "Select a name for the character.", 410, 520, 1094, 40, 30, MenuUi.White, TextAnchor.MiddleCenter);
        MenuUi.Label(_nameUi, "*Up to 6 full-width characters", 410, 564, 1094, 40, 30, MenuUi.White, TextAnchor.MiddleCenter);
        MenuUi.Label(_nameUi, "or 12 half-width characters", 410, 608, 1094, 40, 30, MenuUi.White, TextAnchor.MiddleCenter);
        _closeT = MenuUi.Label(_nameUi, "", 1100, 790, 404, 40, 28, MenuUi.White, TextAnchor.MiddleRight);

        _askUi = MenuUi.Group(_popup, "askUi");
        _askTitle = MenuUi.Label(_askUi, "", 410, 330, 1094, 48, 34, MenuUi.Yellow, TextAnchor.MiddleCenter);
        // Start popup party grid (measured from FFI): sprite centres x 587/1107, y 297/447;
        // name centre y 270/420, class 326/476, text left at x 672/1192.
        for (int i = 0; i < 4; i++)
        {
            float dx = (i % 2) * 520, dy = (i / 2) * 150;
            _startImg[i] = SpriteImg(_askUi, 587 + dx, 297 + dy, 120);
            _startName[i] = MenuUi.Label(_askUi, "", 672 + dx, 248 + dy, 400, 44, 32, MenuUi.White);
            _startClass[i] = MenuUi.Label(_askUi, "", 672 + dx, 304 + dy, 400, 44, 32, MenuUi.White);
        }
        _askQ = MenuUi.Label(_askUi, "", 410, 416, 1094, 42, 32, MenuUi.White, TextAnchor.MiddleCenter);
        _askNote = MenuUi.Label(_askUi, "", 410, 460, 1094, 40, 28, MenuUi.White, TextAnchor.MiddleCenter);
        _askLine = MenuUi.Line(_askUi, 440, 612, 1037);
        _yesT = MenuUi.Label(_askUi, "Yes", 696, 666, 200, 50, 34, MenuUi.White, TextAnchor.MiddleCenter);
        _noT = MenuUi.Label(_askUi, "No", 1023, 666, 200, 50, 34, MenuUi.White, TextAnchor.MiddleCenter);

        _cursor = MenuUi.Cursor(root);
        _ = main; _ = pw;
    }

    // ---------------- input ----------------

    internal void Tick()
    {
        if (_done) return;
        var evs = MenuInput.Poll();
        bool changed = false;

        if (_st == St.Name)
        {
            changed |= TypeChars();
            if (_st != St.Name) { Refresh(); return; }
        }

        foreach (var ev in evs)
        {
            if (_st == St.Name && !ev.Pad && ev.Source != "key Esc") continue;   // keyboard typing handled above
            Plugin.L.LogInfo($"[MENU] {_st}: {ev.Key} ({ev.Source})");
            St before = _st;
            Handle(ev.Key);
            changed = true;
            if (_done) return;
            if (_st != before) break;   // one state change per frame
        }

        // caret blink
        if (_st == St.Name && Mathf.FloorToInt(Time.unscaledTime * 2f) != _blink) changed = true;
        if (changed) Refresh();
    }

    private int _blink;

    private bool TypeChars()
    {
        string s = Input.inputString;
        if (string.IsNullOrEmpty(s)) return false;
        foreach (char c in s)
        {
            if (c == '\b') { if (_edit.Length > 0) _edit = _edit.Substring(0, _edit.Length - 1); }
            else if (c == '\n' || c == '\r') { NameEnter(); return true; }
            else if (c >= ' ' && c != '\u007f' && _edit.Length < MaxName) _edit += c;
        }
        return true;
    }

    private void Handle(MenuKey k)
    {
        switch (_st)
        {
            case St.Select: HandleSelect(k); break;
            case St.Class: HandleClass(k); break;
            case St.Name:
                if (k == MenuKey.Confirm) NameEnter();
                else if (k == MenuKey.Cancel) _st = St.Select;
                else if (k == MenuKey.Suggest) _edit = Suggest(_cur / 2);
                break;
            case St.NameOk:
                if (k == MenuKey.Left || k == MenuKey.Right) _yes = 1 - _yes;
                else if (k == MenuKey.Cancel) _st = St.Name;
                else if (k == MenuKey.Confirm)
                {
                    if (_yes == 0) { _name[_cur / 2] = _edit; _st = St.Select; Plugin.L.LogInfo($"[MENU] slot {_cur / 2 + 1} name '{_edit}'"); }
                    else _st = St.Name;
                }
                break;
            case St.Error:
                if (k == MenuKey.Confirm || k == MenuKey.Cancel) _st = St.Select;
                break;
            case St.Start:
                if (k == MenuKey.Left || k == MenuKey.Right) _yes = 1 - _yes;
                else if (k == MenuKey.Cancel) _st = St.Select;
                else if (k == MenuKey.Confirm)
                {
                    if (_yes == 1) { _st = St.Select; break; }
                    _done = true;
                    var choices = Choices();
                    Plugin.L.LogInfo($"[MENU] start with {string.Join(", ", choices)}");
                    _onStart?.Invoke(choices);
                }
                break;
        }
    }

    private void HandleSelect(MenuKey k)
    {
        switch (k)
        {
            case MenuKey.Up:
                if (_cur == DoneIndex) _cur = 7;   // slot 4 class (right column)
                else if (_cur % 2 == 1) _cur -= 1; // class -> name in the same slot
                else if (_cur >= 4) _cur -= 3;     // row 2 name -> row 1 class
                break;
            case MenuKey.Down:
                if (_cur == DoneIndex) break;
                if (_cur % 2 == 0) _cur += 1;      // name -> class
                else if (_cur < 4) _cur += 3;      // row 1 class -> row 2 name
                else _cur = DoneIndex;             // row 2 class -> Done
                break;
            case MenuKey.Left:
            case MenuKey.Right:
                if (_cur != DoneIndex) _cur ^= 2;  // swap column, same field/row
                break;
            case MenuKey.Confirm:
                if (_cur == DoneIndex) TryDone();
                else if (_cur % 2 == 0) { _edit = _name[_cur / 2]; _st = St.Name; }
                else { _classCur = _entry[_cur / 2]; _st = St.Class; }
                break;
            case MenuKey.Done:
                _cur = DoneIndex;
                TryDone();
                break;
            case MenuKey.Suggest:
                if (_cur == DoneIndex)
                {
                    for (int i = 0; i < 4; i++) if (_name[i].Length == 0) _name[i] = Suggest(i);
                }
                else _name[_cur / 2] = Suggest(_cur / 2);
                break;
        }
    }

    private void HandleClass(MenuKey k)
    {
        int n = Roster.Length;
        switch (k)
        {
            case MenuKey.Left: _classCur = (_classCur + n - 1) % n; break;
            case MenuKey.Right: _classCur = (_classCur + 1) % n; break;
            case MenuKey.Up: if (_classCur >= 3) _classCur -= 3; break;
            case MenuKey.Down: if (_classCur + 3 < n) _classCur += 3; else if (_classCur < 3 && n > 3) _classCur = n - 1; break;
            case MenuKey.Confirm:
                _entry[_cur / 2] = _classCur;
                Plugin.L.LogInfo($"[MENU] slot {_cur / 2 + 1} class {Roster[_classCur].JobName} ({Roster[_classCur].Char})");
                _st = St.Select;
                break;
            case MenuKey.Cancel: _st = St.Select; break;
        }
    }

    private void NameEnter()
    {
        if (_edit.Trim().Length == 0) { _edit = ""; _st = St.Select; return; }   // FFI: Enter closes
        _edit = _edit.Trim();
        _yes = 0;
        _st = St.NameOk;
    }

    private void TryDone()
    {
        for (int i = 0; i < 4; i++)
            if (_name[i].Length == 0) { _st = St.Error; return; }
        _yes = 1;   // FFI: the cursor starts on No
        _st = St.Start;
    }

    private PartyChoice[] Choices()
    {
        var c = new PartyChoice[4];
        for (int i = 0; i < 4; i++)
            // New roster: each slot is its own character with its own row; the picked class is only its job
            c[i] = new PartyChoice { Status = _newRoster ? NewCharacters.MemberStatus(i) : Roster[_entry[i]].Status, Job = Roster[_entry[i]].Job, Name = _name[i] };
        return c;
    }

    // ---------------- draw ----------------

    private void Refresh()
    {
        bool popup = _st is St.Name or St.NameOk or St.Error or St.Start;
        _slots.gameObject.SetActive(_st != St.Class);
        _classes.gameObject.SetActive(_st == St.Class);
        _popup.gameObject.SetActive(popup);
        _nameUi.gameObject.SetActive(_st == St.Name);
        _askUi.gameObject.SetActive(_st is St.NameOk or St.Error or St.Start);
        _cursor.gameObject.SetActive(_st != St.Name);

        var keysAll = new[] { (MenuKey.Suggest, "Suggested Names"), (MenuKey.Done, "Done"), (MenuKey.Confirm, "Confirm"), (MenuKey.Cancel, "Back") };
        var keysBasic = new[] { (MenuKey.Confirm, "Confirm"), (MenuKey.Cancel, "Back") };

        for (int i = 0; i < 4; i++)
        {
            var e = Roster[_entry[i]];
            _charT[i].text = e.Char;
            SetSprite(_charImg[i], _charT[i], e);
            _nameT[i].text = _name[i];
            _classT[i].text = e.JobName;
        }

        switch (_st)
        {
            case St.Select:
                _header.text = "Assign each character a name and class.";
                _hint.text = "Select names.";   // FFI keeps this hint even when all names are set
                _keys.Set(keysAll);
                PointSelect();
                break;
            case St.Class:
            {
                var e = Roster[_classCur];
                _header.text = "Select the character's class.";
                _hint.text = e.Desc;
                _keys.Set(keysBasic);
                _classTop.text = e.JobName;
                _classTopChar.text = e.Char;
                SetSprite(_classTopImg, _classTopChar, e);
                for (int k = 0; k < Roster.Length; k++) _rosterT[k].color = k == _classCur ? MenuUi.Yellow : MenuUi.White;
                // FFI points at the class's sprite, not its name
                MenuUi.PointAt(_cursor, _rosterAt[_classCur].x - 40, _rosterAt[_classCur].y);
                break;
            }
            case St.Name:
                _header.text = "Select a name for the character.";
                _hint.text = "Select names.";
                _keys.Set();
                _blink = Mathf.FloorToInt(Time.unscaledTime * 2f);
                _field.text = _edit + (_blink % 2 == 0 ? "|" : " ");
                _closeT.text = $"{MenuInput.Label(MenuKey.Confirm)}  Close";
                break;
            case St.NameOk:
                Ask(_edit, "Use this name?", "*Some characters and symbols may not display properly.", true, false);
                _header.text = "Select a name for the character.";
                _keys.Set(keysBasic);
                break;
            case St.Error:
                Ask("", "You must name all characters.", "", false, false);
                _header.text = "Assign each character a name and class.";
                _keys.Set(keysBasic);
                break;
            case St.Start:
            {
                Ask("", "Begin the game with this party?", "", true, true);
                _header.text = "Assign each character a name and class.";
                _keys.Set(keysBasic);
                break;
            }
        }
    }

    // One popup window for all (FFI: 410,198,1094,579), divider y 612, options centred on y 691.
    private void Ask(string title, string question, string note, bool yesNo, bool party)
    {
        bool low = _st is St.Error or St.Start;
        _askTitle.text = title;
        _askTitle.gameObject.SetActive(!low);
        for (int i = 0; i < 4; i++)
        {
            _startImg[i].gameObject.SetActive(party && _startImg[i].sprite != null);
            _startName[i].gameObject.SetActive(party);
            _startClass[i].gameObject.SetActive(party);
            if (!party) continue;
            var e = Roster[_entry[i]];
            _startImg[i].sprite = CharSprites.Get(e.Status, e.Job);
            _startImg[i].gameObject.SetActive(_startImg[i].sprite != null);
            _startName[i].text = _name[i];
            _startClass[i].text = e.JobName;
        }
        float qy = _st == St.Start ? 567 : _st == St.Error ? 393 : 416;
        MenuUi.Place(_askQ.rectTransform, 410, qy, 1094, 42);
        _askQ.text = question;
        _askNote.text = note;
        _askNote.gameObject.SetActive(!low);
        _noT.gameObject.SetActive(yesNo);
        _yesT.text = yesNo ? "Yes" : "Close";
        MenuUi.Place(_yesT.rectTransform, yesNo ? 696 : 858, 666, 200, 50);
        _yesT.color = !yesNo || _yes == 0 ? MenuUi.Yellow : MenuUi.White;
        _noT.color = _yes == 1 ? MenuUi.Yellow : MenuUi.White;
        var sel = !yesNo || _yes == 0 ? _yesT : _noT;
        MenuUi.PointAt(_cursor, Left(sel), Mid(sel));
    }

    // A sprite image centred on (cx, cy) inside a square of `size`; aspect kept, pixel art not smoothed.
    private static Image SpriteImg(RectTransform parent, float cx, float cy, float size)
    {
        var img = MenuUi.Img(parent, "sprite", null, Color.white);
        img.preserveAspect = true;
        MenuUi.Place(img.rectTransform, cx - size / 2, cy - size / 2, size, size);
        img.gameObject.SetActive(false);
        return img;
    }

    // FFV roster: the character's own name. New roster: a random pool name not used by another slot.
    private string Suggest(int slot)
    {
        if (!_newRoster) return Roster[_entry[slot]].Char;
        for (int tries = 0; tries < 50; tries++)
        {
            var n = _pool[_rng.Next(_pool.Length)];
            if (Array.IndexOf(_name, n) < 0 || _name[slot] == n) return n;
        }
        return _pool[_rng.Next(_pool.Length)];
    }

    // Sprite if FFV gives one; otherwise the text label stays as the placeholder.
    private static void SetSprite(Image img, Text fallback, Entry e)
    {
        var sp = CharSprites.Get(e.Status, e.Job);
        img.sprite = sp;
        img.gameObject.SetActive(sp != null);
        fallback.gameObject.SetActive(sp == null);
    }

    private void PointSelect()
    {
        _doneT.color = _cur == DoneIndex ? MenuUi.Yellow : MenuUi.White;
        if (_cur == DoneIndex) { MenuUi.PointAt(_cursor, Left(_doneT), Mid(_doneT)); return; }
        int slot = _cur / 2;
        float dx = (slot % 2) * ColDX, dy = (slot / 2) * RowDY;
        float y = (_cur % 2 == 0 ? NameBoxY : ClassBoxY) + dy + BoxH / 2;
        MenuUi.PointAt(_cursor, BoxX + dx - 6, y);
    }

    // Left edge of a centred label's actual text, in root coordinates.
    private static float Left(Text t)
    {
        var rt = t.rectTransform;
        float x = rt.anchoredPosition.x, w = rt.sizeDelta.x;
        if (t.alignment == TextAnchor.MiddleCenter) return x + (w - t.preferredWidth) / 2f - 8f;
        return x - 8f;
    }

    private static float Mid(Text t) => -t.rectTransform.anchoredPosition.y + t.rectTransform.sizeDelta.y / 2f;

    internal static string Describe(PartyChoice[] c)
    {
        var sb = new StringBuilder();
        foreach (var x in c) sb.Append(x).Append(' ');
        return sb.ToString();
    }
}
