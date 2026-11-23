using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Tsukuyomi
{
    /// <summary>
    /// KASSEN（合戦）の入り口。竹林の小道に「KASSEN の門」を置き、E で入口の板を開く。
    /// 試合は別の場面（実行中に作るシーン）で遊び、そのあいだ島は止めて隠す（空と光とカメラだけ残す）。
    /// モード：SETSUNA（1対1、Setsuna.cs）／SENGOKU（3対3、準備中）。
    /// ごほうび：勝つとふじゅ〜（やさしい 100・ふつう 300・つよい 800）。「つよい」に初めて勝つと狐のきぐるみ。
    /// </summary>
    public class Kassen : MonoBehaviour
    {
        public static Kassen I;
        /// <summary>入口の板を開いているか、試合中。Hud はこの間、島の表示と操作を止める。</summary>
        public static bool Busy => I != null && (I._menuOpen || InMatch);
        /// <summary>試合の場面にいる。</summary>
        public static bool InMatch;

        public static readonly string[] Levels = { "やさしい", "ふつう", "つよい" };
        public static readonly int[] Rewards = { 100, 300, 800 };
        public static readonly int[] SengokuRewards = { 250, 500, 900 };
        public static readonly int[] MoonRewards = { 400, 900, 2500, 6000 };

        Board _menu;
        bool _menuOpen;
        int _level = 1, _mode; // _mode：0 SETSUNA・1 SENGOKU 3対3・2 練習場・3 VS 月の使者
        Text _levelText, _record;
        Board _sign;
        bool _wasNear = true; // 起動したとき門の前にいても、いきなり開かないように
        Transform _gate;

        // ───────── 起動のときに門を置く ─────────

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (GameSession.Instance == null || I != null) return;
            new GameObject("KASSEN").AddComponent<Kassen>();
        }

        /// <summary>門の場所（竹林の小道）と向き。</summary>
        static readonly Vector3 Spot = new Vector3(-15.5f, 21.2f, 172.6f);
        const float SpotYaw = 43f;

        void Awake() => I = this;

        void Start()
        {
            // 竹林の小道（ユーザーが決めた場所）。小道に向かって立ち、門の輪をくぐって入る
            Vector3 p = Spot;
            var face = Quaternion.Euler(0, SpotYaw, 0);
            if (Physics.Raycast(p + Vector3.up * 30, Vector3.down, out var hit, 60, ~0, QueryTriggerInteraction.Ignore)) p.y = hit.point.y;
            transform.SetPositionAndRotation(p, face);
            BuildGate();

            // 地図とワープにも出す
            var zgo = new GameObject("KASSEN の門");
            zgo.transform.SetParent(transform, false);
            var z = zgo.AddComponent<Zone>();
            z.id = "kassen"; z.title = "KASSEN の門"; z.english = "KASSEN GATE";
            z.size = new Vector2(10, 10); z.mapColor = new Color(0.13f, 0.86f, 0.86f); z.order = 13;
            z.warpPos = p + face * new Vector3(0, 0.1f, -5f); z.warpYaw = SpotYaw;
        }

        Material Mat(Color c, bool glow = false)
        {
            var w = GameSession.Instance != null ? GameSession.Instance.player.GetComponent<Wardrobe>() : null;
            var tmpl = glow && w != null && w.glowTemplate != null ? w.glowTemplate : w != null ? w.litTemplate : null;
            if (tmpl == null) return null;
            var m = new Material(tmpl);
            if (glow && w.glowTemplate != null) m.SetColor("_Color", c);
            else { m.SetColor("_BaseColor", c); if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null); }
            return m;
        }

        void Prim(PrimitiveType t, Transform parent, Vector3 pos, Vector3 scale, Material m, Vector3? euler = null, bool keepCollider = false)
        {
            var g = GameObject.CreatePrimitive(t);
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos; g.transform.localScale = scale;
            if (euler != null) g.transform.localEulerAngles = euler.Value;
            g.GetComponent<Renderer>().sharedMaterial = m;
            if (!keepCollider) Destroy(g.GetComponent<Collider>());
        }

        /// <summary>朱塗りの門と、青緑に光る輪（ゲートの向こうが KASSEN）。</summary>
        void BuildGate()
        {
            _gate = new GameObject("門").transform;
            _gate.SetParent(transform, false);
            var red = Mat(new Color(0.78f, 0.16f, 0.12f)); var black = Mat(new Color(0.08f, 0.07f, 0.07f));
            var stone = Mat(new Color(0.55f, 0.55f, 0.58f)); var teal = Mat(new Color(0.2f, 1f, 1f), true);
            foreach (float sx in new[] { -1f, 1f })
            {
                Prim(PrimitiveType.Cylinder, _gate, new Vector3(sx * 2.4f, 2.6f, 0), new Vector3(0.42f, 2.6f, 0.42f), red, null, true);
                Prim(PrimitiveType.Cylinder, _gate, new Vector3(sx * 2.4f, 0.15f, 0), new Vector3(0.62f, 0.15f, 0.62f), black);
                Prim(PrimitiveType.Cube, _gate, new Vector3(sx * 3.2f, 0.4f, 0), new Vector3(0.7f, 0.8f, 0.7f), stone);
                Prim(PrimitiveType.Sphere, _gate, new Vector3(sx * 3.2f, 1.0f, 0), Vector3.one * 0.38f, teal);
            }
            Prim(PrimitiveType.Cube, _gate, new Vector3(0, 5.1f, 0), new Vector3(6.6f, 0.38f, 0.55f), black);
            Prim(PrimitiveType.Cube, _gate, new Vector3(0, 4.75f, 0), new Vector3(6.2f, 0.3f, 0.5f), red);
            Prim(PrimitiveType.Cube, _gate, new Vector3(0, 4.0f, 0), new Vector3(5.4f, 0.24f, 0.32f), red);
            Prim(PrimitiveType.Cube, _gate, new Vector3(0, 4.45f, 0.18f), new Vector3(0.9f, 0.6f, 0.08f), black);
            // 光る輪
            const int n = 40;
            for (int i = 0; i < n; i++)
            {
                float a = i / (float)n * Mathf.PI * 2;
                Prim(PrimitiveType.Cube, _gate, new Vector3(Mathf.Cos(a) * 1.75f, 2.0f + Mathf.Sin(a) * 1.75f, 0), new Vector3(0.28f, 0.07f, 0.07f), teal, new Vector3(0, 0, a * Mathf.Rad2Deg + 90));
            }
            // 看板（空間に置く板）
            _sign = Board.Create("KASSEN の看板", new Vector2(520, 220), 5);
            _sign.pinned = true; _sign.pinScale = 0.006f;
            _sign.pinPos = transform.position + Vector3.up * 6.4f;
            _sign.Apply();
            var r = _sign.root;
            Board.Panel(r, new Rect(0, 0, 520, 220), new Color(0.03f, 0.05f, 0.12f, 0.55f));
            Board.Fans(r, new Rect(6, 6, 508, 208), new Color(1, 1, 1, 0.8f), 46);
            Board.Display(r, new Rect(0, 18, 520, 110), "KASSEN", 92, Board.Teal);
            Board.Label(r, new Rect(0, 128, 520, 40), "合 戦　―　SETSUNA ・ SENGOKU", 28, Color.white, TextAnchor.MiddleCenter);
            Board.Label(r, new Rect(0, 170, 520, 36), "E で入る", 26, Board.Gold, TextAnchor.MiddleCenter);
        }

        void Update()
        {
            if (_sign != null) _sign.Alpha = InMatch ? 0 : 1;
            if (_menuOpen)
            {
                Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
                if (Act.Back.Down) { CloseMenu(); return; }
                MenuTick();
                if (_menuOpen) MenuKeys();
                return;
            }
            if (InMatch || Hud.Blocked || Ts.ShotMode || PlayerController.Busy || PlayerController.Fly) return;
            var pc = GameSession.Instance != null ? GameSession.Instance.player : null;
            if (pc == null) return;
            var d = pc.Position - transform.position; d.y = 0;
            // 門を通ったら（近づいたら）、ボタンを押さなくても入口の板を開く。閉じたあとは、一度はなれてから
            bool near = d.magnitude < 3.2f;
            if ((near && !_wasNear && !Hud.IntroOn) || (d.magnitude < 4.5f && Act.Interact.Down)) OpenMenu();
            _wasNear = near;
        }

        // ───────── 入口の板 ─────────
        // 2026-11-24 作りなおし（ユーザーの指示：「選択画面がゴミ」「相手を選ぶのはいらない」）。
        // 左にモードの札を4つ（SETSUNA・SENGOKU・練習場・VS 月の使者）、右に えらんだモードの説明・強さ・ごほうび・出陣。
        // 相手と舞台は毎回おまかせ。操作：↑↓ モード・←→ 強さ・決定 出陣・もどる 閉じる。

        public static void OpenMenu()
        {
            if (I == null) return;
            I.BuildMenu();
            I._menuOpen = true;
            I._menu.Alpha = 1;
        }

        /// <summary>確認用（tour の kassen:モード）：入口の板でそのモードをえらんだ所。</summary>
        public static void TestMode(int mode) { if (I != null) { I._mode = Mathf.Clamp(mode, 0, Modes.Length - 1); I._level = 2; } }

        void CloseMenu()
        {
            _menuOpen = false;
            if (_menu != null) _menu.Alpha = 0;
        }

        static readonly (string en, string jp, string tag, string desc)[] Modes =
        {
            ("SETSUNA", "刹那", "1対1", "一人称の格闘。相手はおまかせ。\nコンボをつなげて、先に2本とれば勝ち。"),
            ("SENGOKU", "戦国", "3対3", "味方2人と、6つの武器で陣取り合戦。\n櫓をとって、相手の天守閣を落とす。"),
            ("PRACTICE", "練習場", "ひとり", "わら人形を相手に、6つの武器と\n移動わざを自由にためす。"),
            ("VS MOON", "月の使者", "ひとり", "体は超強化。月から押しよせる使者を\nすべて退ける。地面の赤い印をよけて戦う。"),
        };

        int LevelCount => _mode == 3 ? 4 : 3;
        string LevelName(int i) => _mode == 3 ? Sengoku.MoonLevels[i] : Levels[i];

        void BuildMenu()
        {
            if (_menu != null) return;
            const float w = 1240, h = 700;
            _menu = Board.Create("KASSEN の入口", new Vector2(w, h), 30);
            _menu.worldOffset = new Vector3(0, 0, 1.6f);
            _menu.Apply();
            var r = _menu.root;
            Board.Frame(r, new Rect(0, 0, w, h));
            Board.Display(r, new Rect(60, 26, 500, 90), "KASSEN", 84, Board.Teal, TextAnchor.MiddleLeft);
            Board.Label(r, new Rect(66, 110, 500, 28), "ツクヨミの合戦　―　モードをえらんで出陣", 20, new Color(1, 1, 1, 0.8f));

            // 左：モードの札
            for (int i = 0; i < Modes.Length; i++)
                _modeBar[i] = ModeCard(r, new Rect(60, 150 + i * 118, 420, 106), i);

            // 右：えらんだモード
            float x0 = 520, pw = w - x0 - 60;
            Board.Panel(r, new Rect(x0, 150, pw, 460), new Color(0.03f, 0.08f, 0.14f, 0.75f));
            _modeTitle = Board.Display(r, new Rect(x0 + 30, 160, pw - 140, 80), "", 60, Board.Teal, TextAnchor.MiddleLeft);
            _modeTag = Board.NameTag(r, new Rect(x0 + pw - 86, 168, 54, 200), "", Board.Vermilion, true, 30);
            _modeDesc = Board.Label(r, new Rect(x0 + 34, 244, pw - 150, 90), "", 22, Color.white, TextAnchor.UpperLeft);
            _levelHead = Board.Label(r, new Rect(x0 + 34, 346, 200, 28), "強さ", 20, Board.Gold);
            for (int i = 0; i < 4; i++)
            {
                int k = i;
                _levelBtn[i] = Board.ButtonNode(r, new Rect(x0 + 34 + i * 150, 380, 138, 58), "", 22, () => { if (k < LevelCount) _level = k; });
                _levelImg[i] = _levelBtn[i].GetComponent<Image>();
            }
            _levelText = Board.Label(r, new Rect(x0 + 34, 450, pw - 70, 60), "", 20, Color.white, TextAnchor.UpperLeft);
            _record = Board.Label(r, new Rect(x0 + 34, 520, pw - 70, 80), "", 18, new Color(1, 1, 1, 0.75f), TextAnchor.UpperLeft);
            _goBtn = Board.ButtonNode(r, new Rect(w - 300, h - 82, 240, 60), "出陣", 30, StartSetsuna);
            _closeBtn = Board.ButtonNode(r, new Rect(w - 560, h - 76, 220, 48), "閉じる", 20, CloseMenu);
            _keys = Board.Label(r, new Rect(60, h - 66, 640, 30), "", 16, new Color(1, 1, 1, 0.7f), TextAnchor.MiddleLeft);
        }

        readonly Image[] _modeBar = new Image[4];
        readonly Image[] _modeBg = new Image[4];
        readonly UnityEngine.UI.Button[] _levelBtn = new UnityEngine.UI.Button[4];
        readonly Image[] _levelImg = new Image[4];
        Text _modeTitle, _modeTag, _modeDesc, _levelHead;
        UnityEngine.UI.Button _goBtn, _closeBtn;
        Text _keys;
        readonly Pad.Edge _navX = new Pad.Edge(), _navY = new Pad.Edge(), _navR = new Pad.Edge();

        /// <summary>入口の板を、コントローラー・キーボードのボタンで操作する（板のボタンと同じことができる）。</summary>
        void MenuKeys()
        {
            var mv = Act.Move.ReadValue<Vector2>();
            int y = _navY.Tick(mv.y);
            if (y != 0) { _mode = (_mode - y + Modes.Length) % Modes.Length; Sfx.Click(); }
            int x = _navX.Tick(mv.x) + _navR.Tick(Pad.RightX);
            if (x != 0) { _level = Mathf.Clamp(_level + x, 0, LevelCount - 1); Sfx.Click(); }
            for (int i = 0; i < LevelCount; i++) if (Act.Number(i)) _level = i;
            Pad.SetLabel(_goBtn, Pad.Label("出陣", Pad.OkKey));
            Pad.SetLabel(_closeBtn, Pad.Label("閉じる", Pad.BackKey));
            if (_keys != null) _keys.text = $"{Pad.PickKeys} ↑↓ モード　←→ 強さ　{Pad.OkKey} 出陣　{Pad.BackKey} 閉じる";
            if (Pad.Ok) StartSetsuna();
        }

        /// <summary>モードの札（押すとそのモードをえらぶ）。左の帯を返す（えらんでいると青緑）。</summary>
        Image ModeCard(RectTransform r, Rect rc, int mode)
        {
            var (en, jp, tag, _) = Modes[mode];
            var bg = Board.ButtonNode(r, rc, "", 10, () => _mode = mode);
            _modeBg[mode] = bg.GetComponent<Image>();
            var bar = Board.Panel(r, new Rect(rc.x, rc.y, 8, rc.height), Board.Teal);
            Board.Display(r, new Rect(rc.x + 24, rc.y + 8, 300, 56), en, 40, mode == 3 ? Board.Gold : Board.Teal, TextAnchor.MiddleLeft);
            Board.Label(r, new Rect(rc.x + 26, rc.y + 64, 300, 30), $"{jp}　{tag}", 22, Color.white, TextAnchor.MiddleLeft);
            return bar;
        }

        void MenuTick()
        {
            _level = Mathf.Clamp(_level, 0, LevelCount - 1);
            for (int i = 0; i < Modes.Length; i++)
            {
                bool on = i == _mode;
                _modeBar[i].color = on ? (i == 3 ? Board.Gold : Board.Teal) : new Color(1, 1, 1, 0.12f);
                _modeBg[i].color = on ? new Color(0.06f, 0.26f, 0.32f, 0.95f) : new Color(0.04f, 0.1f, 0.16f, 0.8f);
            }
            var (en, jp, tag, desc) = Modes[_mode];
            _modeTitle.text = en; _modeTitle.color = _mode == 3 ? Board.Gold : Board.Teal;
            _modeTag.text = Board.Vertical(jp);
            _modeDesc.text = desc;
            _levelHead.text = _mode == 2 ? "" : "強さ";
            for (int i = 0; i < 4; i++)
            {
                bool show = i < LevelCount && _mode != 2;
                _levelBtn[i].gameObject.SetActive(show);
                if (!show) continue;
                Pad.SetLabel(_levelBtn[i], LevelName(i));
                _levelImg[i].color = i == _level ? (i == 3 ? new Color(0.55f, 0.35f, 0.05f, 0.95f) : new Color(0.5f, 0.12f, 0.1f, 0.95f)) : new Color(0.04f, 0.1f, 0.18f, 0.85f);
            }
            var d = Data;
            switch (_mode)
            {
                case 0:
                    _levelText.text = $"勝てば {Rewards[_level]:N0} ふじゅ〜" + (_level == 2 && !HardCleared ? "　＋　初めて勝つと「狐のきぐるみ」" : "") + (_level == 2 ? "\n「つよい」に勝つと、島でハンマーのジェットが使える" : "");
                    _record.text = d != null ? $"SETSUNA　{d.setsunaWins} 勝 {d.setsunaLosses} 敗" : "";
                    break;
                case 1:
                    _levelText.text = $"勝てば {SengokuRewards[_level]:N0} ふじゅ〜（相手と味方の強さ）" + (_level == 2 ? "\n「つよい」に勝つと、勝ったときに持っていた武器の移動わざが島で使える" : "");
                    _record.text = d != null ? $"SENGOKU　{d.sengokuWins} 勝 {d.sengokuLosses} 敗　島の移動わざ：{MovesText(d)}" : "";
                    break;
                case 2:
                    _levelText.text = "練習場はごほうびなし。1〜6・ホイールで武器を持ちかえられる";
                    _record.text = "";
                    break;
                default:
                    _levelText.text = $"勝てば {MoonRewards[_level]:N0} ふじゅ〜" + (_level == 2 ? "\n初めて勝つと「月の使者の装束」と称号「月の使者を退けし者」" : _level == 3 ? "\n初めて勝つと「天の羽衣」と称号「月の覇者」。本当に強い" : "");
                    _record.text = d != null ? $"VS 月の使者　{d.moonWins} 勝 {d.moonLosses} 敗" + (d.moonBest >= 0 ? $"　最高 {Sengoku.MoonLevels[d.moonBest]}" : "") + (d.title != "" ? $"　称号「{d.title}」" : "") : "";
                    break;
            }
            _record.text += $"{(_record.text != "" ? "\n" : "")}いまのふじゅ〜　{Mathf.Max(0, Fuju.Last):N0}";
        }

        static SaveData Data => GameSession.Instance != null ? GameSession.Instance.Data : null;
        public static bool HardCleared => Data != null && Data.owned.Contains(Catalog.KitsuneKigurumi);

        /// <summary>島でハンマーのジェットが使えるか（KASSEN の「つよい」に勝った。前に SETSUNA の「つよい」に勝った人も）。</summary>
        public static bool JetUnlocked => Data != null && (Data.hammerJet || HardCleared);

        const string JetMsg = "かぐやのハンマーの力を手に入れました！ 島で Q（VR は右グリップ）を長押しすると、空を飛べます";

        /// <summary>「つよい」に勝ったら、ハンマーのジェットを解放する（SETSUNA）。初めてなら説明を返す。</summary>
        static string UnlockJet(SaveData d, int level)
        {
            if (level != 2 || d.hammerJet) return "";
            bool first = !JetUnlocked;
            d.hammerJet = true;
            IslandMove.Unlock(d, 1);
            return first ? "\n" + JetMsg : "";
        }

        /// <summary>SENGOKU の「つよい」に勝ったら、勝ったときに持っていた武器の移動わざを島で使えるようにする（2026-11-24）。</summary>
        static string UnlockMove(SaveData d, int level, int weapon)
        {
            if (level != 2 || weapon < 0) return "";
            bool had = d.moves.Contains(weapon) || (weapon == 1 && d.hammerJet);
            if (weapon == 1) d.hammerJet = true;
            IslandMove.Unlock(d, weapon);
            if (had) return "";
            d.moveSel = weapon; // 新しく手に入れたものを使う
            return $"\n{Sengoku.Weapons[weapon].name}の移動わざ「{IslandMove.Names[weapon]}」を島で使えるようになりました！（Q／VR は右グリップ。設定の「島の移動わざ」で切りかえ）";
        }

        /// <summary>島で使える移動わざの一覧（入口の板の記録用）。</summary>
        static string MovesText(SaveData d)
        {
            var list = new List<string>();
            for (int i = 0; i < 6; i++) if (IslandMove.Has(d, i)) list.Add(Sengoku.Weapons[i].name);
            return list.Count == 0 ? "まだなし" : string.Join("・", list);
        }

        void StartSetsuna()
        {
            CloseMenu();
            switch (_mode)
            {
                case 1: BeginSengoku(true, _level); break;
                case 2: BeginSengoku(false, _level); break;
                case 3: BeginMoon(_level); break;
                default: BeginMatch(Random.Range(0, SetsunaStyles.Cpu.Length), _level, -1); break; // 相手と舞台はおまかせ
            }
        }

        // ───────── 試合の場面へ（島は止めて隠す）─────────

        readonly List<GameObject> _hidden = new List<GameObject>();
        Scene _scene;
        CameraClearFlags _clear;
        float _fov;
        OrbitCamera _orbit;

        public static void BeginMatch(int opp, int level, int stage = -1)
        {
            if (I == null || InMatch) return;
            I.HideIsland();
            InMatch = true;
            Setsuna.Begin(I._scene, opp, level, stage);
        }

        /// <summary>SENGOKU（いまは練習場）をはじめる。</summary>
        public static void BeginSengoku(bool match = false, int level = 1, int theme = -1)
        {
            if (I == null || InMatch) return;
            I.HideIsland();
            InMatch = true;
            Sengoku.Begin(I._scene, match, level, theme);
        }

        /// <summary>SENGOKU の試合の結果を記録して、ふじゅ〜を渡す。</summary>
        public static string RewardSengoku(bool win, int level, int weapon = -1)
        {
            var d = Data;
            if (d == null) return "";
            if (!win) { d.sengokuLosses++; GameSession.Instance.SaveItems(); return "ふじゅ〜はもらえませんでした"; }
            d.sengokuWins++;
            int amt = SengokuRewards[Mathf.Clamp(level, 0, 2)];
            string jet = UnlockMove(d, level, weapon);
            Fuju.Earn(amt);
            return $"＋{amt:N0} ふじゅ〜" + jet;
        }

        /// <summary>VS 月の使者をはじめる（level：0〜3）。</summary>
        public static void BeginMoon(int level)
        {
            if (I == null || InMatch) return;
            I.HideIsland();
            InMatch = true;
            Sengoku.Begin(I._scene, false, level, -1, true);
        }

        /// <summary>VS 月の使者の結果を記録して、ごほうびを渡す。上の2つの強さに初めて勝つと、服と称号。</summary>
        public static string RewardMoon(bool win, int level)
        {
            var d = Data;
            if (d == null) return "";
            if (!win) { d.moonLosses++; GameSession.Instance.SaveItems(); return "ふじゅ〜はもらえませんでした"; }
            d.moonWins++;
            level = Mathf.Clamp(level, 0, 3);
            int amt = MoonRewards[level];
            string msg = $"＋{amt:N0} ふじゅ〜";
            if (level > d.moonBest) d.moonBest = level;
            if (level == 2 && !d.owned.Contains(Catalog.MoonEnvoy))
            {
                d.owned.Add(Catalog.MoonEnvoy);
                msg += "\n「月の使者の装束」を手に入れました！（C の着がえで着られます）";
            }
            if (level == 3 && !d.owned.Contains(Catalog.HagoromoRobe))
            {
                d.owned.Add(Catalog.HagoromoRobe);
                if (!d.owned.Contains(Catalog.MoonEnvoy)) d.owned.Add(Catalog.MoonEnvoy);
                msg += "\n「天の羽衣」と「月の使者の装束」を手に入れました！（C の着がえで着られます）";
            }
            string title = level == 3 ? "月の覇者" : level == 2 ? "月の使者を退けし者" : "";
            if (title != "" && d.title != "月の覇者" && d.title != title) { d.title = title; msg += $"\n称号「{title}」を手に入れました！"; }
            Fuju.Earn(amt); // ここで保存もする
            return msg;
        }

        void HideIsland()
        {
            var island = SceneManager.GetActiveScene();
            var cam = Camera.main;
            _orbit = cam != null ? cam.GetComponent<OrbitCamera>() : null;
            if (_orbit != null) _orbit.enabled = false;
            _fov = cam != null ? cam.fieldOfView : 58f;
            _hidden.Clear();
            foreach (var g in island.GetRootGameObjects())
            {
                if (!g.activeSelf || g == gameObject) continue;
                if (cam != null && cam.transform.root == g.transform) continue;
                if (g.GetComponentInChildren<GameSession>(true) != null || g.GetComponentInChildren<Sfx>(true) != null) continue;
                if (g.GetComponentInChildren<RealTimeSky>(true) != null) continue;       // 空と太陽・月の光は残す
                bool keep = false;
                foreach (var v in g.GetComponentsInChildren<Volume>(true)) if (v.isGlobal) keep = true; // 光のにじみ（ポストプロセス）も残す
                foreach (var l in g.GetComponentsInChildren<Light>(true)) if (l.type == LightType.Directional) keep = true; // 太陽と月
                if (keep) continue;
                g.SetActive(false);
                _hidden.Add(g);
            }
            if (_gate != null) _gate.gameObject.SetActive(false);
            _scene = SceneManager.CreateScene("KASSEN_SETSUNA_" + Time.frameCount);
        }

        /// <summary>試合を終えて島へもどる。</summary>
        public static void EndMatch()
        {
            if (I == null || !InMatch) return;
            InMatch = false;
            Time.timeScale = 1f;
            foreach (var g in I._hidden) if (g != null) g.SetActive(true);
            I._hidden.Clear();
            if (I._gate != null) I._gate.gameObject.SetActive(true);
            if (I._scene.IsValid()) SceneManager.UnloadSceneAsync(I._scene);
            var cam = Camera.main;
            if (cam != null) cam.fieldOfView = I._fov;
            if (I._orbit != null) { I._orbit.enabled = true; I._orbit.Snap(); }
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
        }

        /// <summary>確認用（--tour）：次の場所へ行く前に、入口の板と試合を片づける。</summary>
        public static void ResetForTour()
        {
            if (I == null) return;
            I.CloseMenu();
            if (Setsuna.I != null) Destroy(Setsuna.I.gameObject);
            if (Sengoku.I != null) Destroy(Sengoku.I.gameObject);
            EndMatch();
        }

        /// <summary>試合の結果を記録して、ごほうびを渡す。もらったものの説明を返す。</summary>
        public static string Reward(bool win, int level)
        {
            var d = Data;
            if (d == null) return "";
            if (!win) { d.setsunaLosses++; GameSession.Instance.SaveItems(); return "ふじゅ〜はもらえませんでした"; }
            d.setsunaWins++;
            int amt = Rewards[Mathf.Clamp(level, 0, 2)];
            string jet = UnlockJet(d, level); // 狐のきぐるみより先に見る（きぐるみを持っていると「前に解放ずみ」になるため）
            string msg = $"＋{amt:N0} ふじゅ〜";
            if (level == 2 && !d.owned.Contains(Catalog.KitsuneKigurumi))
            {
                d.owned.Add(Catalog.KitsuneKigurumi);
                msg += "\n「狐のきぐるみ」を手に入れました！（C の着がえで着られます）";
            }
            Fuju.Earn(amt); // ここで保存もする
            return msg + jet;
        }
    }
}
