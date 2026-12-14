using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Tsukuyomi
{
    /// <summary>
    /// VS 月の使者（2026-11-24 作りなおし。ユーザーの指示：「変化がない」「武器をいつでも変えられるのはよくない」「攻撃がずっと同じ」「数が多いだけはだめ、1体ずつ強く、頭を使えるように」）。
    ///  ・ひとりで戦う。体は超強化（速さ・ジャンプ・わざの準備・与えるダメージ 2.2 倍）
    ///  ・ウェーブは5段（数は画面に出さない）。段ごとに舞台が大きく変わる：
    ///      1 月の庭（丸い舞台）／2 割れる庭（浮島。すき間に落ちると痛い）／3 鳥居の回廊（壁の迷路。角で待ち伏せ）
    ///      4 沈む庭（水が満ちて、高い台だけが乾いている。水の中は遅い・河童は速い）／5 大将（途中でふちが崩れ、さらに月が隠れて暗くなる）
    ///  ・武器を持ちかえられるのは、ウェーブのあいだ（休み）だけ
    ///  ・敵は1度に2〜6体。1体ずつ弱点と攻めどきがある：
    ///      河童：頭の皿が弱点・突進のあとは目を回す・フェイント／自販機：正面は硬い、うしろが弱い・缶の投げ方3通り
    ///      天狗：空にいて近接が届かない・急降下のあとは地面で動けない・風で押し出す／ろくろ首：首から上だけ当たる・薙ぎ払い・つかみ
    ///      提灯：叩くと飛んでいく。ほかの敵にぶつけると爆発する／大将：両手をこわすと頭が落ちてきて、そのあいだだけ効く
    ///  ・攻撃は地面の印で予告：丸・帯・扇・ドーナツ（まん中だけ安全）・十字・追いかけてくる丸・「ここだけ安全」
    ///  ・強さは4段階。上の2つに初めて勝つと、特別な服と称号（Kassen.RewardMoon）
    /// </summary>
    public partial class Sengoku
    {
        bool _moon;
        public static readonly string[] MoonLevels = { "やさしい", "ふつう", "つよい", "月の怒り" };

        enum MoPhase { Intro, Fight, Break, Result }
        MoPhase _moPhase;
        int _moWave, _moLives, _moKills, _moStage;
        float _moT, _moRespawnT, _moInvT, _moSpawnT, _moTime, _moSwapHintT;
        bool _moDead;
        readonly List<int> _moQueue = new List<int>();
        const float ArenaR = 44f;
        Vector3 _moSpawn = new Vector3(0, 0.3f, -18f);
        Transform _stage;
        readonly HashSet<int> _moSeen = new HashSet<int>();

        // 強さ（0 やさしい・1 ふつう・2 つよい・3 月の怒り）
        float LvHp => new[] { 0.6f, 1f, 1.5f, 2.3f }[_level];
        float LvDmg => new[] { 0.45f, 1f, 1.4f, 2.1f }[_level];
        float LvWarn => new[] { 1.35f, 1f, 0.85f, 0.7f }[_level];   // 予告の長さ
        float LvRate => new[] { 0.75f, 1f, 1.25f, 1.6f }[_level];   // 攻撃の多さ
        int LvExtra => new[] { 0, 0, 1, 2 }[_level];                // 敵の数の上乗せ
        int MoonLivesFor => new[] { 5, 3, 3, 2 }[_level];
        float MyMaxHp => new[] { 420f, 360f, 330f, 300f }[_level];
        int MaxAlive => new[] { 3, 4, 5, 6 }[_level];

        bool InMoonWater => _moon && _moStage == 4 && _rig != null && _rig.transform.position.y < 0.75f;
        /// <summary>月の使者モードの、自分の体の強化（水の中は遅い）。</summary>
        float MoonSpeed => _moon ? (InMoonWater ? 0.7f : 1.3f) : 1f;
        float MoonCd => _moon ? 1.6f : 1f;
        float MoonJump => _moon ? (InMoonWater ? 1f : 1.3f) : 1f;
        /// <summary>武器を持ちかえられるか（月の使者はウェーブのあいだだけ）。</summary>
        bool MoonCanSwap => !_moon || _moPhase == MoPhase.Intro || _moPhase == MoPhase.Break;

        // ───────── 敵 ─────────

        enum FoeKind { Kappa, Vending, Tengu, Rokuro, Lantern, Boss }
        static readonly string[] FoeHints =
        {
            "スマホ河童：頭の皿が弱点。突進のあと目を回しているときがねらいめ",
            "自販機の付喪神：正面はかたい。うしろへ回りこめ",
            "配達天狗：空の上は近接が届かない。急降下のあと、地面で動けなくなる",
            "ろくろ首：体には当たらない。のびてくる首から上をねらえ",
            "ネオン提灯：叩くと飛んでいく。ほかの使者にぶつけると爆発する",
            "電脳がしゃどくろ：まず両手をこわせ。頭が落ちてきたら、いまだ",
        };

        class Foe
        {
            public FoeKind kind; public Transform tr, body, head, a, b; public SengokuTarget t, ta, tb;
            public float atkT, hoverY, baseHover, phase, busyT, stunT, dieT = -1, speed, knockT, hintT, exposeT, turn = 6f;
            public Vector3 dashTo, knockV; public bool dashing, collapsed, dark;
            public int pattern;
        }
        readonly List<Foe> _foes = new List<Foe>();
        Foe _boss;

        // ───────── 予告（地面の印）─────────

        enum WShape { Circle, Rect, Cone, Donut, SafeSpot }

        class Warn
        {
            public WShape shape; public Vector3 c, dir, safe; public float r, r2, len, ang, t, max, follow, dmg; public GameObject go; public RectTransform fill;
            public System.Action fire; public System.Action onHitMe; public string owner = "";
        }
        readonly List<Warn> _warns = new List<Warn>();

        // ───────── はじめる ─────────

        CameraClearFlags _moKeepClear; Color _moKeepBg; bool _moKeepFog, _moLook; Color _moKeepFogC; float _moKeepFogD; FogMode _moKeepFogM;
        readonly List<(Light l, float i)> _moKeepLights = new List<(Light, float)>();
        readonly List<RealTimeSky> _moKeepSky = new List<RealTimeSky>();
        Material _moKeepSkybox; UnityEngine.Rendering.AmbientMode _moKeepAmb; Color _moKeepA1, _moKeepA2, _moKeepA3;
        Light _moLamp;

        void MoonInit()
        {
            BuildMoonArena();
            _me = _rig.AddComponent<SengokuTarget>();
            _me.team = 1; _me.maxHp = _me.hp = MyMaxHp; _me.respawn = 0; _me.visual = false; _me.quiet = true; _me.label = "あなた";
            _me.onHit = (t, d, p) => { _hurt = Mathf.Min(1, _hurt + d / 60f); Kick(-1.5f); Vr.Buzz(false, 0.8f, 0.12f); };
            _me.onDown = t => MoonDown();
            _moLives = MoonLivesFor;
            BuildMoonHud();
            NightLook(true);
            MoonStart();
        }

        void MoonStart()
        {
            _moWave = 0; _moStage = 1; BuildStage(1);
            Teleport(_moSpawn); _yaw = 0; _pitch = 6;
            _moPhase = MoPhase.Intro; _moT = 5f; _moTime = 0; _moKills = 0;
            MoonCenter("VS 月の使者", new Color(1f, 0.85f, 0.45f), 3f, $"{MoonLevels[_level]}　―　武器を変えられるのは、敵がいないあいだだけ");
        }

        /// <summary>夜の見た目（空を暗く・遠くをかすませる）。dark ＝大将の後半：月が隠れて真っ暗。</summary>
        void NightLook(bool on, bool dark = false)
        {
            var cam = _cam != null ? _cam : Camera.main;
            if (on && !_moLook)
            {
                _moLook = true;
                if (cam != null) { _moKeepClear = cam.clearFlags; _moKeepBg = cam.backgroundColor; }
                _moKeepFog = RenderSettings.fog; _moKeepFogC = RenderSettings.fogColor; _moKeepFogD = RenderSettings.fogDensity; _moKeepFogM = RenderSettings.fogMode;
                _moKeepLights.Clear();
                foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional && !l.transform.IsChildOf(transform)) _moKeepLights.Add((l, l.intensity));
                // 島の空（RealTimeSky）は毎フレーム空・霧・光を決めなおすので、この間は止める
                _moKeepSky.Clear();
                foreach (var r in Object.FindObjectsByType<RealTimeSky>(FindObjectsSortMode.None)) if (r.enabled) { r.enabled = false; _moKeepSky.Add(r); }
                _moKeepSkybox = RenderSettings.skybox; _moKeepAmb = RenderSettings.ambientMode;
                _moKeepA1 = RenderSettings.ambientSkyColor; _moKeepA2 = RenderSettings.ambientEquatorColor; _moKeepA3 = RenderSettings.ambientGroundColor;
            }
            if (!_moLook) return;
            if (!on)
            {
                _moLook = false;
                if (cam != null) { cam.clearFlags = _moKeepClear; cam.backgroundColor = _moKeepBg; }
                RenderSettings.fog = _moKeepFog; RenderSettings.fogColor = _moKeepFogC; RenderSettings.fogDensity = _moKeepFogD; RenderSettings.fogMode = _moKeepFogM;
                foreach (var (l, i) in _moKeepLights) if (l != null) l.intensity = i;
                RenderSettings.skybox = _moKeepSkybox; RenderSettings.ambientMode = _moKeepAmb;
                RenderSettings.ambientSkyColor = _moKeepA1; RenderSettings.ambientEquatorColor = _moKeepA2; RenderSettings.ambientGroundColor = _moKeepA3;
                foreach (var r in _moKeepSky) if (r != null) r.enabled = true;
                return;
            }
            if (cam != null) { cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = dark ? new Color(0.005f, 0.005f, 0.015f) : new Color(0.02f, 0.03f, 0.08f); }
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = dark ? new Color(0.03f, 0.03f, 0.07f) : new Color(0.2f, 0.24f, 0.42f);
            RenderSettings.ambientEquatorColor = dark ? new Color(0.02f, 0.02f, 0.05f) : new Color(0.14f, 0.15f, 0.3f);
            RenderSettings.ambientGroundColor = dark ? new Color(0.01f, 0.01f, 0.02f) : new Color(0.06f, 0.05f, 0.1f);
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = dark ? new Color(0.01f, 0.01f, 0.03f) : new Color(0.05f, 0.07f, 0.16f);
            RenderSettings.fogDensity = dark ? 0.06f : 0.008f;
            foreach (var (l, i) in _moKeepLights) if (l != null) l.intensity = i * (dark ? 0.05f : 0.35f);
            if (_moonLight != null) _moonLight.intensity = dark ? 0.08f : 1.1f;
            if (_moFill != null) _moFill.intensity = dark ? 0f : 1.2f;
            if (dark && _moLamp == null)
            {
                // 暗闇：自分のまわりだけ、ぼんやり明るい
                _moLamp = new GameObject("手もとの明かり").AddComponent<Light>();
                _moLamp.transform.SetParent(_rig.transform, false); _moLamp.transform.localPosition = new Vector3(0, 2.2f, 0);
                _moLamp.type = LightType.Point; _moLamp.range = 16f; _moLamp.intensity = 2.2f; _moLamp.color = new Color(0.75f, 0.85f, 1f);
            }
            if (_moLamp != null) _moLamp.enabled = dark;
        }

        void MoonRestore() { if (_moon) NightLook(false); }

        void MoonDown()
        {
            _moDead = true; _moLives--; _moRespawnT = 4f; EndAbilities();
            MoonCenter("やられた", Board.Vermilion, 2.5f, _moLives > 0 ? $"4秒で起き上がる（残り {_moLives}）" : "");
            if (_moLives <= 0) MoonEnd(false);
        }

        // ───────── 毎フレーム ─────────

        void MoonTick(float dt)
        {
            _moInvT -= dt; _moSwapHintT -= dt;
            // 島の空がもどってきていたら（前の場面の片づけが、あとから空をもどすことがある）、夜に直しなおす
            if (_moLook && RenderSettings.skybox != null)
            {
                foreach (var r in Object.FindObjectsByType<RealTimeSky>(FindObjectsSortMode.None)) if (r.enabled) { r.enabled = false; if (!_moKeepSky.Contains(r)) _moKeepSky.Add(r); }
                NightLook(true, _boss != null && _boss.dark);
            }
            if (_me != null) { _hp = _me.hp / _me.maxHp * 100f; _me.frontGuard = _w == 2 && _ride ? 0.7f : 0f; _me.facing = Forward; }
            _hurt = Mathf.Max(0, _hurt - dt * 1.5f);
            if (_hurtImg != null) _hurtImg.color = new Color(0.8f, 0.05f, 0.05f, _hurt * 0.35f);
            if (_moDead && _moPhase != MoPhase.Result)
            {
                _moRespawnT -= dt;
                if (_moRespawnT <= 0 && _moLives > 0) { _moDead = false; _me.Revive(); _moInvT = 2.5f; Teleport(_moSpawn); MoonCenter("", Color.white, 0, ""); }
            }
            // 落ちたら、その舞台の始めの場所へ（痛い）
            if (_rig.transform.position.y < -14f) { Teleport(_moSpawn); if (!_moDead && _moPhase != MoPhase.Result) { _me.Hit(30f * Mathf.Max(0.6f, LvDmg), _rig.transform.position, Vector3.up); MoonCenter("", Color.white, 0, "落ちた！"); } }
            if (_moPhase != MoPhase.Result) _moTime += dt;
            // 戦っている間に武器を変えようとしたら、知らせる
            if (!MoonCanSwap && _moSwapHintT <= 0)
            {
                bool tried = Mathf.Abs(Act.Scroll) > 0.5f; for (int i = 0; i < Weapons.Length; i++) if (Act.Number(i)) tried = true;
                if (VrOn && Mathf.Abs(Vr.RightStick.y) > 0.8f && Mathf.Abs(Vr.RightStick.x) < 0.4f) tried = true;
                if (tried) { MoonCenter("", Color.white, 0, "武器を変えられるのは、敵がいないあいだだけ"); _moSwapHintT = 2f; }
            }

            switch (_moPhase)
            {
                case MoPhase.Intro:
                    _moT -= dt;
                    MoonBreakText();
                    if (_moT <= 0) NextWave();
                    break;
                case MoPhase.Fight:
                    _moSpawnT -= dt;
                    int alive = 0; foreach (var f in _foes) if (f.dieT < 0 && f.kind != FoeKind.Boss) alive++;
                    if (_moQueue.Count > 0 && _moSpawnT <= 0 && alive < MaxAlive)
                    {
                        var k = (FoeKind)_moQueue[0]; _moQueue.RemoveAt(0);
                        SpawnFoe(k, SpawnPoint(k));
                        _moSpawnT = 1.4f;
                    }
                    bool bossAlive = _boss != null && _boss.dieT < 0;
                    if (_moQueue.Count == 0 && alive == 0 && !bossAlive)
                    {
                        if (_moWave >= 5) { MoonEnd(true); break; }
                        // 休み：舞台が変わる。武器を持ちかえられる
                        _moPhase = MoPhase.Break; _moT = 8f;
                        if (!_moDead) _me.hp = Mathf.Min(_me.maxHp, _me.hp + _me.maxHp * 0.35f);
                        _moStage = _moWave + 1;
                        foreach (var w in _warns) if (w.go) Destroy(w.go);
                        _warns.Clear();
                        BuildStage(_moStage);
                        Teleport(_moSpawn); _moInvT = 1f;
                        Boom(_moSpawn, 2.5f, new Color(0.6f, 0.85f, 1f)); Play(_sBoom, 0.6f);
                        MoonCenter(StageName(_moStage), new Color(0.75f, 0.9f, 1f), 2.5f, StageHint(_moStage));
                    }
                    break;
                case MoPhase.Break:
                    _moT -= dt;
                    if (_moCenterT <= 0) MoonBreakText();
                    if (_moT <= 0) NextWave();
                    break;
            }
            FoesTick(dt);
            WarnsTick(dt);
            CansTick(dt);
            MoonHudTick(dt);
        }

        void MoonBreakText()
        {
            _moSub.text = $"つぎが来るまで {Mathf.CeilToInt(Mathf.Max(0, _moT))}　―　武器を変えるなら今（{(VrOn ? "右スティック上下" : "1〜6・ホイール")}）";
            _moSubT = 0.2f;
        }

        static string StageName(int s) => s switch { 2 => "割れる庭", 3 => "鳥居の回廊", 4 => "沈む庭", 5 => "月の玉座", _ => "月の庭" };
        static string StageHint(int s) => s switch
        {
            2 => "床が割れて浮島になった。すき間に落ちると痛い",
            3 => "壁の迷路。角の向こうに気をつけて",
            4 => "水が満ちてきた。水の中は遅い。高い台を使え",
            5 => "……なにか、大きなものが来る",
            _ => "",
        };

        void NextWave()
        {
            _moWave++;
            _moPhase = MoPhase.Fight;
            _moQueue.Clear();
            void Add(FoeKind k, int n) { for (int i = 0; i < n; i++) _moQueue.Add((int)k); }
            int x = LvExtra;
            switch (_moWave)
            {
                case 1: Add(FoeKind.Kappa, 3 + x); Add(FoeKind.Lantern, 1); break;
                case 2: Add(FoeKind.Tengu, 2 + x / 2); Add(FoeKind.Kappa, 2); Add(FoeKind.Lantern, 2); break;
                case 3: Add(FoeKind.Rokuro, 2); Add(FoeKind.Vending, 2 + x / 2); Add(FoeKind.Lantern, 2); Add(FoeKind.Kappa, x); break;
                case 4: Add(FoeKind.Kappa, 3 + x / 2); Add(FoeKind.Vending, 1); Add(FoeKind.Tengu, 2); Add(FoeKind.Rokuro, 1 + x / 2); break;
                default: SpawnFoe(FoeKind.Boss, new Vector3(0, 0, 26f)); break;
            }
            // 最初の何体かは、まとめて出す（2体以上）
            for (int i = _moQueue.Count - 1; i > 0; i--) { int j = Random.Range(0, i + 1); (_moQueue[i], _moQueue[j]) = (_moQueue[j], _moQueue[i]); }
            int first = Mathf.Min(_moQueue.Count, Mathf.Max(2, MaxAlive - 1));
            for (int i = 0; i < first; i++) { var k = (FoeKind)_moQueue[0]; _moQueue.RemoveAt(0); SpawnFoe(k, SpawnPoint(k)); }
            _moSpawnT = 2f;
            if (_moWave == 5) MoonCenter("電脳がしゃどくろ", Board.Vermilion, 3f, "月の使者の大将　―　まず両手をこわせ");
            if (Ts.ShotMode || Vr.On) Debug.Log($"[SENGOKU] 月の使者 ウェーブ {_moWave}（{MoonLevels[_level]}・{StageName(_moStage)}） 敵 {_foes.Count}＋{_moQueue.Count}");
        }

        /// <summary>出てくる場所：いまの舞台の床の上で、自分から 14m 以上はなれた所。</summary>
        Vector3 SpawnPoint(FoeKind k)
        {
            var me = _rig.transform.position;
            for (int n = 0; n < 40; n++)
            {
                float a = Random.value * Mathf.PI * 2, r = Mathf.Lerp(8f, ArenaR - 5f, Mathf.Sqrt(Random.value));
                var p = new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
                if (Vector3.Distance(new Vector3(me.x, 0, me.z), p) < 14f) continue;
                if (!GroundY(p, 6f, out float gy, 12f)) continue;
                p.y = gy; return p;
            }
            return new Vector3(0, 0, 20f);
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
                _moLeave = Board.ButtonNode(r, new Rect(w / 2 + 30, h - 130, 300, 70), "島へもどる", 28, MoonLeave);
            }
            _moResTitle.font = Ts.Font; _moResTitle.text = win ? "勝利" : "敗北"; _moResTitle.color = win ? new Color(1f, 0.85f, 0.45f) : Board.Vermilion;
            int m = Mathf.FloorToInt(_moTime / 60f), s = Mathf.FloorToInt(_moTime % 60f);
            _moResMsg.text = $"{MoonLevels[_level]}　{(win ? "" : $"{StageName(_moStage)}まで　")}倒した数 {_moKills}　時間 {m}:{s:00}\n{got}";
            _moResB.Alpha = 1; _moResAt = Time.unscaledTime;
            Pad.SetLabel(_moAgain, Pad.Label("もう一度", Pad.OkKey));
            Pad.SetLabel(_moLeave, Pad.Label("島へもどる", Pad.BackKey));
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
        }

        void MoonLeave() { Hud.Toast(_moResTitle.text == "勝利" ? "月の使者を退けました" : "VS 月の使者：また挑戦してね"); NightLook(false); Leave(); }

        bool MoonResultKeys()
        {
            if (!_moon || _moPhase != MoPhase.Result || _moResB == null || _moResB.Alpha <= 0 || Ts.ShotMode) return false;
            if (Time.unscaledTime - _moResAt < 1f) return false;
            if (Pad.Ok) { MoonAgain(); return true; }
            if (Pad.Back) { MoonLeave(); return true; }
            return false;
        }

        void MoonAgain()
        {
            if (_moResB != null) _moResB.Alpha = 0;
            foreach (var f in _foes) if (f.tr) Destroy(f.tr.gameObject);
            _foes.Clear(); _boss = null;
            foreach (var w in _warns) if (w.go) Destroy(w.go);
            _warns.Clear(); _later.Clear();
            NightLook(true, false);
            _me.maxHp = MyMaxHp; _me.Revive(); _moDead = false; _moLives = MoonLivesFor; _moInvT = 0;
            MoonStart();
        }

        // ───────── 月の庭（いつもあるもの）と、ウェーブごとの舞台 ─────────

        static readonly Color MStone = new(0.32f, 0.34f, 0.42f), MStone2 = new(0.22f, 0.23f, 0.3f), MGold = new(1f, 0.82f, 0.42f), MBlue = new(0.45f, 0.75f, 1f),
            MRed = new(0.75f, 0.14f, 0.12f), MWhite = new(0.86f, 0.86f, 0.95f);
        Light _moonLight, _moFill;

        void BuildMoonArena()
        {
            _map = new GameObject("月の庭").transform;
            _map.SetParent(transform, false);
            // ふちの灯籠の柱（高さ14m。ワイヤーの引っかけ場所）
            for (int i = 0; i < 8; i++)
            {
                float a = (i + 0.5f) / 8f * Mathf.PI * 2;
                var p = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (ArenaR + 1.5f);
                Block(PrimitiveType.Cube, _map, p + Vector3.up * 5f, new Vector3(1.4f, 18f, 1.4f), MStone2);
                Block(PrimitiveType.Cube, _map, p + Vector3.up * 14.4f, new Vector3(2.6f, 0.5f, 2.6f), MStone);
                Block(PrimitiveType.Cube, _map, p + Vector3.up * 15.2f, new Vector3(1.6f, 1.1f, 1.6f), MGold, false, null, true);
                Block(PrimitiveType.Cube, _map, p + Vector3.up * 16.1f, new Vector3(2.8f, 0.4f, 2.8f), MStone2);
            }
            // 星と、空の大きな月
            var rs = new System.Random(7);
            for (int i = 0; i < 160; i++)
            {
                var d = new Vector3((float)rs.NextDouble() * 2 - 1, (float)rs.NextDouble() * 0.9f + 0.05f, (float)rs.NextDouble() * 2 - 1).normalized;
                Block(PrimitiveType.Cube, _map, d * 260f, Vector3.one * (0.7f + (float)rs.NextDouble() * 1.4f), new Color(0.85f, 0.9f, 1f), false, null, true);
            }
            Block(PrimitiveType.Sphere, _map, new Vector3(0, 70, 200), Vector3.one * 80f, new Color(1f, 0.95f, 0.8f), false, null, true);
            // 光
            _moonLight = new GameObject("月の光").AddComponent<Light>();
            _moonLight.transform.SetParent(_map, false); _moonLight.transform.rotation = Quaternion.Euler(40, 180, 0);
            _moonLight.type = LightType.Directional; _moonLight.intensity = 1.1f; _moonLight.color = new Color(0.78f, 0.85f, 1f); _moonLight.shadows = LightShadows.None;
            _moFill = new GameObject("舞台の灯り").AddComponent<Light>();
            _moFill.transform.SetParent(_map, false); _moFill.transform.localPosition = new Vector3(0, 20, 0);
            _moFill.type = LightType.Point; _moFill.range = 90; _moFill.intensity = 1.2f; _moFill.color = new Color(1f, 0.85f, 0.7f);
        }

        /// <summary>丸い床（上の面の高さ top）。円柱の当たりは形どおり。</summary>
        GameObject Disc(Vector3 c, float r, float top, Color col, Transform parent = null)
        {
            var g = Block(PrimitiveType.Cylinder, parent ?? _stage, new Vector3(c.x, top - 0.5f, c.z), new Vector3(r * 2, 0.5f, r * 2), col);
            // 下の岩（浮いている感じ）
            Block(PrimitiveType.Cylinder, parent ?? _stage, new Vector3(c.x, top - 2.6f, c.z), new Vector3(r * 1.6f, 1.6f, r * 1.6f), MStone2, false);
            return g;
        }

        void Ring(Vector3 c, float rr, float y, Color col, int dash = 0)
        {
            int n = Mathf.Max(12, Mathf.RoundToInt(rr * 2.2f));
            for (int i = 0; i < n; i++)
            {
                if (dash > 0 && i % dash == 0) continue;
                float a = i / (float)n * Mathf.PI * 2;
                Block(PrimitiveType.Cube, _stage, c + new Vector3(Mathf.Cos(a) * rr, y + 0.02f, Mathf.Sin(a) * rr), new Vector3(rr * 2 * Mathf.PI / n * 0.8f, 0.03f, 0.12f), col, false, new Vector3(0, -a * Mathf.Rad2Deg + 90, 0), true);
            }
        }

        void Torii(Vector3 c, float yaw, float top = 0)
        {
            var q = Quaternion.Euler(0, yaw, 0); var side = q * Vector3.right;
            foreach (float s in new[] { -1f, 1f }) Block(PrimitiveType.Cylinder, _deco, c + side * (s * 2.6f) + Vector3.up * (top + 3.5f), new Vector3(0.6f, 3.5f, 0.6f), MWhite);
            Block(PrimitiveType.Cube, _deco, c + Vector3.up * (top + 7.2f), new Vector3(7.6f, 0.45f, 0.6f), MWhite, true, new Vector3(0, yaw, 0));
            Block(PrimitiveType.Cube, _deco, c + Vector3.up * (top + 6.1f), new Vector3(6.2f, 0.3f, 0.4f), MWhite, true, new Vector3(0, yaw, 0));
        }

        void BuildStage(int s)
        {
            if (_stage != null) Destroy(_stage.gameObject);
            _stage = new GameObject("舞台：" + StageName(s)).transform;
            _stage.SetParent(_map, false);
            _deco = new GameObject("飾り（床ではない）").transform; _deco.SetParent(_stage, false);
            _moSpawn = new Vector3(0, 0.3f, -18f);
            switch (s)
            {
                case 2: // 割れる庭：まん中の島＋まわりに6つ＋外に6つ（高さがばらばら）
                    {
                        Disc(Vector3.zero, 9f, 0, MStone); Ring(Vector3.zero, 8.4f, 0, MBlue);
                        float[] h1 = { 1.5f, 0f, 3f, 0.5f, 2.2f, 0f }, h2 = { 0f, 2.5f, 1f, 3.5f, 0.5f, 1.8f };
                        for (int i = 0; i < 6; i++)
                        {
                            float a = i / 6f * Mathf.PI * 2;
                            var c1 = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 22f;
                            Disc(c1, 7f, h1[i], MStone); Ring(c1, 6.4f, h1[i], MBlue, 3);
                            float b = a + Mathf.PI / 6f;
                            var c2 = new Vector3(Mathf.Cos(b), 0, Mathf.Sin(b)) * 36f;
                            Disc(c2, 5.5f, h2[i], MStone2 * 1.3f); Ring(c2, 5f, h2[i], MGold, 4);
                            if (i % 2 == 0) Torii(c1 + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 2f, -a * Mathf.Rad2Deg, h1[i]);
                        }
                        // 浮いている岩（下）
                        for (int i = 0; i < 14; i++) { float a = i * 1.7f; Block(PrimitiveType.Sphere, _stage, new Vector3(Mathf.Cos(a) * (12 + i * 2), -8f - i % 4 * 3, Mathf.Sin(a) * (12 + i * 2)), Vector3.one * (2f + i % 3), MStone2, false); }
                        _moSpawn = new Vector3(0, 0.3f, -4f);
                    }
                    break;
                case 3: // 鳥居の回廊：内と外の輪の壁（すき間あり）と、放射の壁
                    {
                        Disc(Vector3.zero, ArenaR, 0, MStone);
                        Ring(Vector3.zero, ArenaR - 0.6f, 0, MGold);
                        void Arc(float rr, int seg, System.Func<int, bool> gap)
                        {
                            for (int i = 0; i < seg; i++)
                            {
                                if (gap(i)) continue;
                                float a = (i + 0.5f) / seg * Mathf.PI * 2;
                                var p = new Vector3(Mathf.Cos(a) * rr, 2.5f, Mathf.Sin(a) * rr);
                                float len = rr * 2 * Mathf.PI / seg + 0.1f;
                                Block(PrimitiveType.Cube, _deco, p, new Vector3(len, 5f, 1f), i % 2 == 0 ? MRed : MRed * 0.85f, true, new Vector3(0, -a * Mathf.Rad2Deg + 90, 0));
                                Block(PrimitiveType.Cube, _deco, p + Vector3.up * 2.6f, new Vector3(len + 0.2f, 0.3f, 1.4f), MWhite, false, new Vector3(0, -a * Mathf.Rad2Deg + 90, 0));
                            }
                        }
                        Arc(13f, 20, i => i % 5 == 0);              // 内の輪：4つの入り口
                        Arc(28f, 40, i => i % 13 == 6 || i == 0);   // 外の輪：4つの入り口
                        for (int k = 0; k < 6; k++)
                        {
                            float a = (k / 6f + 1f / 12f) * Mathf.PI * 2;
                            var p = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                            float r0 = k % 2 == 0 ? 13.5f : 28.5f, r1 = k % 2 == 0 ? 27.5f : 43f;
                            Block(PrimitiveType.Cube, _deco, p * ((r0 + r1) * 0.5f) + Vector3.up * 2.5f, new Vector3(1f, 5f, r1 - r0), MRed * 0.9f, true, new Vector3(0, Mathf.Atan2(p.x, p.z) * Mathf.Rad2Deg, 0));
                        }
                        Torii(Vector3.zero, 0); Ring(Vector3.zero, 6f, 0, MBlue);
                        _moSpawn = new Vector3(0, 0.3f, -6f);
                    }
                    break;
                case 4: // 沈む庭：低い床と水。高い台が7つ、そのあいだに飛び石
                    {
                        Disc(Vector3.zero, ArenaR, -1.2f, MStone2);
                        var w = Block(PrimitiveType.Cylinder, _stage, new Vector3(0, -0.02f, 0), new Vector3(ArenaR * 2, 0.01f, ArenaR * 2), new Color(0.08f, 0.25f, 0.45f), false, null, true);
                        w.name = "水";
                        Disc(Vector3.zero, 6f, 1.5f, MStone); Ring(Vector3.zero, 5.5f, 1.5f, MBlue);
                        for (int i = 0; i < 6; i++)
                        {
                            float a = i / 6f * Mathf.PI * 2;
                            var c = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 21f;
                            Disc(c, 4.5f, 1.5f, MStone); Ring(c, 4f, 1.5f, MGold, 3);
                            for (int k = 1; k <= 2; k++) Disc(new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (6f + k * 5f) + new Vector3(Mathf.Sin(a), 0, -Mathf.Cos(a)) * (k == 1 ? 1.5f : -1.5f), 1.4f, 1.0f, MStone2 * 1.4f);
                        }
                        _moSpawn = new Vector3(0, 1.8f, -2f);
                    }
                    break;
                case 5: // 月の玉座：大将との戦い（途中でふちが崩れる）
                    Disc(Vector3.zero, ArenaR, 0, MStone);
                    Ring(Vector3.zero, 26.5f, 0, MGold); Ring(Vector3.zero, ArenaR - 0.6f, 0, MBlue); Ring(Vector3.zero, 12f, 0, MBlue, 3);
                    break;
                default: // 月の庭
                    Disc(Vector3.zero, ArenaR, 0, MStone);
                    foreach (float rr in new[] { 8f, 20f, 32f }) Ring(Vector3.zero, rr, 0, MBlue);
                    Ring(Vector3.zero, ArenaR - 0.6f, 0, MGold);
                    for (int i = 0; i < 4; i++)
                    {
                        float a = i / 4f * Mathf.PI * 2 + Mathf.PI / 4;
                        var c = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 22f;
                        Torii(c, Mathf.Atan2(-Mathf.Sin(a), Mathf.Cos(a)) * Mathf.Rad2Deg);
                    }
                    break;
            }
            StageDeco(s);
            Physics.SyncTransforms();
        }

        /// <summary>大将の戦いの途中：ふちが崩れて、内側 26.5m だけになる。</summary>
        void CollapseOuter()
        {
            if (_stage == null) return;
            var old = _stage;
            _stage = new GameObject("舞台：崩れたあと").transform; _stage.SetParent(_map, false);
            _deco = new GameObject("飾り（床ではない）").transform; _deco.SetParent(_stage, false);
            Disc(Vector3.zero, 26.5f, 0, MStone); Ring(Vector3.zero, 26f, 0, MGold); Ring(Vector3.zero, 12f, 0, MBlue, 3);
            // 崩れたかけら（落ちていく見た目）
            for (int i = 0; i < 18; i++)
            {
                float a = i / 18f * Mathf.PI * 2; var p = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * Random.Range(29f, 42f);
                var g = Block(PrimitiveType.Cube, _stage, p, new Vector3(Random.Range(2f, 5f), 1f, Random.Range(2f, 5f)), MStone, false, new Vector3(Random.Range(-30f, 30f), Random.Range(0, 360f), Random.Range(-30f, 30f)));
                _cans.Add((g.transform, p, p + Vector3.down * 40f, 0, Random.Range(1.5f, 3f)));
            }
            Destroy(old.gameObject);
            Physics.SyncTransforms();
            Kick(4f); Play(_sBoom, 1f);
        }

        // ───────── 足もと ─────────

        bool IsStage(Collider c) => c != null && _stage != null && c.transform.IsChildOf(_stage);
        /// <summary>立てる床か（鳥居・壁・飾りは床ではない）。</summary>
        bool IsFloor(Collider c) => IsStage(c) && (_deco == null || !c.transform.IsChildOf(_deco));
        Transform _deco;

        /// <summary>p の真下の舞台の床。fromY より upLimit 以上高い所と、downLimit より低い所は見ない。</summary>
        bool GroundY(Vector3 p, float fromY, out float gy, float downLimit = 2.6f, float upLimit = 1.1f)
        {
            gy = -99f; bool ok = false;
            foreach (var h in Physics.RaycastAll(new Vector3(p.x, fromY + upLimit + 0.2f, p.z), Vector3.down, upLimit + downLimit + 0.4f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (!IsFloor(h.collider)) continue;
                if (h.point.y > gy) { gy = h.point.y; ok = true; }
            }
            return ok;
        }

        /// <summary>歩く敵を1歩すすめる：壁にそってすべる・すき間や高い段には行かない。</summary>
        Vector3 StepWalker(Vector3 p, Vector3 delta)
        {
            delta.y = 0;
            if (delta.sqrMagnitude < 0.000001f) return p;
            if (Physics.SphereCast(p + Vector3.up * 1.2f, 0.45f, delta.normalized, out var h, delta.magnitude + 0.5f, ~0, QueryTriggerInteraction.Ignore) && IsStage(h.collider))
            {
                delta = Vector3.ProjectOnPlane(delta, h.normal); delta.y = 0;
                if (Physics.SphereCast(p + Vector3.up * 1.2f, 0.45f, delta.normalized, out _, delta.magnitude + 0.5f, ~0, QueryTriggerInteraction.Ignore)) return p;
            }
            var np = p + delta;
            if (!GroundY(np, p.y, out float gy)) return p;
            np.y = gy; return np;
        }

        // ───────── 敵を作る ─────────

        static readonly Color KGreen = new(0.32f, 0.55f, 0.36f), KSkin = new(0.92f, 0.88f, 0.84f), KRed = new(0.8f, 0.18f, 0.16f), KBlack = new(0.08f, 0.08f, 0.1f),
            KBox = new(0.62f, 0.46f, 0.3f), KNeon = new(1f, 0.3f, 0.8f), KCyan = new(0.4f, 1f, 1f), KGums = new(0.75f, 0.35f, 0.4f);

        Foe SpawnFoe(FoeKind k, Vector3 at)
        {
            var f = new Foe { kind = k };
            var root = new GameObject(k.ToString()).transform; root.SetParent(transform, false);
            root.position = at; f.tr = root;
            var body = new GameObject("体").transform; body.SetParent(root, false); f.body = body;
            float hp = 100;
            switch (k)
            {
                case FoeKind.Kappa: // スマホ河童：前かがみで、光るスマホをのぞきこんだまま。むき出しの歯ぐき
                    hp = 260; f.speed = 5.5f;
                    Block(PrimitiveType.Capsule, body, new Vector3(0, 0.85f, 0), new Vector3(0.75f, 0.6f, 0.65f), KGreen, true, new Vector3(20, 0, 0));
                    Block(PrimitiveType.Sphere, body, new Vector3(0, 0.95f, -0.32f), new Vector3(0.8f, 0.9f, 0.4f), new Color(0.25f, 0.35f, 0.2f)); // 甲羅
                    foreach (float s in new[] { -1f, 1f }) Block(PrimitiveType.Cube, body, new Vector3(s * 0.45f, 0.55f, 0.15f), new Vector3(0.08f, 0.9f, 0.08f), KGreen, false, new Vector3(-15, 0, s * 12)); // 長い腕
                    f.head = Block(PrimitiveType.Sphere, body, new Vector3(0, 1.55f, 0.2f), Vector3.one * 0.62f, KGreen).transform;
                    Block(PrimitiveType.Cube, f.head, new Vector3(0, -0.2f, 0.42f), new Vector3(0.42f, 0.16f, 0.2f), KGums, false); // 歯ぐき
                    for (int i = 0; i < 5; i++) Block(PrimitiveType.Cube, f.head, new Vector3(-0.16f + i * 0.08f, -0.14f, 0.52f), new Vector3(0.05f, 0.08f, 0.04f), Color.white, false);
                    foreach (float s in new[] { -1f, 1f }) { Block(PrimitiveType.Sphere, f.head, new Vector3(s * 0.2f, 0.12f, 0.4f), Vector3.one * 0.26f, new Color(1f, 0.92f, 0.85f), false); Block(PrimitiveType.Sphere, f.head, new Vector3(s * 0.23f, 0.1f, 0.52f), Vector3.one * 0.06f, KRed, false, null, true); }
                    f.a = Block(PrimitiveType.Cube, body, new Vector3(0, 1.15f, 0.55f), new Vector3(0.28f, 0.45f, 0.04f), KCyan, false, new Vector3(-50, 0, 0), true).transform; // スマホ
                    {
                        // 皿：弱点（当たると本体に大きく効く）
                        var dish = Block(PrimitiveType.Cylinder, f.head, new Vector3(0, 0.5f, 0), new Vector3(0.85f, 0.05f, 0.85f), new Color(0.85f, 0.95f, 1f), true, null, true);
                        Weak(f, dish, 1.7f);
                    }
                    break;
                case FoeKind.Vending: // 自販機の付喪神：ひとつ目で、細い足でよたよた歩く。正面はかたい
                    hp = 480; f.speed = 2.4f; f.turn = 1.3f;
                    Block(PrimitiveType.Cube, body, new Vector3(0, 1.9f, 0), new Vector3(1.3f, 2.1f, 0.9f), new Color(0.85f, 0.15f, 0.2f));
                    Block(PrimitiveType.Cube, body, new Vector3(0, 2.15f, 0.46f), new Vector3(1.05f, 1.0f, 0.03f), new Color(0.75f, 0.95f, 1f), false, null, true);
                    for (int i = 0; i < 6; i++) Block(PrimitiveType.Cylinder, body, new Vector3(-0.38f + (i % 3) * 0.38f, 2.45f - (i / 3) * 0.45f, 0.5f), new Vector3(0.18f, 0.14f, 0.18f), Color.HSVToRGB(i / 6f, 0.7f, 0.9f), false);
                    Block(PrimitiveType.Cube, body, new Vector3(0, 1.9f, -0.47f), new Vector3(1.0f, 1.6f, 0.05f), new Color(1f, 0.85f, 0.3f), false, null, true); // うしろの光る弱いところ
                    f.head = Block(PrimitiveType.Sphere, body, new Vector3(0, 3.25f, 0.1f), new Vector3(0.9f, 0.7f, 0.7f), KSkin).transform;
                    Block(PrimitiveType.Sphere, f.head, new Vector3(0, 0, 0.42f), new Vector3(0.45f, 0.55f, 0.2f), KRed, false, null, true);
                    foreach (float s in new[] { -1f, 1f }) Block(PrimitiveType.Cube, body, new Vector3(s * 0.4f, 0.42f, 0), new Vector3(0.1f, 0.85f, 0.1f), KBlack, false);
                    break;
                case FoeKind.Tengu: // 配達天狗：段ボールを背負って、空の高い所を飛ぶ
                    hp = 300; f.speed = 7f; f.hoverY = f.baseHover = 7f;
                    Block(PrimitiveType.Capsule, body, Vector3.zero, new Vector3(0.6f, 0.55f, 0.5f), new Color(0.2f, 0.25f, 0.4f));
                    f.head = Block(PrimitiveType.Sphere, body, new Vector3(0, 0.75f, 0), Vector3.one * 0.55f, KRed).transform;
                    Block(PrimitiveType.Cylinder, f.head, new Vector3(0, 0, 0.55f), new Vector3(0.11f, 0.45f, 0.11f), KRed, false, new Vector3(80, 0, 0));
                    foreach (float s in new[] { -1f, 1f }) Block(PrimitiveType.Sphere, f.head, new Vector3(s * 0.15f, 0.1f, 0.4f), Vector3.one * 0.1f, new Color(1f, 0.9f, 0.3f), false, null, true);
                    Block(PrimitiveType.Cube, body, new Vector3(0, 0.15f, -0.5f), new Vector3(0.8f, 0.7f, 0.55f), KBox, true);
                    Block(PrimitiveType.Cube, body, new Vector3(0, 0.15f, -0.78f), new Vector3(0.4f, 0.2f, 0.02f), KCyan, false, null, true);
                    f.a = new GameObject("左の羽").transform; f.a.SetParent(body, false); f.a.localPosition = new Vector3(-0.35f, 0.35f, -0.2f);
                    f.b = new GameObject("右の羽").transform; f.b.SetParent(body, false); f.b.localPosition = new Vector3(0.35f, 0.35f, -0.2f);
                    Block(PrimitiveType.Cube, f.a, new Vector3(-0.9f, 0, 0), new Vector3(1.8f, 0.06f, 0.8f), KBlack, false);
                    Block(PrimitiveType.Cube, f.b, new Vector3(0.9f, 0, 0), new Vector3(1.8f, 0.06f, 0.8f), KBlack, false);
                    break;
                case FoeKind.Rokuro: // イヤホンのろくろ首：体には当たらない（首から上だけ）
                    hp = 340; f.speed = 3f;
                    Block(PrimitiveType.Capsule, body, new Vector3(0, 1.0f, 0), new Vector3(0.55f, 1.0f, 0.4f), new Color(0.15f, 0.15f, 0.2f), false);
                    f.a = new GameObject("首").transform; f.a.SetParent(body, false); f.a.localPosition = new Vector3(0, 1.9f, 0);
                    for (int i = 0; i < 8; i++) Block(PrimitiveType.Sphere, f.a, new Vector3(0, 0, i * 0.3f), Vector3.one * 0.2f, KSkin, false);
                    f.head = Block(PrimitiveType.Sphere, f.a, new Vector3(0, 0.1f, 2.4f), new Vector3(0.6f, 0.7f, 0.6f), KSkin).transform;
                    Block(PrimitiveType.Cube, f.head, new Vector3(0, 0.25f, -0.05f), new Vector3(1.05f, 0.6f, 0.9f), KBlack, false);
                    Block(PrimitiveType.Cube, f.head, new Vector3(0, -0.2f, 0.42f), new Vector3(0.3f, 0.05f, 0.05f), KRed, false); // 笑った口
                    foreach (float s in new[] { -1f, 1f }) { Block(PrimitiveType.Sphere, f.head, new Vector3(s * 0.48f, 0, 0), Vector3.one * 0.22f, Color.white, false); Block(PrimitiveType.Sphere, f.head, new Vector3(s * 0.16f, 0.05f, 0.45f), Vector3.one * 0.08f, KRed, false, null, true); }
                    break;
                case FoeKind.Lantern: // ネオン提灯：舌をたらして飛んでくる。叩くと飛んでいく
                    hp = 120; f.speed = 6f; f.hoverY = f.baseHover = 1.6f;
                    f.head = Block(PrimitiveType.Cylinder, body, Vector3.zero, new Vector3(0.9f, 0.6f, 0.9f), KNeon, true, null, true).transform;
                    foreach (float s in new[] { -0.55f, 0.55f }) Block(PrimitiveType.Cylinder, body, new Vector3(0, s, 0), new Vector3(0.6f, 0.06f, 0.6f), KBlack, false);
                    Block(PrimitiveType.Sphere, body, new Vector3(0, 0.15f, 0.42f), new Vector3(0.35f, 0.3f, 0.1f), Color.white, false);
                    Block(PrimitiveType.Sphere, body, new Vector3(0, 0.15f, 0.47f), new Vector3(0.12f, 0.12f, 0.05f), KBlack, false);
                    f.a = Block(PrimitiveType.Cube, body, new Vector3(0, -0.4f, 0.47f), new Vector3(0.16f, 0.7f, 0.04f), KRed, false).transform;
                    break;
                case FoeKind.Boss: // 電脳がしゃどくろ：大きな頭蓋骨と、ふたつの手
                    hp = 2600; f.speed = 2f; f.hoverY = f.baseHover = 5.2f;
                    f.head = Block(PrimitiveType.Sphere, body, Vector3.zero, new Vector3(5.2f, 5.6f, 5.4f), new Color(0.9f, 0.9f, 0.86f)).transform;
                    Block(PrimitiveType.Cube, body, new Vector3(0, -2.6f, 0.9f), new Vector3(3.4f, 1.3f, 2.6f), new Color(0.85f, 0.85f, 0.8f));
                    for (int i = 0; i < 6; i++) Block(PrimitiveType.Cube, body, new Vector3(-1.25f + i * 0.5f, -2f, 2.2f), new Vector3(0.35f, 0.55f, 0.2f), Color.white, false);
                    foreach (float s in new[] { -1f, 1f })
                    {
                        Block(PrimitiveType.Sphere, body, new Vector3(s * 1.15f, 0.4f, 2.25f), new Vector3(1.3f, 1.4f, 0.8f), KBlack, false);
                        Block(PrimitiveType.Sphere, body, new Vector3(s * 1.15f, 0.4f, 2.6f), Vector3.one * 0.45f, KRed, false, null, true);
                    }
                    Block(PrimitiveType.Cube, body, new Vector3(0, -0.8f, 2.55f), new Vector3(0.5f, 0.7f, 0.3f), KBlack, false);
                    for (int i = 0; i < 5; i++) Block(PrimitiveType.Cube, body, new Vector3(Random.Range(-2f, 2f), Random.Range(-2f, 2.5f), 2.5f), new Vector3(Random.Range(0.8f, 2.4f), 0.06f, 0.05f), KCyan, false, null, true);
                    f.a = new GameObject("左手").transform; f.a.SetParent(root, false); f.a.localPosition = new Vector3(-7, 2, 3);
                    f.b = new GameObject("右手").transform; f.b.SetParent(root, false); f.b.localPosition = new Vector3(7, 2, 3);
                    foreach (var hnd in new[] { f.a, f.b })
                    {
                        Block(PrimitiveType.Cube, hnd, Vector3.zero, new Vector3(2.4f, 0.7f, 2.6f), new Color(0.88f, 0.88f, 0.84f));
                        for (int i = 0; i < 4; i++) Block(PrimitiveType.Cube, hnd, new Vector3(-0.85f + i * 0.56f, -0.1f, 1.9f), new Vector3(0.3f, 0.32f, 1.5f), new Color(0.88f, 0.88f, 0.84f), false);
                        Block(PrimitiveType.Sphere, hnd, new Vector3(0, 0.4f, 0), Vector3.one * 0.6f, KRed, false, null, true); // 手の甲の赤い目（こわせる印）
                    }
                    f.ta = HandTarget(f, f.a); f.tb = HandTarget(f, f.b);
                    _boss = f;
                    break;
            }
            FoeDetail(f);
            f.t = root.gameObject.AddComponent<SengokuTarget>();
            f.t.team = 2; f.t.maxHp = f.t.hp = hp * LvHp; f.t.respawn = 0; f.t.visual = false; f.t.label = k == FoeKind.Boss ? "がしゃどくろ" : "月の使者";
            f.t.takeMul = k == FoeKind.Boss ? 0.06f : k == FoeKind.Lantern ? 0.5f : 2.2f;
            if (k == FoeKind.Vending) { f.t.frontGuard = 0.9f; f.t.facing = root.forward; }
            var ff = f;
            f.t.onDown = t => FoeDown(ff);
            f.t.onHit = (t, d, p) => FoeHit(ff, d, p);
            f.atkT = Random.Range(1.8f, 3.2f) / LvRate;
            f.phase = Random.value * 10f;
            if (f.hoverY > 0) root.position = new Vector3(at.x, at.y + f.hoverY, at.z);
            Sparks(root.position + Vector3.up, new Color(0.7f, 0.9f, 1f), k == FoeKind.Boss ? 60 : 16);
            Boom(new Vector3(at.x, at.y + 0.2f, at.z), k == FoeKind.Boss ? 3f : 0.8f, new Color(0.6f, 0.85f, 1f));
            _foes.Add(f);
            if (_moSeen.Add((int)k)) MoonCenter("", Color.white, 0, FoeHints[(int)k]);
            return f;
        }

        /// <summary>弱点：そこに当たると、本体に mul 倍で効く。</summary>
        void Weak(Foe f, GameObject g, float mul)
        {
            var w = g.AddComponent<SengokuTarget>();
            w.team = 2; w.maxHp = w.hp = 1e9f; w.respawn = 0; w.visual = false; w.quiet = true;
            w.onHit = (t, d, p) =>
            {
                if (f.dieT >= 0 || f.t == null || f.t.Down) return;
                f.t.Hit(d * mul, p, Vector3.down, true);
                if (Time.time > f.hintT) { ShowText(p + Vector3.up * 0.4f, "弱点！", Board.Gold); f.hintT = Time.time + 0.6f; }
            };
        }

        SengokuTarget HandTarget(Foe f, Transform hand)
        {
            var t = hand.gameObject.AddComponent<SengokuTarget>();
            t.team = 2; t.maxHp = t.hp = 650 * LvHp; t.respawn = 0; t.visual = false; t.label = "がしゃどくろの手"; t.takeMul = 2.2f;
            t.onDown = x =>
            {
                Sparks(hand.position, new Color(1f, 0.5f, 0.4f), 40); Boom(hand.position, 1.5f, new Color(1f, 0.6f, 0.4f)); Play(_sBoom, 0.8f);
                hand.gameObject.SetActive(false);
                if ((f.ta == null || f.ta.Down) && (f.tb == null || f.tb.Down)) BossExpose(f);
            };
            return t;
        }

        void BossExpose(Foe f)
        {
            // 両手をこわした：頭が落ちてきて、しばらく効く
            f.exposeT = 11f; f.hoverY = 2.4f; f.t.takeMul = 2.6f; f.busyT = 1.5f;
            foreach (var w in _warns.ToArray()) if (w.owner == "boss" && w.go) { Destroy(w.go); _warns.Remove(w); }
            MoonCenter("", Color.white, 0, "頭が落ちてきた！　いまだ");
        }

        void BossRegrow(Foe f)
        {
            f.hoverY = f.baseHover; f.t.takeMul = 0.06f;
            foreach (var (hnd, t) in new[] { (f.a, f.ta), (f.b, f.tb) })
            {
                if (hnd == null || t == null) continue;
                hnd.gameObject.SetActive(true); t.Revive();
                hnd.localPosition = new Vector3(hnd == f.a ? -7 : 7, 2, 3);
                Sparks(hnd.position, new Color(0.6f, 0.9f, 1f), 20);
            }
            MoonCenter("", Color.white, 0, "手が生えなおした。もう一度こわせ");
        }

        void FoeHit(Foe f, float d, Vector3 p)
        {
            if (f.dieT >= 0) return;
            switch (f.kind)
            {
                case FoeKind.Vending:
                    // 正面から当てたときは、うしろへ回れと知らせる
                    var v = p - f.tr.position; v.y = 0;
                    if (Vector3.Dot(v.normalized, f.tr.forward) > 0.3f && Time.time > f.hintT) { ShowText(p + Vector3.up * 0.4f, "かたい！うしろへ", new Color(0.75f, 0.75f, 0.8f)); f.hintT = Time.time + 2f; }
                    break;
                case FoeKind.Lantern:
                    // 叩かれると、叩かれた向きへ飛んでいく
                    var away = f.tr.position - EyePos; away.y = 0;
                    f.knockV = away.normalized * 22f + Vector3.up * 2f; f.knockT = 1.1f; f.busyT = 1.2f;
                    foreach (var w in _warns.ToArray()) if (w.owner == f.GetHashCode().ToString() && w.go) { Destroy(w.go); _warns.Remove(w); }
                    break;
                case FoeKind.Boss:
                    if (f.t.takeMul < 0.1f && Time.time > f.hintT) { ShowText(p + Vector3.up * 0.4f, "効かない！手をねらえ", new Color(0.75f, 0.75f, 0.8f)); f.hintT = Time.time + 2.5f; }
                    break;
            }
        }

        void FoeDown(Foe f)
        {
            if (f.dieT >= 0) return;
            f.dieT = f.kind == FoeKind.Boss ? 2.5f : 0.7f;
            _moKills++;
            Sparks(f.tr.position + Vector3.up, new Color(0.75f, 0.9f, 1f), f.kind == FoeKind.Boss ? 80 : 20);
            if (f.kind == FoeKind.Boss) { Boom(f.tr.position, 4f, new Color(1f, 0.85f, 0.5f)); Play(_sBoom, 1f); NightLook(true, false); }
            if (f.kind == FoeKind.Lantern) LanternBoom(f);
            string id = f.GetHashCode().ToString();
            foreach (var w in _warns.ToArray()) if ((w.owner == id || (f.kind == FoeKind.Boss && w.owner == "boss")) && w.go) { Destroy(w.go); _warns.Remove(w); }
        }

        /// <summary>提灯の爆発：まわりの使者に大きく効く（自分も近いと少し痛い）。</summary>
        void LanternBoom(Foe f)
        {
            var at = f.tr.position;
            Explode(at, 120f, 5.5f, true, 1);
            var me = _rig.transform.position;
            if (Vector3.Distance(at, me + Vector3.up) < 3.5f && !_moDead && _moInvT <= 0) _me.Hit(12f * LvDmg, me + Vector3.up, me - at, true);
            Boom(at, 2f, KNeon);
        }

        // ───────── 敵の動き ─────────

        void FoesTick(float dt)
        {
            var me = _rig.transform.position;
            bool fight = _moPhase == MoPhase.Fight;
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
                f.phase += dt; f.busyT -= dt; f.stunT -= dt;
                var p = f.tr.position;
                var to = me - p; to.y = 0; float dist = to.magnitude; var dir = dist > 0.01f ? to / dist : Vector3.forward;
                if (f.kind == FoeKind.Vending) f.t.facing = f.tr.forward;

                // 飛ばされた提灯：ほかの使者にぶつかると爆発
                if (f.knockT > 0)
                {
                    f.knockT -= dt;
                    f.tr.position = p + f.knockV * dt; f.knockV *= 1f - 1.2f * dt;
                    f.tr.Rotate(0, 720f * dt, 0, Space.World);
                    foreach (var o in _foes)
                        if (o != f && o.dieT < 0 && o.tr != null && Vector3.Distance(o.tr.position + Vector3.up, f.tr.position) < 2.6f) { f.t.Hit(99999f, f.tr.position, Vector3.up); ShowText(f.tr.position + Vector3.up, "ドカン！", KNeon); break; }
                    continue;
                }
                // 目を回している（突進のあと・急降下のあと）
                if (f.stunT > 0)
                {
                    if (Random.value < 0.25f) Sparks(f.tr.position + Vector3.up * 2f, new Color(1f, 0.95f, 0.4f), 1);
                    if (f.kind == FoeKind.Tengu) f.tr.position = Vector3.Lerp(p, new Vector3(p.x, GroundOr(p, 0) + 0.2f, p.z), 1 - Mathf.Exp(-8f * dt));
                    Animate(f, dt, false);
                    continue;
                }
                if (!f.dashing) f.tr.rotation = Quaternion.Slerp(f.tr.rotation, Quaternion.LookRotation(dir), 1 - Mathf.Exp(-(f.kind == FoeKind.Boss ? 1.5f : f.turn) * dt));
                if (f.dashing)
                {
                    float sp = (f.kind == FoeKind.Tengu ? 36f : 24f) * dt;
                    var d = f.dashTo - p;
                    if (f.kind == FoeKind.Tengu)
                    {
                        if (d.magnitude <= sp) { f.tr.position = f.dashTo; f.dashing = false; f.stunT = 2.6f; Boom(f.dashTo, 1f, new Color(1f, 0.6f, 0.4f)); }
                        else f.tr.position = p + d.normalized * sp;
                    }
                    else
                    {
                        var np = StepWalker(p, Vector3.ClampMagnitude(new Vector3(d.x, 0, d.z), sp));
                        bool stuck = (np - p).sqrMagnitude < 0.0001f;
                        f.tr.position = np;
                        if (stuck || new Vector3(d.x, 0, d.z).magnitude <= sp) { f.dashing = false; if (f.kind == FoeKind.Kappa) f.stunT = 1.7f; }
                    }
                    continue;
                }
                if (f.kind == FoeKind.Boss && f.exposeT > 0) { f.exposeT -= dt; if (f.exposeT <= 0) BossRegrow(f); }
                if (f.kind == FoeKind.Boss) BossStageTick(f);

                // 近づく・まわりこむ
                float want = f.kind switch { FoeKind.Vending => 13f, FoeKind.Rokuro => 10f, FoeKind.Tengu => 9f, FoeKind.Boss => 22f, FoeKind.Lantern => 1.5f, _ => 6f };
                var move = Vector3.zero;
                if (fight && f.busyT <= 0)
                {
                    if (dist > want + 1f) move += dir;
                    else if (dist < want - 2f && f.kind != FoeKind.Lantern) move -= dir * 0.6f;
                    move += Vector3.Cross(Vector3.up, dir) * Mathf.Sin(f.phase * 0.7f + f.GetHashCode()) * 0.6f;
                    foreach (var o in _foes) if (o != f && o.dieT < 0 && o.tr != null) { var aw = p - o.tr.position; aw.y = 0; if (aw.magnitude < 3f && aw.magnitude > 0.01f) move += aw.normalized * (3f - aw.magnitude); }
                }
                float spd = f.speed * (_level >= 3 ? 1.2f : 1f) * (f.kind == FoeKind.Kappa && _moStage == 4 && p.y < 0.5f ? 1.6f : 1f);
                var step = Vector3.ClampMagnitude(move, 1f) * spd * dt;
                if (f.hoverY > 0)
                {
                    var flat = new Vector3(p.x + step.x, 0, p.z + step.z);
                    if (flat.magnitude > ArenaR - 3f) flat = flat.normalized * (ArenaR - 3f);
                    float gy = GroundOr(flat, 0);
                    float y = gy + f.hoverY + Mathf.Sin(f.phase * 2f) * (f.kind == FoeKind.Boss ? 0.6f : 0.3f);
                    f.tr.position = new Vector3(flat.x, Mathf.Lerp(p.y, y, 1 - Mathf.Exp(-3f * dt)), flat.z);
                }
                else
                {
                    var np = StepWalker(p, step);
                    if (new Vector3(np.x, 0, np.z).magnitude > ArenaR - 3f) np = p;
                    if (!GroundY(np, np.y, out _, 0.5f)) { if (GroundY(np, np.y + 3f, out float gy2, 20f)) np.y = gy2; } // 床が変わって宙に浮いたら、下の床へ
                    f.tr.position = np;
                }
                Animate(f, dt, move.magnitude > 0.1f);
                if (fight && !_moDead)
                {
                    f.atkT -= dt;
                    if (f.atkT <= 0 && f.busyT <= 0) Attack(f, me, dist, dir);
                }
            }
        }

        float GroundOr(Vector3 p, float or) => GroundY(p, 10f, out float gy, 30f, 0.5f) ? gy : or;

        void Animate(Foe f, float dt, bool moving)
        {
            float t = f.phase;
            switch (f.kind)
            {
                case FoeKind.Kappa: f.body.localPosition = new Vector3(0, moving ? Mathf.Abs(Mathf.Sin(t * 9f)) * 0.12f : 0, 0); if (f.head) f.head.localRotation = Quaternion.Euler(Mathf.Sin(t * 13f) * 6f, f.stunT > 0 ? t * 400f : Mathf.Sin(t * 3.1f) * 25f, 0); break;
                case FoeKind.Vending: f.body.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(t * 5f) * (moving ? 6f : 2f)); break;
                case FoeKind.Tengu: if (f.a) { float k = f.stunT > 0 ? 2f : 14f; f.a.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(t * k) * 35f); f.b.localRotation = Quaternion.Euler(0, 0, -Mathf.Sin(t * k) * 35f); } break;
                case FoeKind.Rokuro: if (f.a && f.busyT <= 0) f.a.localRotation = Quaternion.Euler(Mathf.Sin(t * 1.7f) * 20f - 30f, Mathf.Sin(t * 1.1f) * 40f, 0); break;
                case FoeKind.Lantern: f.body.localRotation = Quaternion.Euler(0, t * 120f, Mathf.Sin(t * 6f) * 10f); if (f.a) f.a.localRotation = Quaternion.Euler(Mathf.Sin(t * 9f) * 25f, 0, 0); break;
                case FoeKind.Boss:
                    if (f.busyT <= 0 || f.exposeT > 0)
                    {
                        if (f.a && f.a.gameObject.activeSelf) f.a.localPosition = Vector3.Lerp(f.a.localPosition, new Vector3(-7, 2 + Mathf.Sin(t * 1.3f), 3), 1 - Mathf.Exp(-3f * dt));
                        if (f.b && f.b.gameObject.activeSelf) f.b.localPosition = Vector3.Lerp(f.b.localPosition, new Vector3(7, 2 + Mathf.Cos(t * 1.3f), 3), 1 - Mathf.Exp(-3f * dt));
                    }
                    f.body.localPosition = Random.value < 0.03f ? new Vector3(Random.Range(-0.3f, 0.3f), 0, 0) : Vector3.zero;
                    break;
            }
        }

        /// <summary>大将の体力で舞台が変わる：2/3 でふちが崩れ、1/3 で月が隠れて暗くなる。</summary>
        void BossStageTick(Foe f)
        {
            float k = f.t.hp / f.t.maxHp;
            if (!f.collapsed && k < 0.66f)
            {
                f.collapsed = true;
                var w = NewWarn("boss", WShape.Donut, Vector3.zero, Vector3.forward, ArenaR + 2f, 3.6f, 0, 26f, 0, () => CollapseOuter());
                MoonCenter("", Color.white, 0, "舞台のふちが崩れる！　金の輪の内側へ");
            }
            if (!f.dark && k < 0.33f)
            {
                f.dark = true;
                NightLook(true, true);
                MoonCenter("", Color.white, 0, "月が隠れた……　赤い印と、赤い目をたよりに");
            }
        }

        // ───────── 攻撃 ─────────

        void Attack(Foe f, Vector3 me, float dist, Vector3 dir)
        {
            float W = LvWarn, D = LvDmg;
            var fp = f.tr.position; var fg = new Vector3(fp.x, GroundOr(fp, 0), fp.z);
            var g = new Vector3(me.x, GroundOr(me, me.y - 1f), me.z);
            string id = f.GetHashCode().ToString();
            int pat = f.pattern++;
            switch (f.kind)
            {
                case FoeKind.Kappa:
                    if (dist > 15f) { f.atkT = 0.5f; return; }
                    if (_level >= 2 && pat % 3 == 2)
                    {
                        // 水鉄砲：扇形
                        f.busyT = 1.0f * W + 0.4f;
                        NewWarn(id, WShape.Cone, fg, dir, 10f, 1.0f * W, 16f * D, 0, 50f, null);
                    }
                    else if (_level >= 1 && pat % 4 == 1)
                    {
                        // フェイント：突進の帯を見せて、途中で向きを変えて本当の突進
                        var fake = NewWarn(id, WShape.Rect, fg, dir, 2.2f, 0.9f * W, 0, 11f, 0, null);
                        f.busyT = 1.6f * W + 1f;
                        Invoke2(0.5f * W, () =>
                        {
                            if (f.dieT >= 0 || f.tr == null) return;
                            if (fake.go) { Destroy(fake.go); _warns.Remove(fake); }
                            var m2 = _rig.transform.position; var p2 = f.tr.position; var d2 = new Vector3(m2.x - p2.x, 0, m2.z - p2.z).normalized;
                            var end2 = p2 + d2 * 11f;
                            NewWarn(id, WShape.Rect, new Vector3(p2.x, GroundOr(p2, 0), p2.z), d2, 2.2f, 0.5f * W, 20f * D, 11f, 0, () => { if (f.dieT < 0) { f.dashTo = end2; f.dashing = true; } });
                        });
                    }
                    else
                    {
                        var end = fp + dir * 11f;
                        f.busyT = 0.9f * W + 0.5f;
                        NewWarn(id, WShape.Rect, fg, dir, 2.2f, 0.9f * W, 20f * D, 11f, 0, () => { if (f.dieT < 0) { f.dashTo = end; f.dashing = true; } });
                    }
                    f.atkT = Random.Range(2.4f, 3.4f) / LvRate;
                    break;
                case FoeKind.Vending:
                    f.busyT = 1.2f;
                    switch (pat % 3)
                    {
                        case 0: // ばらまき
                            for (int i = 0; i < 4; i++)
                            {
                                var c = i == 0 ? g : g + Quaternion.Euler(0, Random.Range(0f, 360f), 0) * Vector3.forward * Random.Range(3f, 6f);
                                float t = (1.3f + i * 0.2f) * W;
                                NewWarn(id, WShape.Circle, c, Vector3.forward, 2.3f, t, 22f * D, 0, 0, null);
                                Can(fp + Vector3.up * 3.3f, c, t);
                            }
                            break;
                        case 1: // 一列：自分へ向かって順番に
                            for (int i = 0; i < 7; i++)
                            {
                                var c = fg + dir * (3f + i * 2.6f);
                                float t = (1.0f + i * 0.18f) * W;
                                NewWarn(id, WShape.Circle, c, Vector3.forward, 1.7f, t, 18f * D, 0, 0, null);
                                Can(fp + Vector3.up * 3.3f, c, t);
                            }
                            break;
                        default: // 転がって追ってくる缶
                            NewWarn(id, WShape.Circle, g, Vector3.forward, 2.6f, 2.4f * W, 28f * D, 0, 0, null).follow = 1.7f * W;
                            break;
                    }
                    f.atkT = Random.Range(3.2f, 4.2f) / LvRate;
                    break;
                case FoeKind.Tengu:
                    if (dist > 22f) { f.atkT = 0.5f; return; }
                    switch (pat % 3)
                    {
                        case 0: // 急降下：足もとの丸 → 落ちてきて、しばらく地面で動けない
                            f.busyT = 1.2f * W + 0.8f;
                            NewWarn(id, WShape.Circle, g, Vector3.forward, 3f, 1.2f * W, 26f * D, 0, 0, null);
                            f.dashTo = g + Vector3.up * 0.3f;
                            Invoke2(1.2f * W - 0.15f, () => { if (f.dieT < 0) f.dashing = true; });
                            break;
                        case 1: // 風：扇形。当たると押し出される（浮島では落ちるかも）
                            f.busyT = 1.1f * W + 0.3f;
                            var w = NewWarn(id, WShape.Cone, fg, dir, 16f, 1.1f * W, 8f * D, 0, 40f, null);
                            var push = dir;
                            w.onHitMe = () => { _vel += push * 16f + Vector3.up * 6f; _grounded = false; };
                            break;
                        default: // 羽の雨：時間差の小さな丸
                            f.busyT = 1.2f;
                            for (int i = 0; i < 6; i++)
                            {
                                var c = g + Quaternion.Euler(0, i * 60f + Random.Range(-15f, 15f), 0) * Vector3.forward * (i == 0 ? 0 : Random.Range(2f, 5f));
                                NewWarn(id, WShape.Circle, c, Vector3.forward, 1.6f, (0.9f + i * 0.22f) * W, 12f * D, 0, 0, null);
                            }
                            break;
                    }
                    f.atkT = Random.Range(2.8f, 3.8f) / LvRate;
                    break;
                case FoeKind.Rokuro:
                    if (dist > 18f) { f.atkT = 0.5f; return; }
                    if (f.a) f.a.localRotation = Quaternion.identity;
                    switch (pat % 3)
                    {
                        case 0: // まっすぐ薙ぐ（跳べば当たらない）
                            f.busyT = 1.2f * W + 0.6f;
                            NewWarn(id, WShape.Rect, fg, dir, 2.6f, 1.2f * W, 26f * D, 18f, 0, () => Neck(f, 0));
                            break;
                        case 1: // 大きく横に薙ぐ：扇形
                            f.busyT = 1.3f * W + 0.6f;
                            NewWarn(id, WShape.Cone, fg, dir, 13f, 1.3f * W, 24f * D, 0, 120f, () => Neck(f, 1));
                            break;
                        default: // つかみ：追ってくる小さな丸。つかまると引き寄せられて動けない
                            f.busyT = 2f * W + 0.6f;
                            var gw = NewWarn(id, WShape.Circle, g, Vector3.forward, 1.8f, 2f * W, 18f * D, 0, 0, () => Neck(f, 0));
                            gw.follow = 1.5f * W;
                            gw.onHitMe = () => { _stunT = Mathf.Max(_stunT, 0.9f); var back = f.tr.position - _rig.transform.position; back.y = 0; _vel += back.normalized * 8f; MoonCenter("", Color.white, 0, "つかまった！"); };
                            break;
                    }
                    f.atkT = Random.Range(2.8f, 3.6f) / LvRate;
                    break;
                case FoeKind.Lantern:
                    if (dist > 3.8f) { f.atkT = 0.2f; return; }
                    f.busyT = 99f;
                    NewWarn(id, WShape.Circle, fg, Vector3.forward, 4.5f, 1.1f * W, 30f * D, 0, 0, () => { if (f.dieT < 0) f.t.Hit(99999f, f.tr.position, Vector3.up); });
                    f.atkT = 99f;
                    break;
                case FoeKind.Boss:
                    BossAttack(f, g, dir);
                    break;
            }
        }

        void BossAttack(Foe f, Vector3 g, Vector3 dir)
        {
            float W = LvWarn, D = LvDmg;
            if (f.exposeT > 0) { f.atkT = 0.5f; return; } // 頭が落ちている間は攻撃しない
            bool rage = f.t.hp < f.t.maxHp * 0.5f;
            float k = rage ? 0.85f : 1f;
            int pat = f.pattern++ % 7;
            var fp = f.tr.position; var fg = new Vector3(fp.x, GroundOr(fp, 0), fp.z);
            const string id = "boss";
            bool handsUp = (f.ta != null && !f.ta.Down) || (f.tb != null && !f.tb.Down);
            if (pat == 0 && !handsUp) pat = 1;
            switch (pat)
            {
                case 0: // 手でたたきつける（残っている手の数だけ・怒ると2回ずつ）
                    {
                        int n = 0;
                        foreach (var (hnd, t) in new[] { (f.a, f.ta), (f.b, f.tb) })
                        {
                            if (t == null || t.Down) continue;
                            for (int r = 0; r < (rage ? 2 : 1); r++)
                            {
                                var c = n == 0 && r == 0 ? g : g + Quaternion.Euler(0, Random.Range(0f, 360f), 0) * Vector3.forward * Random.Range(5f, 9f);
                                float tt = (1.4f + n * 0.4f + r * 0.8f) * W * k;
                                NewWarn(id, WShape.Circle, c, Vector3.forward, 5f, tt, 38f * D, 0, 0, null);
                                HandSlam(hnd, c, tt);
                            }
                            n++;
                        }
                        f.busyT = 2.2f; f.atkT = (rage ? 2.6f : 3.4f) / LvRate;
                    }
                    break;
                case 1: // 目からの光線：自分へ向けた長い帯（怒ると2本）
                    {
                        var d = dir;
                        NewWarn(id, WShape.Rect, fg, d, 3.4f, 1.3f * W * k, 42f * D, 80f, 0, () => Beam(fg, d));
                        if (rage) { var d2 = Quaternion.Euler(0, Random.value < 0.5f ? 20f : -20f, 0) * d; NewWarn(id, WShape.Rect, fg, d2, 3.4f, 1.8f * W * k, 42f * D, 80f, 0, () => Beam(fg, d2)); }
                        f.busyT = 1.6f; f.atkT = (rage ? 2.4f : 3.2f) / LvRate;
                    }
                    break;
                case 2: // 掃き払い：太い帯が順番に流れてくる（すき間へ）
                    {
                        var side = Vector3.Cross(Vector3.up, dir);
                        int n = 6, gap = Random.Range(1, n - 1);
                        for (int i = 0; i < n; i++)
                        {
                            if (i == gap) continue;
                            var start = g + dir * (-16f + i * 6.2f) - side * 45f;
                            NewWarn(id, WShape.Rect, start, side, 5.4f, (1.2f + i * 0.4f) * W * k, 30f * D, 90f, 0, null);
                        }
                        f.busyT = 3f; f.atkT = (rage ? 4f : 5f) / LvRate;
                    }
                    break;
                case 3: // 十字：自分の足もとで交わる2本の帯
                    {
                        float a = Random.Range(0f, 90f);
                        var d1 = Quaternion.Euler(0, a, 0) * Vector3.forward; var d2 = Quaternion.Euler(0, a + 90f, 0) * Vector3.forward;
                        NewWarn(id, WShape.Rect, g - d1 * 30f, d1, 4f, 1.5f * W * k, 34f * D, 60f, 0, null);
                        NewWarn(id, WShape.Rect, g - d2 * 30f, d2, 4f, 1.5f * W * k, 34f * D, 60f, 0, null);
                        if (rage) { var d3 = Quaternion.Euler(0, 45f, 0) * d1; NewWarn(id, WShape.Rect, g - d3 * 30f, d3, 4f, 2.2f * W * k, 34f * D, 60f, 0, null); }
                        f.busyT = 2f; f.atkT = (rage ? 2.8f : 3.6f) / LvRate;
                    }
                    break;
                case 4: // ドーナツ：まん中だけ安全（大将のまわり）→ 近づけ
                    {
                        NewWarn(id, WShape.Donut, fg, Vector3.forward, 30f, 2.2f * W * k, 40f * D, 0, 6f, null).r2 = 6f;
                        f.busyT = 2.6f; f.atkT = (rage ? 3.2f : 4f) / LvRate;
                    }
                    break;
                case 5: // ここだけ安全：舞台じゅうが危ない。光る輪の中へ走れ
                    {
                        Vector3 safe = Vector3.zero;
                        for (int n = 0; n < 20; n++)
                        {
                            var q = new Vector3(Random.Range(-1f, 1f), 0, Random.Range(-1f, 1f)) * (f.collapsed ? 20f : 34f);
                            if (Vector3.Distance(q, new Vector3(g.x, 0, g.z)) > 10f && Vector3.Distance(q, new Vector3(g.x, 0, g.z)) < 20f) { safe = q; break; }
                        }
                        var w = NewWarn(id, WShape.SafeSpot, Vector3.zero, Vector3.forward, ArenaR + 2f, 3.2f * W * k, 45f * D, 0, 4.5f, null);
                        w.safe = new Vector3(safe.x, GroundOr(safe, 0), safe.z);
                        PlaceSafe(w);
                        f.busyT = 3.5f; f.atkT = (rage ? 4f : 5f) / LvRate;
                    }
                    break;
                default: // 呼び寄せ：使者を2〜3体
                    {
                        int n = 2 + (rage ? 1 : 0);
                        for (int i = 0; i < n; i++) _moQueue.Add((int)(i % 3 == 0 ? FoeKind.Lantern : i % 3 == 1 ? FoeKind.Kappa : FoeKind.Tengu));
                        MoonCenter("", Color.white, 0, "がしゃどくろが、使者を呼んだ　―　提灯をぶつけろ");
                        f.busyT = 2f; f.atkT = 3.5f / LvRate;
                    }
                    break;
            }
        }

        // ───────── 予告の印 ─────────

        static readonly Color WarnC = new(1f, 0.12f, 0.08f), SafeC = new(0.3f, 1f, 0.85f);

        /// <summary>
        /// 地面の印を出す。time 秒後に当たる。Circle：r／Rect：幅 r・長さ len（c から dir へ）／Cone：半径 r・角度 ang／
        /// Donut：外 r・内 r2（内は安全）／SafeSpot：c を中心に r の中ぜんぶ、ただし safe のまわり r2 は安全。
        /// </summary>
        Warn NewWarn(string owner, WShape shape, Vector3 c, Vector3 dir, float r, float time, float dmg, float len, float angOrInner, System.Action fire)
        {
            var w = new Warn { owner = owner ?? "", shape = shape, c = c, dir = dir.sqrMagnitude > 0.001f ? new Vector3(dir.x, 0, dir.z).normalized : Vector3.forward, r = r, len = len, t = 0, max = Mathf.Max(0.25f, time), dmg = dmg, fire = fire };
            if (shape == WShape.Cone) w.ang = angOrInner;
            if (shape == WShape.Donut || shape == WShape.SafeSpot) w.r2 = angOrInner;
            var go = new GameObject("攻撃の予告");
            go.transform.SetParent(transform, false);
            var cv = go.AddComponent<Canvas>(); cv.renderMode = RenderMode.WorldSpace;
            var rt = (RectTransform)go.transform;
            const float px = 100f;
            bool rect = shape == WShape.Rect;
            rt.sizeDelta = rect ? new Vector2(r * px, len * px) : new Vector2(r * 2 * px, r * 2 * px);
            rt.pivot = rect ? new Vector2(0.5f, 0f) : new Vector2(0.5f, 0.5f);
            go.transform.position = new Vector3(c.x, c.y + 0.08f, c.z);
            float yaw = rect || shape == WShape.Cone ? Mathf.Atan2(w.dir.x, w.dir.z) * Mathf.Rad2Deg : 0f;
            go.transform.rotation = Quaternion.Euler(90, yaw, 0);
            go.transform.localScale = Vector3.one / px;
            Image Img(string name, Sprite sp, Color col, float size = -1)
            {
                var g = new GameObject(name, typeof(RectTransform));
                var r2 = (RectTransform)g.transform; r2.SetParent(rt, false);
                if (rect) { r2.anchorMin = new Vector2(0, 0); r2.anchorMax = new Vector2(1, 0); r2.pivot = new Vector2(0.5f, 0f); r2.sizeDelta = new Vector2(0, len * px); }
                else { r2.anchorMin = r2.anchorMax = new Vector2(0.5f, 0.5f); r2.pivot = new Vector2(0.5f, 0.5f); float s = size > 0 ? size : r * 2; r2.sizeDelta = new Vector2(s * px, s * px); }
                r2.anchoredPosition = Vector2.zero;
                var img = g.AddComponent<Image>(); img.sprite = sp; img.color = col; img.raycastTarget = false;
                return img;
            }
            void Wedge(Image img)
            {
                img.type = Image.Type.Filled; img.fillMethod = Image.FillMethod.Radial360; img.fillOrigin = (int)Image.Origin360.Top; img.fillClockwise = true;
                img.fillAmount = w.ang / 360f; ((RectTransform)img.transform).localEulerAngles = new Vector3(0, 0, w.ang * 0.5f);
            }
            var red0 = new Color(WarnC.r, WarnC.g, WarnC.b, shape == WShape.SafeSpot ? 0.16f : 0.22f);
            var red1 = new Color(WarnC.r, WarnC.g, WarnC.b, shape == WShape.SafeSpot ? 0.3f : 0.5f);
            var edge = new Color(1f, 0.3f, 0.25f, 0.95f);
            switch (shape)
            {
                case WShape.Rect:
                    Img("地", null, red0);
                    w.fill = (RectTransform)Img("満ちる", null, red1).transform; w.fill.localScale = new Vector3(1, 0, 1);
                    foreach (float s in new[] { 0f, 1f })
                    {
                        var e = Img("ふち", null, edge);
                        var er = (RectTransform)e.transform; er.anchorMin = new Vector2(s, 0); er.anchorMax = new Vector2(s, 0); er.sizeDelta = new Vector2(10, len * px);
                    }
                    break;
                case WShape.Cone:
                    Wedge(Img("地", Board.DiscSprite, red0));
                    var cf = Img("満ちる", Board.DiscSprite, red1); Wedge(cf); w.fill = (RectTransform)cf.transform; w.fill.localScale = Vector3.zero;
                    Wedge(Img("ふち", Board.RingSprite, edge));
                    break;
                case WShape.Donut:
                    Img("地", Board.DiscSprite, red0);
                    w.fill = (RectTransform)Img("満ちる", Board.DiscSprite, red1).transform; w.fill.localScale = Vector3.zero;
                    Img("安全", Board.DiscSprite, new Color(0.02f, 0.08f, 0.1f, 0.85f), w.r2 * 2);
                    Img("安全のふち", Board.ThickRingSprite, SafeC, w.r2 * 2);
                    Img("ふち", Board.RingSprite, edge);
                    break;
                case WShape.SafeSpot:
                    Img("地", Board.DiscSprite, red0);
                    w.fill = (RectTransform)Img("満ちる", Board.DiscSprite, red1).transform; w.fill.localScale = Vector3.zero;
                    break;
                default:
                    Img("地", Board.DiscSprite, red0);
                    Img("ふち", Board.RingSprite, edge);
                    w.fill = (RectTransform)Img("満ちる", Board.DiscSprite, red1).transform; w.fill.localScale = Vector3.zero;
                    break;
            }
            w.go = go;
            _warns.Add(w);
            return w;
        }

        /// <summary>「ここだけ安全」の光る輪を置く（印の中で、safe の場所に）。</summary>
        void PlaceSafe(Warn w)
        {
            if (w.go == null) return;
            var rt = (RectTransform)w.go.transform;
            foreach (var (name, sp, col) in new[] { ("安全", Board.DiscSprite, new Color(0.02f, 0.08f, 0.1f, 0.9f)), ("安全のふち", Board.ThickRingSprite, SafeC) })
            {
                var g = new GameObject(name, typeof(RectTransform));
                var r2 = (RectTransform)g.transform; r2.SetParent(rt, false);
                r2.anchorMin = r2.anchorMax = new Vector2(0.5f, 0.5f); r2.sizeDelta = new Vector2(w.r2 * 200f, w.r2 * 200f);
                r2.anchoredPosition = new Vector2(w.safe.x - w.c.x, w.safe.z - w.c.z) * 100f;
                var img = g.AddComponent<Image>(); img.sprite = sp; img.color = col; img.raycastTarget = false;
            }
            // 輪のところに光の柱（遠くからでもわかるように）
            var pillar = Block(PrimitiveType.Cylinder, w.go.transform, Vector3.zero, Vector3.one, SafeC, false, null, true);
            pillar.transform.SetParent(transform, true);
            pillar.transform.position = w.safe + Vector3.up * 6f; pillar.transform.localScale = new Vector3(0.3f, 6f, 0.3f);
            Destroy(pillar, w.max);
        }

        void WarnsTick(float dt)
        {
            var me = _rig.transform.position;
            for (int i = _warns.Count - 1; i >= 0; i--)
            {
                if (i >= _warns.Count) continue; // 当たったときの動き（敵が倒れる など）で、印が先に消えることがある
                var w = _warns[i];
                if (w.go == null) { _warns.RemoveAt(i); continue; }
                w.t += dt;
                // 追いかけてくる丸：しばらく自分を追って、止まってから当たる
                if (w.follow > 0 && w.t < w.follow)
                {
                    var target = new Vector3(me.x, GroundOr(me, w.c.y), me.z);
                    w.c = Vector3.MoveTowards(w.c, target, 7.5f * dt);
                    w.go.transform.position = w.c + Vector3.up * 0.08f;
                }
                float k = Mathf.Clamp01(w.t / w.max);
                if (w.fill != null) w.fill.localScale = w.shape == WShape.Rect ? new Vector3(1, k, 1) : Vector3.one * k;
                if (w.t < w.max) continue;
                _warns.RemoveAt(i); Destroy(w.go);
                var v = me - w.c; v.y = 0; float d = v.magnitude;
                bool inside = w.shape switch
                {
                    WShape.Rect => Vector3.Dot(v, w.dir) >= -0.4f && Vector3.Dot(v, w.dir) <= w.len && Mathf.Abs(Vector3.Dot(v, Vector3.Cross(Vector3.up, w.dir))) <= w.r * 0.5f + 0.35f,
                    WShape.Cone => d <= w.r + 0.35f && Vector3.Angle(v, w.dir) <= w.ang * 0.5f + 4f,
                    WShape.Donut => d <= w.r + 0.35f && d > w.r2 - 0.35f,
                    WShape.SafeSpot => d <= w.r && Vector3.Distance(new Vector3(me.x, 0, me.z), new Vector3(w.safe.x, 0, w.safe.z)) > w.r2 + 0.3f,
                    _ => d <= w.r + 0.35f,
                };
                // 地面の攻撃：高く跳んでいれば当たらない（印の高さから 2.4m 上まで）
                if (inside && me.y < w.c.y + 2.4f && w.dmg > 0 && !_moDead && _moInvT <= 0 && _moPhase != MoPhase.Result)
                {
                    _me.Hit(w.dmg, me + Vector3.up, v.sqrMagnitude > 0.01f ? v : Vector3.back, true);
                    w.onHitMe?.Invoke();
                }
                switch (w.shape)
                {
                    case WShape.Rect: for (int s = 0; s < 6; s++) Sparks(w.c + w.dir * (w.len * s / 6f) + Vector3.up * 0.3f, new Color(1f, 0.4f, 0.3f), 4); break;
                    case WShape.Cone: for (int s = 0; s < 5; s++) Sparks(w.c + Quaternion.Euler(0, (s - 2) * w.ang / 5f, 0) * w.dir * w.r * 0.6f + Vector3.up * 0.3f, new Color(1f, 0.5f, 0.3f), 5); break;
                    case WShape.SafeSpot: Boom(me + Vector3.forward * 3f, 2.5f, new Color(1f, 0.35f, 0.3f)); Kick(3f); break;
                    default: Boom(w.c + Vector3.up * 0.2f, Mathf.Min(w.r, 8f) / 3f, new Color(1f, 0.45f, 0.3f)); break;
                }
                if (Vector3.Distance(w.c, me) < 30f || w.shape == WShape.SafeSpot) Play(_sBoom, 0.45f);
                w.fire?.Invoke();
            }
            // あとで動かすもの（動かした中で、また足されることがある）
            var due = new List<System.Action>();
            for (int i = _later.Count - 1; i >= 0; i--)
            {
                var (t, a) = _later[i];
                t -= dt;
                if (t <= 0) { _later.RemoveAt(i); due.Add(a); } else _later[i] = (t, a);
            }
            foreach (var a in due) a?.Invoke();
        }

        readonly List<(float t, System.Action a)> _later = new List<(float, System.Action)>();
        void Invoke2(float sec, System.Action a) => _later.Add((sec, a));

        // ───────── 攻撃の見た目 ─────────

        /// <summary>投げた缶・崩れたかけら（見た目だけ）。決まった時間で、弧をえがいて落ちる。</summary>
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
                tr.position = Vector3.Lerp(a, b, k) + Vector3.up * (Mathf.Sin(k * Mathf.PI) * 6f * (b.y < a.y - 20f ? 0f : 1f));
                tr.Rotate(400f * dt, 0, 250f * dt);
                _cans[i] = (tr, a, b, t, max);
            }
        }

        void HandSlam(Transform hand, Vector3 c, float t)
        {
            if (hand == null) return;
            Invoke2(Mathf.Max(0, t - 0.25f), () => { if (hand != null && hand.gameObject.activeSelf) hand.position = new Vector3(c.x, c.y + 0.4f, c.z); });
            Invoke2(t + 0.9f, () => { if (hand != null) hand.localPosition = new Vector3(hand.localPosition.x > 0 ? 7 : -7, 2, 3); });
        }

        void Beam(Vector3 from, Vector3 d)
        {
            var go = Block(PrimitiveType.Cube, transform, from + d * 40f + Vector3.up * 1.2f, new Vector3(2.6f, 0.6f, 80f), new Color(1f, 0.3f, 0.25f), false, null, true);
            go.transform.rotation = Quaternion.LookRotation(d);
            Destroy(go, 0.35f);
            Kick(2f);
        }

        /// <summary>ろくろ首の首がのびて、もどる（0 まっすぐ・1 横に薙ぐ）。のびた頭は当てやすい。</summary>
        void Neck(Foe f, int kind)
        {
            if (f.dieT >= 0 || f.a == null || f.head == null) return;
            var head = f.head; var neck = f.a;
            var keep = head.localPosition;
            head.localPosition = keep + Vector3.forward * (kind == 0 ? 14f : 10f);
            if (kind == 1) neck.localRotation = Quaternion.Euler(0, -55f, 0);
            Invoke2(0.12f, () => { if (neck != null && kind == 1) neck.localRotation = Quaternion.Euler(0, 55f, 0); });
            Invoke2(1.2f, () => { if (head != null) head.localPosition = keep; if (neck != null) neck.localRotation = Quaternion.identity; });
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
            _moSub = Board.Label(r, new Rect(160, 460, 1600, 40), "", 28, Color.white, TextAnchor.MiddleCenter);
            _moLivesT = Board.Label(r, new Rect(120, 976, 700, 30), "", 20, Board.Gold);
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
            if (text != "" || sec > 0) { _moCenter.font = Ascii(text) ? Board.DisplayFont : Ts.Font; _moCenter.text = text; _moCenter.color = c; _moCenterT = sec; }
            _moSub.text = sub; _moSubT = sub != "" ? Mathf.Max(sec, 3.5f) : 0;
        }

        void MoonHudTick(float dt)
        {
            if (_moCenter == null) return;
            _moCenterT -= dt; _moSubT -= dt;
            if (_moCenterT <= 0 && _moCenter.text != "") _moCenter.text = "";
            if (_moSubT <= 0 && _moSub.text != "") _moSub.text = "";
            _moLivesT.text = $"残り {new string('◆', Mathf.Max(0, _moLives))}{new string('◇', Mathf.Max(0, MoonLivesFor - _moLives))}　{MoonLevels[_level]}　{StageName(_moStage)}" + (_moInvT > 0 ? "　（守られている）" : "") + (InMoonWater ? "　水の中（遅い）" : "");
            bool boss = _boss != null && _boss.dieT < 0;
            if (_moBossBar.activeSelf != boss) _moBossBar.SetActive(boss);
            if (boss)
            {
                _moBossFill.sizeDelta = new Vector2(796 * _boss.t.hp / _boss.t.maxHp, 12);
                _moBossName.text = _boss.exposeT > 0 ? "電脳がしゃどくろ　―　頭が落ちている！" : "電脳がしゃどくろ　―　手をこわせ";
            }
        }

        /// <summary>大将のいる所（トレーラーのカメラ用）。いなければ舞台のまん中。</summary>
        public static Vector3 MoonBossPos => I != null && I._boss != null && I._boss.tr != null ? I._boss.tr.position : new Vector3(0, 4, 12);

        /// <summary>確認用（--tour の moon:強さ:場面）。fight・islands・maze・water・boss・dark・result。</summary>
        public static void TestMoon(string pose)
        {
            var s = I;
            if (s == null || !s._moon) return;
            int stage = pose switch { "islands" => 2, "maze" => 3, "water" => 4, "boss" => 5, "bossplay" => 5, "dark" => 5, _ => 1 };
            if (pose != "result")
            {
                s._moStage = stage; s.BuildStage(stage); s.Teleport(s._moSpawn); s._yaw = 0;
                s._moWave = stage - 1; s.NextWave();
            }
            var me = s._rig.transform.position; var g = new Vector3(me.x, s.GroundOr(me, 0), me.z);
            switch (pose)
            {
                case "fight":
                    s.NewWarn(null, WShape.Cone, g + new Vector3(-4, 0, 10), Vector3.back, 9f, 99f, 0, 0, 50f, null).t = 60f;
                    s.NewWarn(null, WShape.Circle, g + new Vector3(4, 0, 6), Vector3.forward, 2.5f, 99f, 0, 0, 0, null).t = 50f;
                    break;
                case "islands":
                case "maze":
                case "water":
                    s.NewWarn(null, WShape.Rect, g + new Vector3(-3, 0, 4), Vector3.forward, 2.4f, 99f, 0, 14f, 0, null).t = 40f;
                    break;
                case "boss":
                    {
                        s._boss.tr.position = new Vector3(0, 5.2f, 14f);
                        var w = s.NewWarn("boss", WShape.SafeSpot, Vector3.zero, Vector3.forward, ArenaR + 2f, 99f, 0, 0, 4.5f, null);
                        w.safe = g + new Vector3(6, 0, 8); s.PlaceSafe(w); w.t = 60f;
                    }
                    break;
                case "dark":
                    s._boss.tr.position = new Vector3(0, 5.2f, 14f);
                    s._boss.t.hp = s._boss.t.maxHp * 0.3f; s._boss.collapsed = true; s.CollapseOuter();
                    s.BossStageTick(s._boss);
                    s.NewWarn("boss", WShape.Donut, new Vector3(0, 0, 14f), Vector3.forward, 30f, 99f, 0, 0, 6f, null).t = 50f;
                    break;
                case "bossplay": // トレーラー用：大将を近くに出して、そのまま戦わせる
                    s._boss.tr.position = new Vector3(0, 5.2f, 12f); s._boss.atkT = 0.3f;
                    break;
                case "result":
                    s.MoonEnd(true);
                    break;
            }
        }
    }
}
