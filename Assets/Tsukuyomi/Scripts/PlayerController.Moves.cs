using UnityEngine;

namespace Tsukuyomi
{
    /// <summary>
    /// 島で使える武器の移動わざ（2026-11-24 ユーザーの指示）。SENGOKU の「つよい」に、その武器を持って勝つと解放。
    /// 使う移動わざは、設定（メニュー → 操作）の「島の移動わざ」で切りかえる。ボタンは Q（ゲームパッド RB・VR は右グリップ）。
    ///  0 二刀流：ワイヤー（Q を押している間、ねらった所へ引き寄せられる。離すと勢いのまま飛ぶ）
    ///  1 ハンマー：ジェット（Q 長押しで上へ噴く。燃料は約3秒、地面で約5.7秒でもどる）
    ///  2 傘：Q 長押しで、長いほど高く跳んで傘に乗る（着地するまで次は跳べない）。ゆっくり降り、地面や水の上をすべって進む（もう一度 Q・Space でとじる）
    ///  3 弓：矢になって、ねらった向きへまっすぐ飛ぶ
    ///  4 金棒：ねらった向きへ、大きく跳ぶ
    ///  5 団扇：あおいで、進みたい向きへ跳ぶ。空中でもう一度使える
    /// </summary>
    public static class IslandMove
    {
        public static readonly string[] Names = { "ワイヤー", "ジェット", "傘で浮かぶ", "矢になる", "大跳び", "あおぎ跳び" };

        static SaveData Data => GameSession.Instance != null ? GameSession.Instance.Data : null;

        /// <summary>その移動わざを持っているか（前にハンマーのジェットを解放した人は、ハンマーを持っている）。</summary>
        public static bool Has(SaveData d, int i) => d != null && (d.moves.Contains(i) || (i == 1 && (d.hammerJet || d.owned.Contains(Catalog.KitsuneKigurumi))));

        public static void Unlock(SaveData d, int i)
        {
            if (d == null || i < 0 || i > 5) return;
            if (!d.moves.Contains(i)) d.moves.Add(i);
        }

        /// <summary>いま島で使う移動わざ（-1 なし）。まだ選んでいなければ、持っているものの最初。</summary>
        public static int Current
        {
            get
            {
                var d = Data;
                if (d == null) return -1;
                if (d.moveSel >= 0 && Has(d, d.moveSel)) return d.moveSel;
                if (d.moveSel == -1) return -1;
                for (int i = 0; i < 6; i++) if (Has(d, i)) return i;
                return -1;
            }
        }

        public static bool Any { get { var d = Data; if (d == null) return false; for (int i = 0; i < 6; i++) if (Has(d, i)) return true; return false; } }

        /// <summary>設定の「島の移動わざ」：持っているもの → なし → … の順に切りかえる。</summary>
        public static void Cycle(int dir)
        {
            var d = Data;
            if (d == null) return;
            var list = new System.Collections.Generic.List<int>();
            for (int i = 0; i < 6; i++) if (Has(d, i)) list.Add(i);
            list.Add(-1);
            int k = list.IndexOf(Current);
            k = (k + dir + list.Count) % list.Count;
            d.moveSel = list[k];
            GameSession.Instance?.SaveItems();
        }

        public static string CurrentName
        {
            get
            {
                if (!Any) return "まだない（KASSEN で手に入る）";
                int c = Current;
                return c < 0 ? "使わない" : $"{Sengoku.Weapons[c].name}：{Names[c]}";
            }
        }
    }

    public partial class PlayerController
    {
        // ───────── 移動わざ（島）─────────

        /// <summary>移動わざで得た、歩きとは別の勢い（空中ではゆっくり、地面ではすぐに消える）。</summary>
        Vector3 _boost;
        bool _wireOn, _umbOpen;
        Vector3 _wireAnchor;
        float _umbUpT, _dashT, _moveCd, _fanLeft;
        Vector3 _dashDir;
        LineRenderer _wireLine;
        Transform _umbVis;
        TrailRenderer _trail;

        /// <summary>いまの移動わざのゲージ（0〜1）と、その説明。Hud が出す。</summary>
        public static float MoveGauge = 1f;
        public static string MoveGaugeText = "";
        public static bool ShowMoveGauge;

        /// <summary>移動わざを使えるときか。</summary>
        bool MovesAllowed => !Hud.Blocked && !Ts.ShotMode && !LiveShow.AutoCam && !Fly && !(LiveShow.Running && LiveShow.PlayerInVenue && Vr.On);

        Vector3 AimDir
        {
            get
            {
                if (Vr.On && Vr.RightAim != null) return Vr.RightAim.forward;
                var c = Camera.main;
                return c != null ? c.transform.forward : transform.forward;
            }
        }

        void EndMoves()
        {
            _wireOn = false; _umbOpen = false; _dashT = 0; _umbUpT = 0;
            if (_wireLine) _wireLine.enabled = false;
            if (_umbVis) _umbVis.gameObject.SetActive(false);
        }

        /// <summary>
        /// 移動わざを1フレームすすめる。上下の速さ（_vy）をこちらで決めたら true（ふつうの重力をかけない）。
        /// grounded：地面にいる（着地のすぐあとも）。wish：押している向き（長さ 0〜1）。
        /// </summary>
        bool MovesTick(bool grounded, Vector3 wish, float dt)
        {
            int kind = IslandMove.Current;
            bool can = (MovesAllowed || TestMoveT > 0) && kind >= 0;
            if (!can || kind != 0) { if (_wireOn) { _wireOn = false; if (_wireLine) _wireLine.enabled = false; } }
            if (!can || kind != 2) { if (_umbOpen) { _umbOpen = false; if (_umbVis) _umbVis.gameObject.SetActive(false); } }
            if (!can || kind != 1) Jetting = false;
            _moveCd -= dt;
            if (grounded) _fanLeft = 2;
            bool down = can && ((MovesAllowed && Act.Skill.Down) || (TestMoveT > 0 && TestMoveFirst));
            bool held = can && ((MovesAllowed && Act.Skill.Held) || TestMoveT > 0);
            if (TestMoveT > 0) { TestMoveT -= dt; TestMoveFirst = false; }
            bool ownsY = false;

            switch (can ? kind : -1)
            {
                case 0: ownsY = WireTick(down, held, wish, dt); break;
                case 1: ownsY = JetTick(held, grounded, wish, dt); break;
                case 2: ownsY = UmbrellaTick(down, held, grounded, wish, dt); break;
                case 3:
                    if (down && _moveCd <= 0)
                    {
                        // 矢になる：ねらった向きへ 0.45 秒まっすぐ（少しだけ上向きに）
                        _dashDir = (AimDir + Vector3.up * 0.08f).normalized; _dashT = 0.45f; _moveCd = 1.4f;
                        Sfx.Whoosh(); Trail(0.5f, new Color(0.5f, 0.95f, 1f));
                    }
                    break;
                case 4:
                    if (down && _moveCd <= 0)
                    {
                        // 大跳び：ねらった向きへ、大きく前と上へ
                        var f = AimDir; f.y = 0; f = f.sqrMagnitude > 0.01f ? f.normalized : transform.forward;
                        _boost = f * 21f; _vy = 15f; _airT = 1f; _moveCd = 1.8f;
                        Sfx.Whoosh(); Trail(0.6f, new Color(1f, 0.82f, 0.35f));
                    }
                    break;
                case 5:
                    if (down && _fanLeft > 0 && _moveCd <= 0)
                    {
                        // あおぎ跳び：押している向き（なければ前）へ。空中でもう一度使える
                        var f = wish.sqrMagnitude > 0.04f ? wish.normalized : transform.forward; f.y = 0; f.Normalize();
                        _boost = f * 15f; _vy = Mathf.Max(_vy, 0f) * 0.3f + 11f; _airT = 1f; _fanLeft--; _moveCd = 0.25f;
                        Sfx.Whoosh(); Trail(0.4f, new Color(1f, 0.95f, 0.55f));
                    }
                    break;
            }
            if (_dashT > 0)
            {
                _dashT -= dt;
                _boost = new Vector3(_dashDir.x, 0, _dashDir.z) * 30f; _vy = _dashDir.y * 30f; _airT = 1f;
                if (_dashT <= 0) { _boost *= 0.45f; _vy *= 0.4f; }
                ownsY = true;
            }

            // ゲージ
            ShowMoveGauge = can && kind >= 0 && !Busy;
            switch (kind)
            {
                case 0: MoveGauge = _wireOn ? 1 : 0.3f; MoveGaugeText = _wireOn ? "ワイヤー（離すと飛ぶ）" : $"{KeyName} 押しつづけ：ワイヤー"; ShowMoveGauge &= _wireOn; break;
                case 1: MoveGauge = Fuel; MoveGaugeText = Jetting ? "ジェット噴射中" : "ジェットの燃料（地面でもどる）"; ShowMoveGauge &= Jetting || Fuel < 0.999f; break;
                case 2:
                    MoveGauge = _umbHold > 0 ? _umbHold / 1.2f : 1;
                    MoveGaugeText = _umbHold > 0 ? $"高く跳ぶ {_umbHold / 1.2f * 100:0}%（離して跳ぶ）" : _umbOpen ? $"傘で浮かんでいる（{KeyName}・ジャンプでとじる）" : _umbCan ? "" : "着地するまで跳べない";
                    ShowMoveGauge &= _umbOpen || _umbHold > 0 || !_umbCan; break;
                case 5: MoveGauge = _fanLeft / 2f; MoveGaugeText = $"あおぎ跳び　のこり {_fanLeft:0}"; ShowMoveGauge &= !grounded; break;
                default: MoveGauge = _moveCd > 0 ? 1 - Mathf.Clamp01(_moveCd / 1.8f) : 1; MoveGaugeText = kind >= 0 ? IslandMove.Names[kind] + (_moveCd > 0 ? "：準備中" : "") : ""; ShowMoveGauge &= _moveCd > 0; break;
            }
            return ownsY;
        }

        static string KeyName => Vr.On ? "右グリップ" : "Q";

        /// <summary>確認用（tour の move）：この秒数だけ、Q を押しているのと同じにする。</summary>
        public static float TestMoveT;
        public static bool TestMoveFirst;

        // ── ワイヤー ──
        bool WireTick(bool down, bool held, Vector3 wish, float dt)
        {
            if (down && !_wireOn)
            {
                if (WireTarget(out var p))
                {
                    _wireOn = true; _wireAnchor = p; _airT = 1f;
                    if (_vy < 3f) _vy = 3f;
                    Sfx.Whoosh();
                }
                else Hud.Toast("ワイヤーが届かない（建物や木をねらってね）");
            }
            if (_wireOn && !held)
            {
                // 離す：勢いはそのまま、少し上へ
                _wireOn = false; _vy += 4f;
            }
            if (!_wireOn) { if (_wireLine) _wireLine.enabled = false; return false; }
            var c = transform.position + Vector3.up * 1.0f;
            var to = _wireAnchor - c; float d = to.magnitude; var dir = d > 0.01f ? to / d : Vector3.up;
            var v = _boost + new Vector3(_move.x, 0, _move.z) + Vector3.up * _vy;
            _move = Vector3.zero;
            v += dir * 34f * dt + wish * 10f * dt;
            float along = Vector3.Dot(v, dir);
            if (along < 11f) v += dir * (11f - along);
            v.y -= 6f * dt;
            v = Vector3.ClampMagnitude(v, 30f);
            _boost = new Vector3(v.x, 0, v.z); _vy = v.y; _airT = 1f;
            if (d < 2.4f) { _wireOn = false; _vy += 5f; } // 着いた：乗りこえるように離す
            // 線
            if (_wireLine == null)
            {
                var go = new GameObject("ワイヤー"); go.transform.SetParent(transform, false);
                _wireLine = go.AddComponent<LineRenderer>();
                _wireLine.positionCount = 2; _wireLine.startWidth = 0.05f; _wireLine.endWidth = 0.03f; _wireLine.useWorldSpace = true;
                var w = GetComponent<Wardrobe>();
                if (w != null && w.glowTemplate != null) { var m = new Material(w.glowTemplate); m.SetColor("_Color", new Color(0.5f, 1f, 1f)); _wireLine.sharedMaterial = m; }
                _wireLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            _wireLine.enabled = _wireOn;
            var hand = Vr.On && Vr.RightHand != null ? Vr.RightHand.position : c + transform.right * 0.3f;
            _wireLine.SetPosition(0, hand); _wireLine.SetPosition(1, _wireAnchor);
            return true;
        }

        /// <summary>ワイヤーを刺す所（ねらいの手助けつき）。自分の体と水には刺さない。</summary>
        bool WireTarget(out Vector3 p)
        {
            p = default;
            var cam = Camera.main;
            var from = Vr.On && Vr.RightAim != null ? Vr.RightAim.position : cam != null ? cam.transform.position : transform.position + Vector3.up * 1.5f;
            var aim = AimDir;
            const float range = 70f;
            bool Try(Vector3 dir, float radius, out Vector3 hp)
            {
                hp = default;
                var hits = radius > 0 ? Physics.SphereCastAll(from, radius, dir, range, ~0, QueryTriggerInteraction.Ignore) : Physics.RaycastAll(from, dir, range, ~0, QueryTriggerInteraction.Ignore);
                float best = 999; bool ok = false;
                foreach (var h in hits)
                {
                    if (h.collider == _cc || h.collider.transform.IsChildOf(transform) || h.distance < 1.5f) continue;
                    if (h.point.y < transform.position.y - 1f) continue; // 足もとより下には刺さない
                    if (h.distance < best) { best = h.distance; hp = h.point; ok = true; }
                }
                return ok;
            }
            if (Try(aim, 0, out p) || Try(aim, 0.9f, out p)) return true;
            var side = Vector3.Cross(Vector3.up, aim).normalized;
            foreach (var (a, b) in new[] { (6f, 0f), (0f, 6f), (0f, -6f), (12f, 0f), (6f, 8f), (6f, -8f) })
            {
                var dir = Quaternion.AngleAxis(-a, side) * Quaternion.AngleAxis(b, Vector3.up) * aim;
                if (Try(dir, 0, out p)) return true;
            }
            return false;
        }

        // ── ジェット ──
        bool JetTick(bool held, bool grounded, Vector3 wish, float dt)
        {
            bool jet = held && Fuel > 0;
            bool started = jet && !Jetting;
            if (started) Sfx.Whoosh();
            Jetting = jet;
            if (!jet)
            {
                if (grounded && Fuel < 1) Fuel = Mathf.Min(1, Fuel + dt * 0.175f); // 約5.7秒（2026-11-24 ユーザーの指示で 0.7 倍の速さに）
                return false;
            }
            if (started && _vy < 3f) _vy = 3f; // 地面からは、すぐ浮く
            _vy = Mathf.Min(_vy + 34f * dt, 11f);
            if (_vy < 0) _vy += 40f * dt; // 落ちている途中でも、すぐ止まって上へ
            _airT = 1f;
            Fuel = Mathf.Max(0, Fuel - dt / 3.2f);
            // 空中では、押している向きへ速く進める（走るより少し速く）
            _boost = Vector3.Lerp(_boost, wish * 13f, 1 - Mathf.Exp(-3f * dt));
            _move = Vector3.Lerp(_move, Vector3.zero, 1 - Mathf.Exp(-6f * dt));
            return true;
        }

        // ── 傘 ──
        // 傘（2026-11-24 ユーザーの指示）：Q を長押しするほど高く跳んで、そのまま傘に乗る（最大 1.2 秒）。
        // 着地するまでは、もう一度跳べない（連打で無限に上がらないように）。乗っている間に Q でとじる
        float _umbHold; bool _umbCan = true;

        bool UmbrellaTick(bool down, bool held, bool grounded, Vector3 wish, float dt)
        {
            if (grounded && !_umbOpen) _umbCan = true;
            if (_umbOpen) { if (down) { _umbOpen = false; Sfx.Whoosh(); } _umbHold = 0; }
            else
            {
                if (down) _umbHold = 0.001f;
                if (_umbHold > 0 && held) _umbHold = Mathf.Min(1.2f, _umbHold + dt);
                if (_umbHold > 0 && !held)
                {
                    float k = _umbHold / 1.2f; _umbHold = 0;
                    _umbOpen = true; _airT = 1f;
                    if (_umbCan) { _umbCan = false; _vy = Mathf.Lerp(7f, 21f, k); _umbUpT = _vy / -gravity; Trail(0.5f + 0.4f * k, new Color(1f, 0.7f, 0.85f)); }
                    Sfx.Whoosh();
                }
            }
            if (_umbOpen && Act.Jump.Down && !Hud.Blocked) { _umbOpen = false; _vy = Mathf.Max(_vy, 6f); }
            if (_umbVis == null) BuildUmbrella();
            _umbVis.gameObject.SetActive(_umbOpen);
            if (!_umbOpen) return false;
            _umbVis.localRotation = Quaternion.Euler(Mathf.Sin(Time.time * 2f) * 3f, 0, Mathf.Cos(Time.time * 1.7f) * 3f);
            // すべるように速く進む
            _boost = Vector3.Lerp(_boost, wish * 15f, 1 - Mathf.Exp(-3f * dt));
            _move = Vector3.Lerp(_move, Vector3.zero, 1 - Mathf.Exp(-6f * dt));
            _airT = 1f;
            if (_umbUpT > 0) { _umbUpT -= dt; _vy += gravity * dt; return true; } // 撃ちあがっている間は、ふつうに重力だけ
            // 下の地面（なければ海の高さ 0）から 1.0m に浮く。高いところからは、ゆっくり降りる
            var p = transform.position;
            float floor = 0f;
            if (Physics.Raycast(p + Vector3.up * 0.5f, Vector3.down, out var g, 60f, ~0, QueryTriggerInteraction.Ignore) && g.collider != _cc) floor = Mathf.Max(floor, g.point.y);
            float target = floor + 1.0f;
            if (p.y > target + 0.5f) _vy = Mathf.Max(_vy + gravity * 0.25f * dt, -2.2f);
            else { _vy = Mathf.Lerp(_vy, (target - p.y) * 5f, 1 - Mathf.Exp(-8f * dt)); _umbCan = true; } // 地面（水面）の近くまで降りた＝着地あつかい
            return true;
        }

        void BuildUmbrella()
        {
            _umbVis = new GameObject("傘").transform;
            _umbVis.SetParent(transform, false);
            _umbVis.localPosition = new Vector3(0, 2.3f, 0);
            var w = GetComponent<Wardrobe>();
            Material M(Color c)
            {
                var tmpl = w != null ? w.litTemplate : null;
                var m = tmpl != null ? new Material(tmpl) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
                m.SetColor("_BaseColor", c); if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null);
                return m;
            }
            var top = GameObject.CreatePrimitive(PrimitiveType.Sphere); Destroy(top.GetComponent<Collider>());
            top.transform.SetParent(_umbVis, false); top.transform.localScale = new Vector3(2.2f, 0.5f, 2.2f);
            top.GetComponent<Renderer>().sharedMaterial = M(new Color(0.95f, 0.45f, 0.6f));
            var stick = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Destroy(stick.GetComponent<Collider>());
            stick.transform.SetParent(_umbVis, false); stick.transform.localPosition = new Vector3(0, -0.6f, 0); stick.transform.localScale = new Vector3(0.05f, 0.6f, 0.05f);
            stick.GetComponent<Renderer>().sharedMaterial = M(new Color(0.3f, 0.2f, 0.15f));
            // VR では頭の上の傘が視界をふさがないよう、少し後ろへ
            if (Vr.On) _umbVis.localPosition = new Vector3(0, 2.4f, -0.6f);
        }

        void Trail(float sec, Color c)
        {
            if (_trail == null)
            {
                var go = new GameObject("移動わざの光"); go.transform.SetParent(transform, false); go.transform.localPosition = Vector3.up * 1f;
                _trail = go.AddComponent<TrailRenderer>();
                _trail.startWidth = 0.5f; _trail.endWidth = 0f; _trail.minVertexDistance = 0.2f;
                _trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var w = GetComponent<Wardrobe>();
                if (w != null && w.glowTemplate != null) { var m = new Material(w.glowTemplate); m.SetColor("_Color", Color.white); _trail.sharedMaterial = m; }
            }
            _trail.time = sec;
            _trail.startColor = new Color(c.r, c.g, c.b, 0.8f); _trail.endColor = new Color(c.r, c.g, c.b, 0);
            _trail.Clear();
        }
    }
}
