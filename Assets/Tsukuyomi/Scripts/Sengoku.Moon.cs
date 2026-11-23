using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Tsukuyomi
{
    /// <summary>
    /// VS 月の使者（2026-11-24 ユーザーの指示）。月の庭（宙に浮かぶ丸い石の舞台）で、ひとりで月の使者の群れと戦う。
    ///  ・自分の体は超強化：体力が多い・速い・よく跳ぶ・わざの準備が速い・与えるダメージ 2.2 倍
    ///  ・敵は昔話の妖怪を今風にした、ちょっと気味の悪いもの：スマホ河童・自販機の付喪神・配達天狗・イヤホンのろくろ首・ネオン提灯、大将は電脳がしゃどくろ
    ///  ・ウェーブは5段（数は画面に出さない）。段ごとに強くなり、最後は大将との戦い
    ///  ・敵の攻撃は、当たる場所を地面に赤く出してから来る（よけられる）。高く跳んでいれば、地面の攻撃は当たらない
    ///  ・強さは4段階（やさしい・ふつう・つよい・月の怒り）。上の2つに初めて勝つと、特別な服と称号
    /// </summary>
    public partial class Sengoku
    {
        bool _moon;
        public static readonly string[] MoonLevels = { "やさしい", "ふつう", "つよい", "月の怒り" };

        enum MoPhase { Intro, Fight, Break, Result }
        MoPhase _moPhase;
        int _moWave, _moLives, _moKills;
        float _moT, _moRespawnT, _moInvT, _moSpawnT, _moTime;
        bool _moDead;
        readonly List<int> _moQueue = new List<int>();
        const float ArenaR = 44f;
        static readonly Vector3 MoonSpawn = new Vector3(0, 0.3f, -18f);

        // 強さ（0 やさしい・1 ふつう・2 つよい・3 月の怒り）
        float LvHp => new[] { 0.55f, 1f, 1.7f, 3.0f }[_level];
        float LvDmg => new[] { 0.45f, 1f, 1.5f, 2.4f }[_level];
        float LvWarn => new[] { 1.35f, 1f, 0.8f, 0.6f }[_level];   // 予告の長さ
        float LvRate => new[] { 0.7f, 1f, 1.35f, 1.9f }[_level];   // 攻撃の多さ
        int LvExtra => new[] { 0, 1, 3, 5 }[_level];               // 敵の数の上乗せ
        int MoonLivesFor => new[] { 5, 3, 3, 2 }[_level];
        float MyMaxHp => new[] { 420f, 360f, 330f, 300f }[_level];
        int MaxAlive => 5 + LvExtra;

        /// <summary>月の使者モードの、自分の体の強化。</summary>
        float MoonSpeed => _moon ? 1.3f : 1f;
        float MoonCd => _moon ? 1.6f : 1f;
        float MoonJump => _moon ? 1.3f : 1f;

        // ───────── 敵 ─────────

        enum FoeKind { Kappa, Vending, Tengu, Rokuro, Lantern, Boss }

        class Foe
        {
            public FoeKind kind; public Transform tr, body, head, a, b; public SengokuTarget t;
            public float atkT, hoverY, phase, busyT, dieT = -1, speed; public Vector3 dashTo, home; public bool dashing;
            public int pattern;
        }
        readonly List<Foe> _foes = new List<Foe>();
        Foe _boss;

        // ───────── 予告（地面の赤い印）─────────

        class Warn
        {
            public bool rect; public Vector3 c, dir; public float r, len, t, max, dmg; public GameObject go; public RectTransform fill;
            public System.Action fire; public bool hitDone;
        }
        readonly List<Warn> _warns = new List<Warn>();

        // ───────── はじめる ─────────

        void MoonInit()
        {
            BuildMoonArena();
            _me = _rig.AddComponent<SengokuTarget>();
            _me.team = 1; _me.maxHp = _me.hp = MyMaxHp; _me.respawn = 0; _me.visual = false; _me.quiet = true; _me.label = "あなた";
            _me.onHit = (t, d, p) => { _hurt = Mathf.Min(1, _hurt + d / 60f); Kick(-1.5f); Vr.Buzz(false, 0.8f, 0.12f); };
            _me.onDown = t => MoonDown();
            _moLives = MoonLivesFor;
            BuildMoonHud();
            Teleport(MoonSpawn); _yaw = 0; _pitch = 6;
            _moWave = 0; _moPhase = MoPhase.Intro; _moT = 3.5f; _moTime = 0; _moKills = 0;
            MoonCenter("VS 月の使者", new Color(1f, 0.85f, 0.45f), 3f, $"{MoonLevels[_level]}　―　月から来るものを、すべて退けよ");
        }

        void MoonDown()
        {
            _moDead = true; _moLives--; _moRespawnT = 4f; EndAbilities();
            MoonCenter("やられた", Board.Vermilion, 2.5f, _moLives > 0 ? $"4秒で起き上がる（残り {_moLives}）" : "");
            if (_moLives <= 0) MoonEnd(false);
        }

        // ───────── 毎フレーム ─────────

        bool MoonPlay => _moon && !_moDead && (_moPhase == MoPhase.Fight || _moPhase == MoPhase.Break);

        void MoonTick(float dt)
        {
            _moInvT -= dt;
            if (_me != null) { _hp = _me.hp / _me.maxHp * 100f; _me.frontGuard = _w == 2 && _ride ? 0.7f : 0f; _me.facing = Forward; }
            _hurt = Mathf.Max(0, _hurt - dt * 1.5f);
            if (_hurtImg != null) _hurtImg.color = new Color(0.8f, 0.05f, 0.05f, _hurt * 0.35f);
            if (_moDead && _moPhase != MoPhase.Result)
            {
                _moRespawnT -= dt;
                if (_moRespawnT <= 0 && _moLives > 0)
                {
                    _moDead = false; _me.Revive(); _moInvT = 2.5f; Teleport(MoonSpawn);
                    MoonCenter("", Color.white, 0, "");
                }
            }
            // 落ちたら舞台へもどす（少し痛い）
            if (_rig.transform.position.y < -14f) { Teleport(MoonSpawn); if (!_moDead) _me.Hit(25f, _rig.transform.position, Vector3.up); }
            if (_moPhase != MoPhase.Result) _moTime += dt;

            switch (_moPhase)
            {
                case MoPhase.Intro:
                    _moT -= dt;
                    if (_moT <= 0) NextWave();
                    break;
                case MoPhase.Fight:
                    // 少しずつ出てくる
                    _moSpawnT -= dt;
                    int alive = 0; foreach (var f in _foes) if (f.dieT < 0 && f.kind != FoeKind.Boss) alive++;
                    if (_moQueue.Count > 0 && _moSpawnT <= 0 && alive < MaxAlive)
                    {
                        SpawnFoe((FoeKind)_moQueue[0], RandomEdge()); _moQueue.RemoveAt(0); _moSpawnT = 0.9f;
                    }
                    bool bossAlive = _boss != null && _boss.dieT < 0;
                    if (_moQueue.Count == 0 && alive == 0 && !bossAlive)
                    {
                        if (_moWave >= 5) { MoonEnd(true); break; }
                        _moPhase = MoPhase.Break; _moT = 4f;
                        // ひと息：体力を少しもどす
                        if (!_moDead) _me.hp = Mathf.Min(_me.maxHp, _me.hp + _me.maxHp * 0.3f);
                        MoonCenter("", Color.white, 0, _moWave == 4 ? "……なにか、大きなものが来る" : _moWave >= 2 ? "空気が、重くなった……" : "……まだ、来る");
                        _moSubT = 3.5f;
                    }
                    break;
                case MoPhase.Break:
                    _moT -= dt;
                    if (_moT <= 0) NextWave();
                    break;
            }
            FoesTick(dt);
            WarnsTick(dt);
            CansTick(dt);
            MoonHudTick(dt);
        }

        void NextWave()
        {
            _moWave++;
            _moPhase = MoPhase.Fight;
            _moQueue.Clear();
            void Add(FoeKind k, int n) { for (int i = 0; i < n; i++) _moQueue.Add((int)k); }
            int x = LvExtra;
            switch (_moWave)
            {
                case 1: Add(FoeKind.Kappa, 5 + x); break;
                case 2: Add(FoeKind.Kappa, 4 + x / 2); Add(FoeKind.Vending, 2 + x / 3); Add(FoeKind.Lantern, 2 + x / 2); break;
                case 3: Add(FoeKind.Tengu, 3 + x / 2); Add(FoeKind.Vending, 2); Add(FoeKind.Lantern, 3 + x / 2); Add(FoeKind.Kappa, 2 + x / 3); break;
                case 4: Add(FoeKind.Rokuro, 2 + x / 3); Add(FoeKind.Tengu, 3 + x / 3); Add(FoeKind.Vending, 2 + x / 3); Add(FoeKind.Kappa, 3 + x / 2); Add(FoeKind.Lantern, 2 + x / 2); break;
                default: SpawnFoe(FoeKind.Boss, new Vector3(0, 0, 30f)); break;
            }
            // 順番をまぜる（同じ種類ばかり続かないように）
            for (int i = _moQueue.Count - 1; i > 0; i--) { int j = Random.Range(0, i + 1); (_moQueue[i], _moQueue[j]) = (_moQueue[j], _moQueue[i]); }
            _moSpawnT = 0.5f;
            if (_moWave == 5) MoonCenter("電脳がしゃどくろ", Board.Vermilion, 3f, "月の使者の大将");
            if (Ts.ShotMode || Vr.On) Debug.Log($"[SENGOKU] 月の使者 ウェーブ {_moWave}（{MoonLevels[_level]}） 敵 {_moQueue.Count}");
        }

        Vector3 RandomEdge()
        {
            // 自分から遠い側のふちから
            var me = _rig.transform.position; me.y = 0;
            for (int k = 0; k < 8; k++)
            {
                float a = Random.value * Mathf.PI * 2;
                var p = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (ArenaR - 6f);
                if (Vector3.Distance(p, me) > 22f) return p;
            }
            return -me.normalized * (ArenaR - 6f);
        }

        // ───────── 終わり ─────────

        void MoonEnd(bool win)
        {
            if (_moPhase == MoPhase.Result) return;
            _moPhase = MoPhase.Result;
            foreach (var w in _warns) if (w.go) Destroy(w.go);
            _warns.Clear();
            string got = Ts.ShotMode ? "（確認用：ごほうびなし）" : Kassen.RewardMoon(win, _level);
            ShowMoonResult(win, got);
        }

        Board _moResB; Text _moResTitle, _moResMsg; Button _moAgain, _moLeave; float _moResAt;

        void ShowMoonResult(bool win, string got)
        {
            if (_moResB == null)
            {
                const float w = 980, h = 600;
                _moResB = Board.Create("月の使者の結果", new Vector2(w, h), 50);
                _moResB.worldOffset = new Vector3(0, 0, 1.3f); _moResB.Apply();
                var r = _moResB.root;
                Board.Frame(r, new Rect(0, 0, w, h));
                _moResTitle = Board.Display(r, new Rect(0, 36, w, 150), "", 120, Board.Teal);
                _moResMsg = Board.Label(r, new Rect(60, 200, w - 120, 220), "", 26, Color.white, TextAnchor.MiddleCenter);
                Board.NameTag(r, new Rect(w - 110, 60, 50, 220), "月の使者", Board.Gold, true, 28);
                _moAgain = Board.ButtonNode(r, new Rect(w / 2 - 330, h - 130, 300, 70), "もう一度", 28, MoonAgain);
                _moLeave = Board.ButtonNode(r, new Rect(w / 2 + 30, h - 130, 300, 70), "島へもどる", 28, () => { Hud.Toast(_moResTitle.text == "勝利" ? "月の使者を退けました" : "VS 月の使者：また挑戦してね"); Leave(); });
            }
            _moResTitle.font = Ts.Font; _moResTitle.text = win ? "勝利" : "敗北"; _moResTitle.color = win ? new Color(1f, 0.85f, 0.45f) : Board.Vermilion;
            int m = Mathf.FloorToInt(_moTime / 60f), s = Mathf.FloorToInt(_moTime % 60f);
            _moResMsg.text = $"{MoonLevels[_level]}　倒した数 {_moKills}　時間 {m}:{s:00}\n{got}";
            _moResB.Alpha = 1; _moResAt = Time.unscaledTime;
            Pad.SetLabel(_moAgain, Pad.Label("もう一度", Pad.OkKey));
            Pad.SetLabel(_moLeave, Pad.Label("島へもどる", Pad.BackKey));
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
        }

        bool MoonResultKeys()
        {
            if (!_moon || _moPhase != MoPhase.Result || _moResB == null || _moResB.Alpha <= 0 || Ts.ShotMode) return false;
            if (Time.unscaledTime - _moResAt < 1f) return false;
            if (Pad.Ok) { MoonAgain(); return true; }
            if (Pad.Back) { Hud.Toast(_moResTitle.text == "勝利" ? "月の使者を退けました" : "VS 月の使者：また挑戦してね"); Leave(); return true; }
            return false;
        }

        void MoonAgain()
        {
            if (_moResB != null) _moResB.Alpha = 0;
            foreach (var f in _foes) if (f.tr) Destroy(f.tr.gameObject);
            _foes.Clear(); _boss = null;
            foreach (var w in _warns) if (w.go) Destroy(w.go);
            _warns.Clear();
            _me.maxHp = MyMaxHp; _me.Revive(); _moDead = false; _moLives = MoonLivesFor; _moInvT = 0;
            Teleport(MoonSpawn); _yaw = 0; _pitch = 6;
            _moWave = 0; _moPhase = MoPhase.Intro; _moT = 3f; _moTime = 0; _moKills = 0;
            MoonCenter("VS 月の使者", new Color(1f, 0.85f, 0.45f), 2.5f, MoonLevels[_level]);
        }

        // ───────── 月の庭（舞台）─────────

        static readonly Color MStone = new(0.32f, 0.34f, 0.42f), MStone2 = new(0.22f, 0.23f, 0.3f), MGold = new(1f, 0.82f, 0.42f), MBlue = new(0.45f, 0.75f, 1f);

        void BuildMoonArena()
        {
            _map = new GameObject("月の庭").transform;
            _map.SetParent(transform, false);
            // 丸い石の舞台（宙に浮かぶ）。円柱の当たりは形どおり（Block が MeshCollider にする）
            Block(PrimitiveType.Cylinder, _map, new Vector3(0, -0.5f, 0), new Vector3(ArenaR * 2, 0.5f, ArenaR * 2), MStone);
            Block(PrimitiveType.Cylinder, _map, new Vector3(0, -3.5f, 0), new Vector3(ArenaR * 1.7f, 2.5f, ArenaR * 1.7f), MStone2);
            Block(PrimitiveType.Cylinder, _map, new Vector3(0, -8f, 0), new Vector3(ArenaR * 1.0f, 2.5f, ArenaR * 1.0f), MStone2 * 0.8f);
            // 床の模様：同心円の光る線
            foreach (float rr in new[] { 8f, 20f, 32f, ArenaR - 0.6f })
            {
                int n = Mathf.RoundToInt(rr * 2.2f);
                for (int i = 0; i < n; i++)
                {
                    float a = i / (float)n * Mathf.PI * 2;
                    Block(PrimitiveType.Cube, _map, new Vector3(Mathf.Cos(a) * rr, 0.02f, Mathf.Sin(a) * rr), new Vector3(rr * 2 * Mathf.PI / n * 0.8f, 0.03f, 0.12f), rr > 40 ? MGold : MBlue, false, new Vector3(0, -a * Mathf.Rad2Deg + 90, 0), true);
                }
            }
            // ふちの灯籠の柱（高さ14m。ワイヤーの引っかけ場所）
            for (int i = 0; i < 8; i++)
            {
                float a = (i + 0.5f) / 8f * Mathf.PI * 2;
                var p = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (ArenaR - 2.5f);
                Block(PrimitiveType.Cube, _map, p + Vector3.up * 7f, new Vector3(1.4f, 14f, 1.4f), MStone2);
                Block(PrimitiveType.Cube, _map, p + Vector3.up * 14.4f, new Vector3(2.6f, 0.5f, 2.6f), MStone);
                Block(PrimitiveType.Cube, _map, p + Vector3.up * 15.2f, new Vector3(1.6f, 1.1f, 1.6f), MGold, false, null, true);
                Block(PrimitiveType.Cube, _map, p + Vector3.up * 16.1f, new Vector3(2.8f, 0.4f, 2.8f), MStone2);
            }
            // 4つの鳥居（隠れる場所・ワイヤーの引っかけ場所）
            for (int i = 0; i < 4; i++)
            {
                float a = i / 4f * Mathf.PI * 2 + Mathf.PI / 4;
                var c = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 22f;
                var side = new Vector3(-Mathf.Sin(a), 0, Mathf.Cos(a));
                float yaw = Mathf.Atan2(side.x, side.z) * Mathf.Rad2Deg + 90f;
                foreach (float s in new[] { -1f, 1f }) Block(PrimitiveType.Cylinder, _map, c + side * (s * 2.6f) + Vector3.up * 3.5f, new Vector3(0.6f, 3.5f, 0.6f), new Color(0.85f, 0.85f, 0.95f));
                Block(PrimitiveType.Cube, _map, c + Vector3.up * 7.2f, new Vector3(7.6f, 0.45f, 0.6f), new Color(0.85f, 0.85f, 0.95f), true, new Vector3(0, yaw, 0));
                Block(PrimitiveType.Cube, _map, c + Vector3.up * 6.1f, new Vector3(6.2f, 0.3f, 0.4f), new Color(0.85f, 0.85f, 0.95f), true, new Vector3(0, yaw, 0));
            }
            // 夜空（内側を向けた大きな球。裏返すために大きさをマイナスに）と星
            Block(PrimitiveType.Sphere, _map, Vector3.zero, Vector3.one * -640f, new Color(0.02f, 0.03f, 0.09f), false); // 光る素材は足し算なので暗い色が見えない → ふつうの素材
            var rs = new System.Random(7);
            for (int i = 0; i < 160; i++)
            {
                var d = new Vector3((float)rs.NextDouble() * 2 - 1, (float)rs.NextDouble() * 0.9f + 0.05f, (float)rs.NextDouble() * 2 - 1).normalized;
                Block(PrimitiveType.Cube, _map, d * 295f, Vector3.one * (0.8f + (float)rs.NextDouble() * 1.6f), new Color(0.85f, 0.9f, 1f), false, null, true);
            }
            // 空の大きな月
            Block(PrimitiveType.Sphere, _map, new Vector3(0, 70, 220), Vector3.one * 90f, new Color(1f, 0.95f, 0.8f), false, null, true);
            // 光
            var moon = new GameObject("月の光").AddComponent<Light>();
            moon.transform.SetParent(_map, false); moon.transform.rotation = Quaternion.Euler(40, 180, 0);
            moon.type = LightType.Directional; moon.intensity = 1.1f; moon.color = new Color(0.78f, 0.85f, 1f); moon.shadows = LightShadows.None;
            var fill = new GameObject("舞台の灯り").AddComponent<Light>();
            fill.transform.SetParent(_map, false); fill.transform.localPosition = new Vector3(0, 20, 0);
            fill.type = LightType.Point; fill.range = 90; fill.intensity = 1.2f; fill.color = new Color(1f, 0.85f, 0.7f);
            Physics.SyncTransforms();
        }

        // ───────── 敵を作る ─────────

        static readonly Color KGreen = new(0.32f, 0.55f, 0.36f), KSkin = new(0.92f, 0.88f, 0.84f), KRed = new(0.8f, 0.18f, 0.16f), KBlack = new(0.08f, 0.08f, 0.1f),
            KBox = new(0.62f, 0.46f, 0.3f), KNeon = new(1f, 0.3f, 0.8f), KCyan = new(0.4f, 1f, 1f);

        Foe SpawnFoe(FoeKind k, Vector3 at)
        {
            var f = new Foe { kind = k };
            var root = new GameObject(k.ToString()).transform; root.SetParent(transform, false);
            root.position = at; f.tr = root;
            var body = new GameObject("体").transform; body.SetParent(root, false); f.body = body;
            float hp = 100;
            switch (k)
            {
                case FoeKind.Kappa: // スマホ河童：前かがみで、光るスマホをのぞきこんだまま近づいてくる
                    hp = 110; f.speed = 5.2f;
                    Block(PrimitiveType.Capsule, body, new Vector3(0, 0.85f, 0), new Vector3(0.75f, 0.6f, 0.65f), KGreen, true, new Vector3(20, 0, 0));
                    Block(PrimitiveType.Sphere, body, new Vector3(0, 0.95f, -0.32f), new Vector3(0.8f, 0.9f, 0.4f), new Color(0.25f, 0.35f, 0.2f)); // 甲羅
                    f.head = Block(PrimitiveType.Sphere, body, new Vector3(0, 1.55f, 0.2f), Vector3.one * 0.62f, KGreen).transform;
                    Block(PrimitiveType.Cylinder, f.head, new Vector3(0, 0.48f, 0), new Vector3(0.75f, 0.03f, 0.75f), new Color(0.9f, 0.92f, 0.95f), false); // 皿
                    Block(PrimitiveType.Cube, f.head, new Vector3(0, -0.12f, 0.5f), new Vector3(0.35f, 0.14f, 0.3f), new Color(0.95f, 0.8f, 0.25f), false); // くちばし
                    foreach (float s in new[] { -1f, 1f }) { Block(PrimitiveType.Sphere, f.head, new Vector3(s * 0.2f, 0.12f, 0.4f), Vector3.one * 0.26f, Color.white, false); Block(PrimitiveType.Sphere, f.head, new Vector3(s * 0.2f, 0.06f, 0.52f), Vector3.one * 0.09f, KBlack, false); }
                    f.a = Block(PrimitiveType.Cube, body, new Vector3(0, 1.15f, 0.55f), new Vector3(0.28f, 0.45f, 0.04f), KCyan, false, new Vector3(-50, 0, 0), true).transform; // スマホ
                    break;
                case FoeKind.Vending: // 自販機の付喪神：ひとつ目で、細い足でよたよた歩く。缶を投げてくる
                    hp = 240; f.speed = 2.4f;
                    Block(PrimitiveType.Cube, body, new Vector3(0, 1.9f, 0), new Vector3(1.3f, 2.1f, 0.9f), new Color(0.85f, 0.15f, 0.2f));
                    Block(PrimitiveType.Cube, body, new Vector3(0, 2.15f, 0.46f), new Vector3(1.05f, 1.0f, 0.03f), new Color(0.75f, 0.95f, 1f), false, null, true); // 光る見本の窓
                    for (int i = 0; i < 6; i++) Block(PrimitiveType.Cylinder, body, new Vector3(-0.38f + (i % 3) * 0.38f, 2.45f - (i / 3) * 0.45f, 0.5f), new Vector3(0.18f, 0.14f, 0.18f), Color.HSVToRGB(i / 6f, 0.7f, 0.9f), false);
                    f.head = Block(PrimitiveType.Sphere, body, new Vector3(0, 3.25f, 0.1f), new Vector3(0.9f, 0.7f, 0.7f), KSkin).transform; // 大きなひとつ目
                    Block(PrimitiveType.Sphere, f.head, new Vector3(0, 0, 0.42f), new Vector3(0.45f, 0.55f, 0.2f), KRed, false, null, true);
                    foreach (float s in new[] { -1f, 1f }) Block(PrimitiveType.Cube, body, new Vector3(s * 0.4f, 0.42f, 0), new Vector3(0.1f, 0.85f, 0.1f), KBlack, false);
                    break;
                case FoeKind.Tengu: // 配達天狗：段ボールを背負って、空から急降下してくる
                    hp = 140; f.speed = 7f; f.hoverY = 5.5f;
                    Block(PrimitiveType.Capsule, body, new Vector3(0, 0, 0), new Vector3(0.6f, 0.55f, 0.5f), new Color(0.2f, 0.25f, 0.4f));
                    f.head = Block(PrimitiveType.Sphere, body, new Vector3(0, 0.75f, 0), Vector3.one * 0.55f, KRed).transform;
                    Block(PrimitiveType.Cylinder, f.head, new Vector3(0, 0, 0.55f), new Vector3(0.11f, 0.45f, 0.11f), KRed, false, new Vector3(80, 0, 0)); // 長い鼻
                    foreach (float s in new[] { -1f, 1f }) Block(PrimitiveType.Sphere, f.head, new Vector3(s * 0.15f, 0.1f, 0.4f), Vector3.one * 0.1f, new Color(1f, 0.9f, 0.3f), false, null, true);
                    Block(PrimitiveType.Cube, body, new Vector3(0, 0.15f, -0.5f), new Vector3(0.8f, 0.7f, 0.55f), KBox, true); // 段ボール
                    Block(PrimitiveType.Cube, body, new Vector3(0, 0.15f, -0.78f), new Vector3(0.4f, 0.2f, 0.02f), KCyan, false, null, true);
                    f.a = new GameObject("左の羽").transform; f.a.SetParent(body, false); f.a.localPosition = new Vector3(-0.35f, 0.35f, -0.2f);
                    f.b = new GameObject("右の羽").transform; f.b.SetParent(body, false); f.b.localPosition = new Vector3(0.35f, 0.35f, -0.2f);
                    Block(PrimitiveType.Cube, f.a, new Vector3(-0.9f, 0, 0), new Vector3(1.8f, 0.06f, 0.8f), KBlack, false);
                    Block(PrimitiveType.Cube, f.b, new Vector3(0.9f, 0, 0), new Vector3(1.8f, 0.06f, 0.8f), KBlack, false);
                    break;
                case FoeKind.Rokuro: // イヤホンのろくろ首：首がのびて、長い線を薙ぎはらう
                    hp = 230; f.speed = 3f;
                    Block(PrimitiveType.Capsule, body, new Vector3(0, 1.0f, 0), new Vector3(0.55f, 1.0f, 0.4f), new Color(0.15f, 0.15f, 0.2f)); // 黒いパーカー
                    f.a = new GameObject("首").transform; f.a.SetParent(body, false); f.a.localPosition = new Vector3(0, 1.9f, 0);
                    for (int i = 0; i < 8; i++) Block(PrimitiveType.Sphere, f.a, new Vector3(0, 0, i * 0.3f), Vector3.one * 0.2f, KSkin, false);
                    f.head = Block(PrimitiveType.Sphere, f.a, new Vector3(0, 0.1f, 2.4f), new Vector3(0.5f, 0.6f, 0.5f), KSkin).transform;
                    Block(PrimitiveType.Cube, f.head, new Vector3(0, 0.25f, 0), new Vector3(1.05f, 0.6f, 0.9f), KBlack, false); // 長い黒髪
                    foreach (float s in new[] { -1f, 1f }) { Block(PrimitiveType.Sphere, f.head, new Vector3(s * 0.48f, 0, 0), Vector3.one * 0.22f, Color.white, false); Block(PrimitiveType.Sphere, f.head, new Vector3(s * 0.16f, 0.05f, 0.45f), Vector3.one * 0.08f, KRed, false, null, true); }
                    break;
                case FoeKind.Lantern: // ネオン提灯：舌をたらして飛んでくる。近くで光って破裂する
                    hp = 60; f.speed = 8.5f; f.hoverY = 1.6f;
                    f.head = Block(PrimitiveType.Cylinder, body, Vector3.zero, new Vector3(0.9f, 0.6f, 0.9f), KNeon, true, null, true).transform;
                    foreach (float s in new[] { -0.55f, 0.55f }) Block(PrimitiveType.Cylinder, body, new Vector3(0, s, 0), new Vector3(0.6f, 0.06f, 0.6f), KBlack, false);
                    Block(PrimitiveType.Sphere, body, new Vector3(0, 0.15f, 0.42f), new Vector3(0.35f, 0.3f, 0.1f), Color.white, false);
                    Block(PrimitiveType.Sphere, body, new Vector3(0, 0.15f, 0.47f), new Vector3(0.12f, 0.12f, 0.05f), KBlack, false);
                    f.a = Block(PrimitiveType.Cube, body, new Vector3(0, -0.4f, 0.47f), new Vector3(0.16f, 0.7f, 0.04f), KRed, false).transform; // 舌
                    break;
                case FoeKind.Boss: // 電脳がしゃどくろ：大きな頭蓋骨と、ふたつの手。目が赤く光り、ときどき形がずれる
                    hp = 3600; f.speed = 2f; f.hoverY = 4.8f;
                    f.head = Block(PrimitiveType.Sphere, body, Vector3.zero, new Vector3(5.2f, 5.6f, 5.4f), new Color(0.9f, 0.9f, 0.86f)).transform;
                    Block(PrimitiveType.Cube, body, new Vector3(0, -2.6f, 0.9f), new Vector3(3.4f, 1.3f, 2.6f), new Color(0.85f, 0.85f, 0.8f)); // あご
                    for (int i = 0; i < 6; i++) Block(PrimitiveType.Cube, body, new Vector3(-1.25f + i * 0.5f, -2f, 2.2f), new Vector3(0.35f, 0.55f, 0.2f), Color.white, false); // 歯
                    foreach (float s in new[] { -1f, 1f })
                    {
                        Block(PrimitiveType.Sphere, body, new Vector3(s * 1.15f, 0.4f, 2.25f), new Vector3(1.3f, 1.4f, 0.8f), KBlack, false);
                        Block(PrimitiveType.Sphere, body, new Vector3(s * 1.15f, 0.4f, 2.6f), Vector3.one * 0.45f, KRed, false, null, true);
                    }
                    Block(PrimitiveType.Cube, body, new Vector3(0, -0.8f, 2.55f), new Vector3(0.5f, 0.7f, 0.3f), KBlack, false); // 鼻の穴
                    // ずれて見える光の線（電脳っぽさ）
                    for (int i = 0; i < 5; i++) Block(PrimitiveType.Cube, body, new Vector3(Random.Range(-2f, 2f), Random.Range(-2f, 2.5f), 2.5f), new Vector3(Random.Range(0.8f, 2.4f), 0.06f, 0.05f), KCyan, false, null, true);
                    f.a = new GameObject("左手").transform; f.a.SetParent(root, false); f.a.localPosition = new Vector3(-7, 2, 3);
                    f.b = new GameObject("右手").transform; f.b.SetParent(root, false); f.b.localPosition = new Vector3(7, 2, 3);
                    foreach (var hnd in new[] { f.a, f.b })
                    {
                        Block(PrimitiveType.Cube, hnd, Vector3.zero, new Vector3(2.2f, 0.6f, 2.4f), new Color(0.88f, 0.88f, 0.84f));
                        for (int i = 0; i < 4; i++) Block(PrimitiveType.Cube, hnd, new Vector3(-0.8f + i * 0.53f, -0.1f, 1.8f), new Vector3(0.28f, 0.3f, 1.4f), new Color(0.88f, 0.88f, 0.84f), false);
                    }
                    _boss = f;
                    break;
            }
            f.home = at;
            f.t = root.gameObject.AddComponent<SengokuTarget>();
            f.t.team = 2; f.t.maxHp = f.t.hp = hp * LvHp; f.t.respawn = 0; f.t.visual = false; f.t.label = k == FoeKind.Boss ? "がしゃどくろ" : "月の使者"; // visual は使わない（向きは FoesTick が決める。visual だと SengokuTarget が向きを上書きする）
            f.t.takeMul = 2.2f; // 自分の攻撃は超強化
            var ff = f;
            f.t.onDown = t => FoeDown(ff);
            f.atkT = Random.Range(1.5f, 3f) / LvRate;
            f.phase = Random.value * 10f;
            var y = f.hoverY > 0 ? f.hoverY : 0f;
            root.position = new Vector3(at.x, y, at.z);
            // 出てくる光
            Sparks(root.position + Vector3.up, new Color(0.7f, 0.9f, 1f), k == FoeKind.Boss ? 60 : 16);
            Boom(new Vector3(at.x, 0.2f, at.z), k == FoeKind.Boss ? 3f : 0.8f, new Color(0.6f, 0.85f, 1f));
            _foes.Add(f);
            return f;
        }

        void FoeDown(Foe f)
        {
            f.dieT = f.kind == FoeKind.Boss ? 2.5f : 0.7f;
            _moKills++;
            Sparks(f.tr.position + Vector3.up, new Color(0.75f, 0.9f, 1f), f.kind == FoeKind.Boss ? 80 : 20);
            if (f.kind == FoeKind.Boss) { Boom(f.tr.position, 4f, new Color(1f, 0.85f, 0.5f)); Play(_sBoom, 1f); }
            // その敵が出していた予告は消す
            for (int i = _warns.Count - 1; i >= 0; i--) if (_warns[i].fire != null && _warns[i].go != null && _warns[i].go.name.EndsWith(f.GetHashCode().ToString())) { Destroy(_warns[i].go); _warns.RemoveAt(i); }
        }

        // ───────── 敵の動き ─────────

        void FoesTick(float dt)
        {
            var me = _rig.transform.position;
            bool fight = _moPhase == MoPhase.Fight || _moPhase == MoPhase.Break;
            for (int i = _foes.Count - 1; i >= 0; i--)
            {
                var f = _foes[i];
                if (f.tr == null) { _foes.RemoveAt(i); continue; }
                if (f.dieT >= 0)
                {
                    f.dieT -= dt;
                    f.tr.localScale = Vector3.one * Mathf.Max(0.01f, f.kind == FoeKind.Boss ? f.dieT / 2.5f : f.dieT / 0.7f);
                    if (f.dieT <= 0) { Destroy(f.tr.gameObject); _foes.RemoveAt(i); if (f == _boss) _boss = null; }
                    continue;
                }
                f.phase += dt;
                var p = f.tr.position;
                var to = me - p; to.y = 0; float dist = to.magnitude; var dir = dist > 0.01f ? to / dist : Vector3.forward;
                // 向き（大将はゆっくり）
                if (!f.dashing) f.tr.rotation = Quaternion.Slerp(f.tr.rotation, Quaternion.LookRotation(dir), 1 - Mathf.Exp(-(f.kind == FoeKind.Boss ? 1.5f : 6f) * dt));
                f.busyT -= dt;
                if (f.dashing)
                {
                    // 突進・急降下：決まった所へまっすぐ
                    var d = f.dashTo - p; float step = (f.kind == FoeKind.Tengu ? 38f : 24f) * dt;
                    if (d.magnitude <= step) { f.tr.position = f.dashTo; f.dashing = false; }
                    else f.tr.position = p + d.normalized * step;
                    continue;
                }
                // 近づく・まわりこむ（ほかの敵と重ならない）
                float want = f.kind switch { FoeKind.Vending => 14f, FoeKind.Rokuro => 9f, FoeKind.Tengu => 7f, FoeKind.Boss => 24f, FoeKind.Lantern => 1.5f, _ => 3f };
                var move = Vector3.zero;
                if (fight && f.busyT <= 0)
                {
                    if (dist > want + 1f) move += dir;
                    else if (dist < want - 2f && f.kind != FoeKind.Lantern) move -= dir * 0.6f;
                    move += Vector3.Cross(Vector3.up, dir) * Mathf.Sin(f.phase * 0.7f + f.GetHashCode()) * 0.5f;
                    foreach (var o in _foes) if (o != f && o.dieT < 0) { var aw = p - o.tr.position; aw.y = 0; if (aw.magnitude < 2.5f && aw.magnitude > 0.01f) move += aw.normalized * (2.5f - aw.magnitude); }
                }
                float spd = f.speed * (_level >= 3 ? 1.25f : 1f);
                var np = p + Vector3.ClampMagnitude(move, 1f) * spd * dt;
                var flat = new Vector3(np.x, 0, np.z);
                if (flat.magnitude > ArenaR - 4f) flat = flat.normalized * (ArenaR - 4f);
                float y = f.hoverY > 0 ? f.hoverY + Mathf.Sin(f.phase * 2f) * (f.kind == FoeKind.Boss ? 0.6f : 0.3f) : 0f;
                f.tr.position = new Vector3(flat.x, Mathf.Lerp(p.y, y, 1 - Mathf.Exp(-4f * dt)), flat.z);
                Animate(f, dt, move.magnitude > 0.1f);
                // 攻撃
                if (fight && !_moDead)
                {
                    f.atkT -= dt;
                    if (f.atkT <= 0 && f.busyT <= 0) Attack(f, me, dist, dir);
                }
            }
        }

        void Animate(Foe f, float dt, bool moving)
        {
            float t = f.phase;
            switch (f.kind)
            {
                case FoeKind.Kappa: f.body.localPosition = new Vector3(0, moving ? Mathf.Abs(Mathf.Sin(t * 9f)) * 0.12f : 0, 0); if (f.head) f.head.localRotation = Quaternion.Euler(Mathf.Sin(t * 13f) * 6f, Mathf.Sin(t * 3.1f) * 25f, 0); break;
                case FoeKind.Vending: f.body.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(t * 5f) * (moving ? 6f : 2f)); break;
                case FoeKind.Tengu: if (f.a) { f.a.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(t * 14f) * 35f); f.b.localRotation = Quaternion.Euler(0, 0, -Mathf.Sin(t * 14f) * 35f); } break;
                case FoeKind.Rokuro: if (f.a && f.busyT <= 0) f.a.localRotation = Quaternion.Euler(Mathf.Sin(t * 1.7f) * 20f - 30f, Mathf.Sin(t * 1.1f) * 40f, 0); break;
                case FoeKind.Lantern: f.body.localRotation = Quaternion.Euler(0, t * 120f, Mathf.Sin(t * 6f) * 10f); if (f.a) f.a.localRotation = Quaternion.Euler(Mathf.Sin(t * 9f) * 25f, 0, 0); break;
                case FoeKind.Boss:
                    if (f.a && f.busyT <= 0)
                    {
                        f.a.localPosition = Vector3.Lerp(f.a.localPosition, new Vector3(-7, 2 + Mathf.Sin(t * 1.3f), 3), 1 - Mathf.Exp(-3f * dt));
                        f.b.localPosition = Vector3.Lerp(f.b.localPosition, new Vector3(7, 2 + Mathf.Cos(t * 1.3f), 3), 1 - Mathf.Exp(-3f * dt));
                    }
                    // ときどき形がずれる（電脳のちらつき）
                    f.body.localPosition = Random.value < 0.03f ? new Vector3(Random.Range(-0.3f, 0.3f), 0, 0) : Vector3.zero;
                    break;
            }
        }

        // ───────── 攻撃（予告してから）─────────

        void Attack(Foe f, Vector3 me, float dist, Vector3 dir)
        {
            float W = LvWarn, D = LvDmg;
            var g = new Vector3(me.x, 0, me.z);
            var fp = f.tr.position; var fg = new Vector3(fp.x, 0, fp.z);
            switch (f.kind)
            {
                case FoeKind.Kappa:
                    if (dist > 11f) { f.atkT = 0.5f; return; }
                    {
                        // 突進：自分のほうへのびる赤い帯 → その上を走りぬける
                        var end = fg + dir * 10f;
                        f.busyT = 0.9f * W + 0.5f;
                        WarnRect(f, fg, dir, 2.2f, 10f, 0.9f * W, 18f * D, () => { if (f.dieT < 0) { f.dashTo = new Vector3(end.x, f.tr.position.y, end.z); f.dashing = true; } });
                        f.atkT = Random.Range(2.2f, 3.4f) / LvRate;
                    }
                    break;
                case FoeKind.Vending:
                    {
                        // 缶を3つ投げる：自分の足もとと、その近く
                        f.busyT = 0.6f;
                        int n = _level >= 2 ? 4 : 3;
                        for (int i = 0; i < n; i++)
                        {
                            var c = i == 0 ? g : g + Quaternion.Euler(0, Random.Range(0f, 360f), 0) * Vector3.forward * Random.Range(2.5f, 5.5f);
                            WarnCircle(f, c, 2.3f, (1.3f + i * 0.15f) * W, 22f * D, null);
                            Can(fp + Vector3.up * 3.3f, c, (1.3f + i * 0.15f) * W);
                        }
                        f.atkT = Random.Range(3.2f, 4.5f) / LvRate;
                    }
                    break;
                case FoeKind.Tengu:
                    if (dist > 18f) { f.atkT = 0.5f; return; }
                    {
                        // 急降下：足もとの赤い丸 → そこへ落ちてくる
                        var c = g;
                        f.busyT = 1.1f * W + 0.8f;
                        WarnCircle(f, c, 3f, 1.1f * W, 26f * D, null);
                        f.dashTo = new Vector3(c.x, 0.3f, c.z);
                        Invoke2(1.1f * W - 0.15f, () => { if (f.dieT < 0) f.dashing = true; });
                        f.atkT = Random.Range(3f, 4.2f) / LvRate;
                    }
                    break;
                case FoeKind.Rokuro:
                    if (dist > 17f) { f.atkT = 0.5f; return; }
                    {
                        // 首を長くのばして、まっすぐ薙ぐ
                        f.busyT = 1.2f * W + 0.6f;
                        var d0 = dir;
                        if (f.a) f.a.localRotation = Quaternion.identity;
                        WarnRect(f, fg, d0, 2.6f, 17f, 1.2f * W, 28f * D, () => { if (f.dieT < 0 && f.a) StartCoroutineNeck(f); });
                        f.atkT = Random.Range(2.8f, 3.8f) / LvRate;
                    }
                    break;
                case FoeKind.Lantern:
                    if (dist > 3.5f) { f.atkT = 0.2f; return; }
                    {
                        // 近くで光って破裂する（自分も消える）
                        f.busyT = 99f;
                        WarnCircle(f, fg, 4.2f, 1.0f * W, 30f * D, () => { if (f.dieT < 0) { f.t.Hit(9999, f.tr.position, Vector3.up); } });
                        f.atkT = 99f;
                    }
                    break;
                case FoeKind.Boss:
                    BossAttack(f, g, dir);
                    break;
            }
        }

        void BossAttack(Foe f, Vector3 g, Vector3 dir)
        {
            float W = LvWarn, D = LvDmg;
            bool rage = f.t.hp < f.t.maxHp * 0.5f;
            float k = rage ? 0.85f : 1f;
            int pat = f.pattern++ % 5;
            if (rage && Random.value < 0.35f) pat = Random.Range(0, 5);
            var fp = f.tr.position; var fg = new Vector3(fp.x, 0, fp.z);
            switch (pat)
            {
                case 0: // 手でたたきつける：自分のところと、その左右
                    {
                        int n = rage ? 4 : 2;
                        for (int i = 0; i < n; i++)
                        {
                            var c = i == 0 ? g : g + Quaternion.Euler(0, Random.Range(0f, 360f), 0) * Vector3.forward * Random.Range(5f, 9f);
                            float t = (1.4f + i * 0.35f) * W * k;
                            WarnCircle(f, c, 5f, t, 40f * D, null);
                            var hnd = i % 2 == 0 ? f.a : f.b;
                            HandSlam(hnd, c, t);
                        }
                        f.busyT = 2f; f.atkT = (rage ? 2.6f : 3.4f) / LvRate;
                    }
                    break;
                case 1: // 目からの光線：自分へ向けた長い帯（2本目は少しずらして）
                    {
                        var d = dir;
                        WarnRect(f, fg, d, 3.4f, 80f, 1.3f * W * k, 45f * D, () => Beam(fg, d));
                        if (rage) { var d2 = Quaternion.Euler(0, Random.value < 0.5f ? 18f : -18f, 0) * d; WarnRect(f, fg, d2, 3.4f, 80f, 1.8f * W * k, 45f * D, () => Beam(fg, d2)); }
                        f.busyT = 1.6f; f.atkT = (rage ? 2.4f : 3.2f) / LvRate;
                    }
                    break;
                case 2: // 掃き払い：舞台を横切る太い帯が、順番に流れてくる（すき間へ動く）
                    {
                        var side = Vector3.Cross(Vector3.up, dir);
                        int n = 6; int gap = Random.Range(1, n - 1);
                        for (int i = 0; i < n; i++)
                        {
                            if (i == gap && !rage) continue;
                            var start = g + dir * (-16f + i * 6.2f) - side * 45f;
                            WarnRect(f, start, side, 5.4f, 90f, (1.2f + i * 0.4f) * W * k, 30f * D, null);
                        }
                        f.busyT = 3f; f.atkT = (rage ? 4f : 5f) / LvRate;
                    }
                    break;
                case 3: // 囲み：まわりに丸が並び、少しおくれてまん中にも（すき間から出る）
                    {
                        int n = rage ? 7 : 6; int skip = Random.Range(0, n);
                        for (int i = 0; i < n; i++)
                        {
                            if (i == skip) continue;
                            float a = i / (float)n * Mathf.PI * 2;
                            WarnCircle(f, g + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 6.5f, 2.8f, 1.5f * W * k, 30f * D, null);
                        }
                        WarnCircle(f, g, 4.5f, 2.3f * W * k, 50f * D, null);
                        f.busyT = 2.5f; f.atkT = (rage ? 3.4f : 4.2f) / LvRate;
                    }
                    break;
                case 4: // 呼び寄せ：小さな使者を呼ぶ（そのあいだ、大将は低く下りてきて殴れる）
                    {
                        int n = 2 + (rage ? 2 : 0) + LvExtra / 2;
                        for (int i = 0; i < n; i++) _moQueue.Add((int)(i % 3 == 0 ? FoeKind.Kappa : i % 3 == 1 ? FoeKind.Lantern : FoeKind.Tengu));
                        MoonCenter("", Color.white, 0, "がしゃどくろが、使者を呼んだ　―　いまなら頭に届く");
                        _moSubT = 2.5f;
                        f.hoverY = 2.6f; Invoke2(5f, () => { if (f.dieT < 0) f.hoverY = 4.8f; });
                        f.busyT = 5f; f.atkT = 5.5f / LvRate;
                    }
                    break;
            }
        }

        // ───────── 予告の印 ─────────

        static readonly Color WarnC = new(1f, 0.12f, 0.08f);

        Warn NewWarn(Foe owner, bool rect, Vector3 c, Vector3 dir, float r, float len, float time, float dmg, System.Action fire)
        {
            var w = new Warn { rect = rect, c = new Vector3(c.x, 0, c.z), dir = dir, r = r, len = len, t = 0, max = Mathf.Max(0.25f, time), dmg = dmg, fire = fire };
            var go = new GameObject("攻撃の予告" + (owner != null ? owner.GetHashCode().ToString() : ""));
            go.transform.SetParent(transform, false);
            var cv = go.AddComponent<Canvas>(); cv.renderMode = RenderMode.WorldSpace;
            var rt = (RectTransform)go.transform;
            const float px = 100f;
            rt.sizeDelta = rect ? new Vector2(r * px, len * px) : new Vector2(r * 2 * px, r * 2 * px);
            rt.pivot = rect ? new Vector2(0.5f, 0f) : new Vector2(0.5f, 0.5f);
            go.transform.position = w.c + Vector3.up * 0.08f;
            float yaw = rect ? Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg : 0f;
            go.transform.rotation = Quaternion.Euler(90, yaw, 0);
            go.transform.localScale = Vector3.one / px;
            Image Img(string name, Sprite sp, Color col)
            {
                var g = new GameObject(name, typeof(RectTransform));
                var r2 = (RectTransform)g.transform; r2.SetParent(rt, false);
                r2.anchorMin = rect ? new Vector2(0, 0) : new Vector2(0.5f, 0.5f); r2.anchorMax = rect ? new Vector2(1, 0) : new Vector2(0.5f, 0.5f);
                r2.pivot = rect ? new Vector2(0.5f, 0f) : new Vector2(0.5f, 0.5f);
                r2.sizeDelta = rect ? new Vector2(0, len * px) : new Vector2(r * 2 * px, r * 2 * px);
                r2.anchoredPosition = Vector2.zero;
                var img = g.AddComponent<Image>(); img.sprite = sp; img.color = col; img.raycastTarget = false;
                return img;
            }
            Img("地", rect ? null : Board.DiscSprite, new Color(WarnC.r, WarnC.g, WarnC.b, 0.22f));
            if (!rect) Img("ふち", Board.RingSprite, new Color(1f, 0.3f, 0.25f, 0.95f));
            var fill = Img("満ちる", rect ? null : Board.DiscSprite, new Color(WarnC.r, WarnC.g, WarnC.b, 0.5f));
            w.fill = (RectTransform)fill.transform;
            w.fill.localScale = rect ? new Vector3(1, 0, 1) : Vector3.zero;
            if (rect)
            {
                // 帯のふち（左右の線）
                foreach (float s in new[] { 0f, 1f })
                {
                    var e = Img("ふち", null, new Color(1f, 0.3f, 0.25f, 0.95f));
                    var er = (RectTransform)e.transform; er.anchorMin = new Vector2(s, 0); er.anchorMax = new Vector2(s, 0); er.sizeDelta = new Vector2(10, len * px);
                }
            }
            w.go = go;
            _warns.Add(w);
            return w;
        }

        void WarnCircle(Foe owner, Vector3 c, float r, float time, float dmg, System.Action fire) => NewWarn(owner, false, c, Vector3.forward, r, 0, time, dmg, fire);
        void WarnRect(Foe owner, Vector3 start, Vector3 dir, float width, float len, float time, float dmg, System.Action fire) => NewWarn(owner, true, start, dir.normalized, width, len, time, dmg, fire);

        void WarnsTick(float dt)
        {
            var me = _rig.transform.position;
            for (int i = _warns.Count - 1; i >= 0; i--)
            {
                var w = _warns[i];
                if (w.go == null) { _warns.RemoveAt(i); continue; }
                w.t += dt;
                float k = Mathf.Clamp01(w.t / w.max);
                if (w.fill != null) w.fill.localScale = w.rect ? new Vector3(1, k, 1) : Vector3.one * k;
                if (w.t < w.max) continue;
                // 当たる：地面の攻撃なので、高く跳んでいれば当たらない
                bool inside;
                var v = me - w.c; v.y = 0;
                if (w.rect)
                {
                    float along = Vector3.Dot(v, w.dir), side = Mathf.Abs(Vector3.Dot(v, Vector3.Cross(Vector3.up, w.dir)));
                    inside = along >= -0.4f && along <= w.len && side <= w.r * 0.5f + 0.35f;
                }
                else inside = v.magnitude <= w.r + 0.35f;
                if (inside && me.y < 2.4f && !_moDead && _moInvT <= 0 && _moPhase != MoPhase.Result) _me.Hit(w.dmg, me + Vector3.up, v.sqrMagnitude > 0.01f ? v : Vector3.back, true);
                // 当たった所の光
                if (w.rect) for (int s = 0; s < 6; s++) Sparks(w.c + w.dir * (w.len * s / 6f) + Vector3.up * 0.3f, new Color(1f, 0.4f, 0.3f), 4);
                else Boom(w.c + Vector3.up * 0.2f, w.r / 3f, new Color(1f, 0.45f, 0.3f));
                if (Vector3.Distance(w.c, me) < 30f) Play(_sBoom, 0.45f);
                w.fire?.Invoke();
                Destroy(w.go); _warns.RemoveAt(i);
            }
            // あとで動かすもの（Invoke2）
            for (int i = _later.Count - 1; i >= 0; i--)
            {
                var (t, a) = _later[i];
                t -= dt;
                if (t <= 0) { _later.RemoveAt(i); a?.Invoke(); } else _later[i] = (t, a);
            }
        }

        readonly List<(float t, System.Action a)> _later = new List<(float, System.Action)>();
        void Invoke2(float sec, System.Action a) => _later.Add((sec, a));

        // ───────── 攻撃の見た目 ─────────

        /// <summary>投げた缶（見た目だけ。当たりは予告の丸で決める）。決まった時間で、弧をえがいて落ちる。</summary>
        readonly List<(Transform tr, Vector3 from, Vector3 to, float t, float max)> _cans = new List<(Transform, Vector3, Vector3, float, float)>();

        void Can(Vector3 from, Vector3 to, float time)
        {
            var go = Block(PrimitiveType.Cylinder, transform, from, new Vector3(0.3f, 0.25f, 0.3f), Color.HSVToRGB(Random.value, 0.75f, 1f), false, null, true);
            _cans.Add((go.transform, from, to, 0, Mathf.Max(0.3f, time)));
        }

        void CansTick(float dt)
        {
            for (int i = _cans.Count - 1; i >= 0; i--)
            {
                var (tr, a, b, t, max) = _cans[i];
                t += dt;
                if (tr == null || t >= max) { if (tr) Destroy(tr.gameObject); _cans.RemoveAt(i); continue; }
                float k = t / max;
                tr.position = Vector3.Lerp(a, b, k) + Vector3.up * (Mathf.Sin(k * Mathf.PI) * 6f);
                tr.Rotate(400f * dt, 0, 250f * dt);
                _cans[i] = (tr, a, b, t, max);
            }
        }

        void HandSlam(Transform hand, Vector3 c, float t)
        {
            if (hand == null) return;
            var root = hand.parent;
            Invoke2(Mathf.Max(0, t - 0.25f), () => { if (hand != null) hand.position = new Vector3(c.x, 0.4f, c.z); });
            Invoke2(t + 0.6f, () => { if (hand != null && root != null) hand.localPosition = new Vector3(hand.localPosition.x > 0 ? 7 : -7, 2, 3); });
        }

        void Beam(Vector3 from, Vector3 d)
        {
            var go = Block(PrimitiveType.Cube, transform, from + d * 40f + Vector3.up * 1.2f, new Vector3(2.6f, 0.6f, 80f), new Color(1f, 0.3f, 0.25f), false, null, true);
            go.transform.rotation = Quaternion.LookRotation(d);
            Destroy(go, 0.35f);
            Kick(2f);
        }

        void StartCoroutineNeck(Foe f)
        {
            // 首がのびて、もどる
            if (f.a == null) return;
            var head = f.head; if (head == null) return;
            var keep = head.localPosition;
            head.localPosition = keep + Vector3.forward * 14f;
            Invoke2(0.35f, () => { if (head != null) head.localPosition = keep; });
        }

        // ───────── 表示 ─────────

        Text _moCenter, _moSub, _moLivesT, _moBossName;
        RectTransform _moBossFill; GameObject _moBossBar;
        float _moCenterT, _moSubT;

        void BuildMoonHud()
        {
            var r = _hud.root;
            _hurtImg = Board.Panel(r, new Rect(0, 0, 1920, 1080), new Color(0.8f, 0.05f, 0.05f, 0)); _hurtImg.raycastTarget = false;
            _moCenter = Board.Display(r, new Rect(260, 330, 1400, 130), "", 96, Color.white);
            _moSub = Board.Label(r, new Rect(260, 460, 1400, 40), "", 28, Color.white, TextAnchor.MiddleCenter);
            _moLivesT = Board.Label(r, new Rect(120, 976, 600, 30), "", 20, Board.Gold);
            _moBossBar = new GameObject("大将の体力", typeof(RectTransform));
            var br = (RectTransform)_moBossBar.transform; br.SetParent(r, false);
            br.anchorMin = br.anchorMax = new Vector2(0, 1); br.pivot = new Vector2(0, 1); br.anchoredPosition = Vector2.zero; br.sizeDelta = new Vector2(1920, 1080);
            _moBossName = Board.Label(br, new Rect(560, 44, 800, 34), "電脳がしゃどくろ", 26, Board.Vermilion, TextAnchor.MiddleCenter);
            Board.Panel(br, new Rect(560, 84, 800, 16), new Color(0.02f, 0.05f, 0.1f, 0.85f));
            _moBossFill = (RectTransform)Board.Panel(br, new Rect(562, 86, 796, 12), Board.Vermilion).transform;
            _moBossBar.SetActive(false);
        }

        void MoonCenter(string text, Color c, float sec, string sub)
        {
            if (_moCenter == null) return;
            _moCenter.font = Ascii(text) ? Board.DisplayFont : Ts.Font;
            _moCenter.text = text; _moCenter.color = c; _moCenterT = sec;
            _moSub.text = sub; _moSubT = Mathf.Max(sec, sub != "" ? 2.5f : 0);
        }

        void MoonHudTick(float dt)
        {
            if (_moCenter == null) return;
            _moCenterT -= dt; _moSubT -= dt;
            if (_moCenterT <= 0 && _moCenter.text != "") _moCenter.text = "";
            if (_moSubT <= 0 && _moSub.text != "") _moSub.text = "";
            _moLivesT.text = $"残り {new string('◆', Mathf.Max(0, _moLives))}{new string('◇', Mathf.Max(0, MoonLivesFor - _moLives))}　{MoonLevels[_level]}" + (_moInvT > 0 ? "　（守られている）" : "");
            bool boss = _boss != null && _boss.dieT < 0;
            if (_moBossBar.activeSelf != boss) _moBossBar.SetActive(boss);
            if (boss) _moBossFill.sizeDelta = new Vector2(796 * _boss.t.hp / _boss.t.maxHp, 12);
        }

        /// <summary>確認用（--tour の moon:強さ:場面）。fight（2段目の敵と予告）・boss（大将）・result。</summary>
        public static void TestMoon(string pose)
        {
            var s = I;
            if (s == null || !s._moon) return;
            switch (pose)
            {
                case "fight":
                    s._moWave = 1; s.NextWave();
                    for (int i = 0; i < 6 && s._moQueue.Count > 0; i++) { s.SpawnFoe((FoeKind)s._moQueue[0], new Vector3(Random.Range(-14f, 14f), 0, Random.Range(-4f, 8f))); s._moQueue.RemoveAt(0); }
                    s.WarnCircle(null, s._rig.transform.position + new Vector3(2, 0, 4), 3f, 99f, 0, null);
                    s.WarnRect(null, new Vector3(-6, 0, -10), Vector3.forward, 2.4f, 16f, 99f, 0, null);
                    s._warns[0].t = 60f; s._warns[1].t = 40f;
                    break;
                case "boss":
                    s._moWave = 4; s.NextWave();
                    s._boss.tr.position = new Vector3(0, 4.8f, 0);
                    s.WarnCircle(null, s._rig.transform.position + new Vector3(0, 0, 6), 5f, 99f, 0, null);
                    s._warns[0].t = 50f;
                    break;
                case "result":
                    s.MoonEnd(true);
                    break;
            }
        }
    }
}
