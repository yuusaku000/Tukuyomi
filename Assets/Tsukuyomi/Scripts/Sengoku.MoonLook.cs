using UnityEngine;

namespace Tsukuyomi
{
    /// <summary>
    /// VS 月の使者の見た目の飾り（2026-11-24 ユーザーの指示：「敵や舞台のグラフィックをもっと凝って」）。
    /// 当たりのない飾りだけ（_deco の下・敵の体の下）。数は舞台ごとに数百まで（敵は数体なので重くしない）。
    /// </summary>
    public partial class Sengoku
    {
        static readonly Color LPaper = new(1f, 0.72f, 0.42f), LWood = new(0.28f, 0.18f, 0.12f), LGrass = new(0.25f, 0.42f, 0.3f), LLotus = new(1f, 0.55f, 0.8f),
            LMoss = new(0.2f, 0.32f, 0.25f), LGlowBlue = new(0.55f, 0.85f, 1f);

        GameObject D(PrimitiveType t, Vector3 p, Vector3 s, Color c, bool glow = false, Vector3? e = null) => Block(t, _deco, p, s, c, false, e, glow);

        /// <summary>石灯籠（当たりなし）。</summary>
        void Toro(Vector3 p, float top)
        {
            var b = new Vector3(p.x, top, p.z);
            D(PrimitiveType.Cube, b + Vector3.up * 0.15f, new Vector3(1.1f, 0.3f, 1.1f), MStone2);
            D(PrimitiveType.Cylinder, b + Vector3.up * 0.9f, new Vector3(0.35f, 0.6f, 0.35f), MStone);
            D(PrimitiveType.Cube, b + Vector3.up * 1.55f, new Vector3(0.9f, 0.15f, 0.9f), MStone2);
            D(PrimitiveType.Cube, b + Vector3.up * 1.95f, new Vector3(0.6f, 0.6f, 0.6f), LPaper, true);
            D(PrimitiveType.Cube, b + Vector3.up * 2.4f, new Vector3(1.2f, 0.2f, 1.2f), MStone2, false, new Vector3(0, 45, 0));
            D(PrimitiveType.Sphere, b + Vector3.up * 2.6f, Vector3.one * 0.3f, MStone);
        }

        /// <summary>丸い床のふちの金の縁と、敷石の目地（放射の線）。</summary>
        void FloorTrim(Vector3 c, float r, float top, int seams)
        {
            D(PrimitiveType.Cylinder, new Vector3(c.x, top - 0.18f, c.z), new Vector3(r * 2 + 0.5f, 0.12f, r * 2 + 0.5f), MGold * 0.8f);
            for (int i = 0; i < seams; i++)
            {
                float a = i / (float)seams * 360f;
                var d = Quaternion.Euler(0, a, 0) * Vector3.forward;
                D(PrimitiveType.Cube, c + d * (r * 0.55f) + Vector3.up * (top + 0.015f), new Vector3(0.06f, 0.02f, r * 0.9f), MStone2 * 0.8f, false, new Vector3(0, a, 0));
            }
        }

        /// <summary>宙をただよう光の粒（月の光）。</summary>
        void Motes(int n, float r, float y0, float y1, Color c)
        {
            var rs = new System.Random(_moStage * 31 + n);
            for (int i = 0; i < n; i++)
            {
                float a = (float)rs.NextDouble() * Mathf.PI * 2, rr = Mathf.Sqrt((float)rs.NextDouble()) * r;
                D(PrimitiveType.Sphere, new Vector3(Mathf.Cos(a) * rr, Mathf.Lerp(y0, y1, (float)rs.NextDouble()), Mathf.Sin(a) * rr), Vector3.one * (0.08f + (float)rs.NextDouble() * 0.14f), c, true);
            }
        }

        void StageDeco(int s)
        {
            switch (s)
            {
                case 2: // 割れる庭：島の上の苔と小さな社、下にたれる根、島をつなぐ光の鎖
                    {
                        Physics.SyncTransforms(); // 島の当たりの大きさを読むため
                        var rs = new System.Random(5);
                        foreach (var col in _stage.GetComponentsInChildren<Collider>())
                        {
                            if (!IsFloor(col) || col.GetComponent<MeshCollider>() == null) continue;
                            var b = col.bounds; if (b.extents.x < 3f) continue;
                            var c = b.center; float top = b.max.y, r = b.extents.x;
                            D(PrimitiveType.Cylinder, new Vector3(c.x, top + 0.01f, c.z), new Vector3(r * 1.7f, 0.02f, r * 1.7f), LMoss);
                            for (int k = 0; k < 7; k++)
                            {
                                float a = k / 7f * Mathf.PI * 2 + (float)rs.NextDouble();
                                var root = new Vector3(c.x + Mathf.Cos(a) * r * 0.8f, top - 3.5f, c.z + Mathf.Sin(a) * r * 0.8f);
                                float len = 2f + (float)rs.NextDouble() * 4f;
                                D(PrimitiveType.Cube, root - Vector3.up * len * 0.5f, new Vector3(0.12f, len, 0.12f), LWood, false, new Vector3((float)rs.NextDouble() * 20 - 10, 0, (float)rs.NextDouble() * 20 - 10));
                            }
                            if (rs.NextDouble() < 0.5) Toro(new Vector3(c.x + r * 0.45f, 0, c.z - r * 0.3f), top);
                        }
                        // 光の鎖：まん中の島から、まわりの島へ
                        for (int i = 0; i < 6; i++)
                        {
                            float a = i / 6f * Mathf.PI * 2;
                            var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                            for (int k = 0; k < 8; k++) D(PrimitiveType.Sphere, d * (9.5f + k * 0.7f) + Vector3.down * (1.2f + Mathf.Sin(k / 7f * Mathf.PI) * 1.2f), Vector3.one * 0.18f, LGlowBlue, true);
                        }
                        Motes(70, 40f, -6f, 12f, LGlowBlue);
                    }
                    break;
                case 3: // 鳥居の回廊：壁の上の提灯・柱、床の赤い敷物
                    {
                        FloorTrim(Vector3.zero, ArenaR, 0, 32);
                        foreach (var rr in new[] { 13f, 28f })
                        {
                            int n = rr < 20 ? 10 : 20;
                            for (int i = 0; i < n; i++)
                            {
                                float a = (i + 0.5f) / n * Mathf.PI * 2;
                                var p = new Vector3(Mathf.Cos(a) * rr, 0, Mathf.Sin(a) * rr);
                                D(PrimitiveType.Cube, p + Vector3.up * 2.8f, new Vector3(1.3f, 5.6f, 1.3f), LWood);
                                D(PrimitiveType.Sphere, p + Vector3.up * 6.3f, new Vector3(0.7f, 0.9f, 0.7f), LPaper, true);
                                D(PrimitiveType.Cube, p + Vector3.up * 6.9f, new Vector3(0.4f, 0.12f, 0.4f), KBlack);
                            }
                        }
                        // 敷物（入り口から中へ）
                        for (int k = 0; k < 4; k++)
                        {
                            float a = k * 90f;
                            var d = Quaternion.Euler(0, a, 0) * Vector3.forward;
                            D(PrimitiveType.Cube, d * 20f + Vector3.up * 0.02f, new Vector3(2.2f, 0.03f, 14f), new Color(0.55f, 0.08f, 0.1f), false, new Vector3(0, a, 0));
                        }
                        Motes(40, 40f, 1f, 8f, LPaper);
                    }
                    break;
                case 4: // 沈む庭：蓮の葉と光るつぼみ、葦、水面の光の輪
                    {
                        var rs = new System.Random(9);
                        for (int i = 0; i < 60; i++)
                        {
                            float a = (float)rs.NextDouble() * Mathf.PI * 2, r = 4f + (float)rs.NextDouble() * (ArenaR - 6f);
                            var p = new Vector3(Mathf.Cos(a) * r, 0.03f, Mathf.Sin(a) * r);
                            float sz = 0.8f + (float)rs.NextDouble() * 1.4f;
                            D(PrimitiveType.Cylinder, p, new Vector3(sz, 0.01f, sz), LGrass);
                            if (i % 3 == 0) D(PrimitiveType.Sphere, p + Vector3.up * 0.3f, new Vector3(0.35f, 0.5f, 0.35f), LLotus, true);
                            if (i % 4 == 1) for (int k = 0; k < 4; k++) D(PrimitiveType.Cube, p + new Vector3(k * 0.15f - 0.2f, 0.9f, 0.3f), new Vector3(0.05f, 1.8f + k * 0.2f, 0.05f), LMoss, false, new Vector3(k * 6 - 9, 0, k * 4 - 6));
                        }
                        for (int i = 0; i < 6; i++) Ring(new Vector3((float)rs.NextDouble() * 50 - 25, 0, (float)rs.NextDouble() * 50 - 25), 2f + i, 0.02f, LGlowBlue * 0.7f, 2);
                        // 台の上の灯籠
                        Toro(new Vector3(2.5f, 0, 2.5f), 1.5f);
                        for (int i = 0; i < 6; i++) { float a = i / 6f * Mathf.PI * 2; Toro(new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 22.5f, 1.5f); }
                        Motes(60, 40f, 0.5f, 6f, LLotus);
                    }
                    break;
                case 5: // 月の玉座：大将のうしろの大きな月の門、折れた柱、床の紋
                    {
                        FloorTrim(Vector3.zero, ArenaR, 0, 48);
                        var gate = new Vector3(0, 18f, 46f);
                        int n = 60;
                        for (int i = 0; i < n; i++)
                        {
                            float a = i / (float)n * Mathf.PI * 2;
                            D(PrimitiveType.Cube, gate + new Vector3(Mathf.Cos(a) * 17f, Mathf.Sin(a) * 17f, 0), new Vector3(1.9f, 1.2f, 1.2f), i % 2 == 0 ? MGold : MWhite, i % 2 == 0, new Vector3(0, 0, a * Mathf.Rad2Deg));
                        }
                        D(PrimitiveType.Cylinder, gate, new Vector3(30f, 0.05f, 30f), new Color(0.35f, 0.15f, 0.25f), true, new Vector3(90, 0, 0));
                        // 床の紋：八方の光の線
                        for (int i = 0; i < 8; i++)
                        {
                            float a = i * 45f;
                            D(PrimitiveType.Cube, Quaternion.Euler(0, a, 0) * Vector3.forward * 13f + Vector3.up * 0.03f, new Vector3(0.25f, 0.02f, 26f), MGold, true, new Vector3(0, a, 0));
                        }
                        // 折れた柱
                        for (int i = 0; i < 6; i++)
                        {
                            float a = (i + 0.5f) / 6f * Mathf.PI * 2;
                            var p = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 36f;
                            float h = 3f + i % 3 * 2.5f;
                            D(PrimitiveType.Cylinder, p + Vector3.up * h * 0.5f, new Vector3(1.6f, h * 0.5f, 1.6f), MWhite);
                            D(PrimitiveType.Cube, p + new Vector3(1.5f, 0.4f, 0.8f), new Vector3(1.4f, 0.8f, 1.2f), MWhite, false, new Vector3(0, i * 40, 20));
                        }
                        Motes(80, 40f, 1f, 18f, MGold);
                    }
                    break;
                default: // 月の庭：石灯籠・敷石の目地・光の粒
                    FloorTrim(Vector3.zero, ArenaR, 0, 32);
                    for (int i = 0; i < 8; i++) { float a = i / 8f * Mathf.PI * 2; Toro(new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 38f, 0); }
                    for (int i = 0; i < 4; i++) { float a = (i + 0.5f) / 4f * Mathf.PI * 2 + Mathf.PI / 4; Toro(new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 12f, 0); }
                    Motes(60, 40f, 1f, 10f, LGlowBlue);
                    break;
            }
        }

        /// <summary>敵の細かい形（当たりのない飾り）。</summary>
        void FoeDetail(Foe f)
        {
            GameObject B(Transform parent, PrimitiveType t, Vector3 p, Vector3 s, Color c, bool glow = false, Vector3? e = null) => Block(t, parent, p, s, c, false, e, glow);
            var body = f.body;
            switch (f.kind)
            {
                case FoeKind.Kappa:
                    // 甲羅の六角の模様・皿のまわりのざんばら髪・水かきの手・ひざ下の足
                    for (int i = 0; i < 6; i++) B(body, PrimitiveType.Cube, new Vector3(-0.25f + (i % 3) * 0.25f, 0.75f + (i / 3) * 0.35f, -0.53f), new Vector3(0.2f, 0.2f, 0.05f), new Color(0.18f, 0.26f, 0.15f), false, new Vector3(0, 0, 45));
                    if (f.head) for (int i = 0; i < 12; i++) { float a = i / 12f * 360f; B(f.head, PrimitiveType.Cube, Quaternion.Euler(0, a, 0) * new Vector3(0, 0.32f, 0.45f), new Vector3(0.06f, 0.25f, 0.04f), new Color(0.1f, 0.14f, 0.1f), false, new Vector3(25, a, 0)); }
                    foreach (float s in new[] { -1f, 1f })
                    {
                        B(body, PrimitiveType.Cube, new Vector3(s * 0.52f, 0.08f, 0.25f), new Vector3(0.28f, 0.04f, 0.22f), new Color(0.4f, 0.65f, 0.4f));
                        B(body, PrimitiveType.Cube, new Vector3(s * 0.2f, 0.25f, 0.05f), new Vector3(0.14f, 0.5f, 0.14f), KGreen);
                        B(body, PrimitiveType.Cube, new Vector3(s * 0.2f, 0.02f, 0.15f), new Vector3(0.3f, 0.04f, 0.35f), new Color(0.4f, 0.65f, 0.4f));
                    }
                    break;
                case FoeKind.Vending:
                    // 硬貨の口・ボタンの列・取り出し口からたれる舌・ひびの光
                    B(body, PrimitiveType.Cube, new Vector3(0.45f, 1.45f, 0.47f), new Vector3(0.08f, 0.2f, 0.02f), KBlack);
                    for (int i = 0; i < 6; i++) B(body, PrimitiveType.Cube, new Vector3(-0.38f + (i % 3) * 0.38f, 1.6f - (i / 3) * 0.08f, 0.47f), new Vector3(0.12f, 0.05f, 0.02f), new Color(0.3f, 1f, 0.5f), true);
                    B(body, PrimitiveType.Cube, new Vector3(0, 1.05f, 0.46f), new Vector3(0.9f, 0.3f, 0.04f), KBlack);
                    B(body, PrimitiveType.Cube, new Vector3(0, 0.85f, 0.62f), new Vector3(0.35f, 0.55f, 0.05f), KGums, false, new Vector3(-35, 0, 0));
                    for (int i = 0; i < 4; i++) B(body, PrimitiveType.Cube, new Vector3(-0.5f + i * 0.33f, 2.5f + (i % 2) * 0.3f, -0.48f), new Vector3(0.04f, 0.6f, 0.02f), new Color(1f, 0.95f, 0.5f), true, new Vector3(0, 0, i * 30 - 45));
                    foreach (float s in new[] { -1f, 1f }) B(body, PrimitiveType.Cube, new Vector3(s * 0.4f, 0.02f, 0.12f), new Vector3(0.25f, 0.04f, 0.4f), KBlack);
                    break;
                case FoeKind.Tengu:
                    // 頭襟（ときん）・山伏の房・羽の一枚一枚・一本歯の下駄
                    if (f.head)
                    {
                        B(f.head, PrimitiveType.Cube, new Vector3(0, 0.55f, 0.1f), new Vector3(0.22f, 0.22f, 0.22f), KBlack, false, new Vector3(0, 45, 0));
                        foreach (float s in new[] { -1f, 1f }) B(f.head, PrimitiveType.Cube, new Vector3(s * 0.2f, 0.28f, 0.42f), new Vector3(0.2f, 0.05f, 0.04f), KBlack, false, new Vector3(0, 0, s * -20));
                        for (int i = 0; i < 8; i++) B(f.head, PrimitiveType.Cube, new Vector3(-0.35f + i * 0.1f, 0.15f, -0.4f), new Vector3(0.05f, 0.5f, 0.05f), MWhite, false, new Vector3(-20, 0, i * 6 - 21));
                    }
                    for (int i = 0; i < 4; i++) B(body, PrimitiveType.Sphere, new Vector3(-0.3f + i * 0.2f, 0.35f, 0.38f), Vector3.one * 0.13f, MWhite);
                    foreach (var w in new[] { f.a, f.b })
                    {
                        if (w == null) continue;
                        float s = w == f.a ? -1f : 1f;
                        for (int i = 0; i < 5; i++) B(w, PrimitiveType.Cube, new Vector3(s * (0.5f + i * 0.32f), -0.05f, -0.3f - i * 0.06f), new Vector3(0.28f, 0.04f, 0.9f + i * 0.1f), new Color(0.12f, 0.12f, 0.16f), false, new Vector3(0, s * (10 + i * 6), 0));
                    }
                    B(body, PrimitiveType.Cube, new Vector3(0, -0.6f, 0), new Vector3(0.35f, 0.08f, 0.6f), LWood);
                    B(body, PrimitiveType.Cube, new Vector3(0, -0.75f, 0), new Vector3(0.08f, 0.25f, 0.4f), LWood);
                    break;
                case FoeKind.Rokuro:
                    // 長い黒髪のすじ・白いイヤホンとコード・パーカーのひも・青白く光る首
                    if (f.head)
                    {
                        for (int i = 0; i < 10; i++) B(f.head, PrimitiveType.Cube, new Vector3(-0.45f + i * 0.1f, -0.35f, -0.35f), new Vector3(0.06f, 1.1f, 0.06f), KBlack, false, new Vector3(-15, 0, i * 3 - 15));
                        foreach (float s in new[] { -1f, 1f }) B(f.head, PrimitiveType.Cube, new Vector3(s * 0.5f, -0.35f, 0), new Vector3(0.02f, 0.6f, 0.02f), Color.white);
                    }
                    if (f.a) for (int i = 0; i < 8; i++) B(f.a, PrimitiveType.Sphere, new Vector3(0, 0, i * 0.3f), Vector3.one * 0.08f, LGlowBlue, true);
                    foreach (float s in new[] { -1f, 1f }) B(body, PrimitiveType.Cube, new Vector3(s * 0.12f, 1.35f, 0.38f), new Vector3(0.03f, 0.4f, 0.03f), MWhite);
                    B(body, PrimitiveType.Cube, new Vector3(0, 1.5f, -0.25f), new Vector3(0.5f, 0.35f, 0.25f), new Color(0.12f, 0.12f, 0.17f)); // フード
                    break;
                case FoeKind.Lantern:
                    // 骨組みの輪・破れた紙・光る目・ゆれる房
                    for (int i = 0; i < 4; i++) B(body, PrimitiveType.Cylinder, new Vector3(0, -0.36f + i * 0.24f, 0), new Vector3(0.93f, 0.01f, 0.93f), KBlack);
                    B(body, PrimitiveType.Cube, new Vector3(-0.25f, -0.15f, 0.44f), new Vector3(0.2f, 0.3f, 0.03f), KBlack, false, new Vector3(0, 0, 25));
                    B(body, PrimitiveType.Sphere, new Vector3(0, 0.15f, 0.49f), new Vector3(0.06f, 0.06f, 0.03f), new Color(1f, 0.95f, 0.3f), true);
                    for (int i = 0; i < 5; i++) B(body, PrimitiveType.Cube, new Vector3(-0.2f + i * 0.1f, -0.85f, 0), new Vector3(0.03f, 0.5f, 0.03f), KNeon, true);
                    break;
                case FoeKind.Boss:
                    // ひび・角のような光の冠・背骨・あごの下にたれる光の線（電脳）
                    for (int i = 0; i < 6; i++) B(body, PrimitiveType.Cube, new Vector3(-1.5f + i * 0.6f, 2.1f + (i % 2) * 0.3f, 1.6f), new Vector3(0.06f, 0.9f, 0.05f), KBlack, false, new Vector3(0, 0, i * 25 - 60));
                    for (int i = 0; i < 7; i++)
                    {
                        float a = (i - 3) * 22f;
                        B(body, PrimitiveType.Cube, Quaternion.Euler(0, 0, a) * new Vector3(0, 3.3f, 0) + new Vector3(0, 0, -0.5f), new Vector3(0.35f, 1.6f + (i == 3 ? 1f : 0), 0.35f), i % 2 == 0 ? KCyan : MGold, true, new Vector3(0, 0, a));
                    }
                    for (int i = 0; i < 8; i++) B(body, PrimitiveType.Cube, new Vector3(0, -3.4f - i * 0.9f, -1.2f - i * 0.25f), new Vector3(1.2f - i * 0.08f, 0.5f, 0.8f), new Color(0.82f, 0.82f, 0.78f), false, new Vector3(15, 0, 0));
                    for (int i = 0; i < 10; i++) B(body, PrimitiveType.Cube, new Vector3(Random.Range(-1.6f, 1.6f), -3.4f - Random.Range(0f, 4f), 1.6f), new Vector3(0.05f, Random.Range(0.6f, 2.5f), 0.05f), KCyan, true);
                    break;
            }
        }
    }
}
