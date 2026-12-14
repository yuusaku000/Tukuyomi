using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace Tsukuyomi
{
    /// <summary>
    /// 紹介トレーラーの撮影モード（2026-12-14 ユーザーの指示）。`Tsukuyomi.exe --trailer` で起動すると、
    /// 決まったカメラの道すじで島と遊びを順に映し、1コマずつ PNG に書き出して終わる（毎秒30コマ。時間はコマに合わせて進む）。
    /// 書き出し先：%APPDATA%\Tsukuyomi\trailer\frames\f00001.png …、場面の時刻表 shots.txt、ライブの曲 music.wav（と区切り music.txt）。
    /// 文字入れと音楽・動画へのまとめは、tools\trailer.sh（ffmpeg）で行う。
    /// </summary>
    public class Trailer : MonoBehaviour
    {
        public const int Fps = 30;
        string _dir, _frames;
        int _frame;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Ts.Flag("--trailer") || GameSession.Instance == null) return;
            new GameObject("トレーラー撮影").AddComponent<Trailer>();
        }

        PlayerController Player => GameSession.Instance.player;
        Camera Cam => Camera.main;

        /// <summary>--trailer-only a,b で、その場面だけ撮る（ほかの場面のコマは残す）。なければ全部。</summary>
        HashSet<string> _only;
        string _shotDir; int _shotFrame;

        IEnumerator Start()
        {
            // KASSEN を始めると島の物はいったん全部隠される（Kassen.HideIsland）。撮影の係まで止まらないよう、島のシーンの外に置く
            DontDestroyOnLoad(gameObject);
            _dir = Ts.Arg("--trailer-dir") ?? Path.Combine(Ts.DataDir, "trailer");
            _frames = Path.Combine(_dir, "frames");
            Directory.CreateDirectory(_frames);
            var only = Ts.Arg("--trailer-only");
            if (!string.IsNullOrEmpty(only)) _only = new HashSet<string>(only.Split(','));
            if (_only == null || !File.Exists(Path.Combine(_dir, "music.wav"))) WriteMusic();
            yield return new WaitForSeconds(5f); // 島が組み上がって、はじめの案内が消えるまで
            Hud.HideAll = true;
            Time.captureFramerate = Fps;

            // ── 島 ──
            var torii = Center("torii"); var shop = Center("shopping"); var sakura = Center("sakura"); var pond = Center("fishing"); var palace = Center("palace"); var stage = Center("stage");
            yield return Fly("aerial", "21:00", 6.5f, new Vector3(-40, 120, -330), new Vector3(0, 20, 40), new Vector3(0, 62, -190), new Vector3(0, 14, 40));
            yield return Fly("torii", "21:00", 4.5f, torii + new Vector3(-32, 4, -26), torii + new Vector3(0, 8, 0), torii + new Vector3(12, 5, -30), torii + new Vector3(0, 8, 0));
            yield return Fly("shopping", "20:30", 5f, shop + new Vector3(0, 2.4f, -26), shop + new Vector3(0, 3f, 40), shop + new Vector3(0, 2.4f, -6), shop + new Vector3(0, 3.2f, 60));
            yield return Orbit("sakura", "18:40", 5f, sakura + Vector3.up * 10f, 44f, 20f, 200f, 240f); // 木の中に入らないよう、遠く・高く
            yield return Fly("fishing", "18:40", 4f, pond + new Vector3(-4, 15, -24), pond, pond + new Vector3(5, 11, -19), pond + new Vector3(2, 0, 2)); // 手前の提灯にかからないよう、上から
            yield return Fly("palace", "21:00", 5f, palace + new Vector3(70, 60, -80), palace + new Vector3(0, 20, 0), palace + new Vector3(38, 42, -60), palace + new Vector3(0, 22, 0));

            // ── ライブ（ライブのおまかせカメラ）──
            yield return Live("live1", stage, "s1:chorus:1", "dragon", 5.5f);
            yield return Live("live2", stage, "s2:drop:1", "giant", 5f);

            // ── KASSEN ──
            yield return Sengoku3("sengoku", 6.5f);
            yield return Moon("moon", 8f);

            // ── 題名 ──
            yield return Fly("title", "21:00", 7f, new Vector3(0, 95, 260), torii + new Vector3(0, 30, -120), new Vector3(0, 80, 215), torii + new Vector3(0, 34, -120));

            Time.captureFramerate = 0;
            Debug.Log($"[Trailer] {_frame} コマ（{_frame / (float)Fps:0.0} 秒）→ {_frames}");
            yield return new WaitForSecondsRealtime(1.5f);
            Application.Quit();
        }

        static Vector3 Center(string id)
        {
            var z = Zone.Find(id);
            var p = z != null ? z.transform.position : Vector3.zero;
            return new Vector3(p.x, Ground(p.x, p.z), p.z);
        }

        static float Ground(float x, float z) =>
            Physics.Raycast(new Vector3(x, 300, z), Vector3.down, out var h, 600, ~0, QueryTriggerInteraction.Ignore) ? h.point.y : Island.Height(x, z);

        // ───────── 撮る ─────────

        /// <summary>この場面を撮るか（撮るなら、その場面のフォルダを空にして用意する）。</summary>
        bool Want(string name)
        {
            if (_only != null && !_only.Contains(name)) return false;
            _shotDir = Path.Combine(_frames, name);
            if (Directory.Exists(_shotDir)) Directory.Delete(_shotDir, true);
            Directory.CreateDirectory(_shotDir);
            _shotFrame = 0;
            Debug.Log($"[Trailer] 撮る：{name}");
            return true;
        }

        void Snap() { _frame++; _shotFrame++; ScreenCapture.CaptureScreenshot(Path.Combine(_shotDir, $"f{_shotFrame:00000}.png")); }

        void Mark(string name, int frames) { Debug.Log($"[Trailer] 撮れた：{name} {frames} コマ"); }

        /// <summary>島の上で、カメラを from から to へ動かす（なめらかに）。</summary>
        IEnumerator Fly(string name, string time, float sec, Vector3 p0, Vector3 l0, Vector3 p1, Vector3 l1)
        {
            if (!Want(name)) yield break;
            yield return OnIsland(time, (p0 + p1) * 0.5f);
            int n = Mathf.RoundToInt(sec * Fps);
            for (int i = 0; i < n; i++)
            {
                float k = Mathf.SmoothStep(0, 1, i / (float)(n - 1));
                Aim(Vector3.Lerp(p0, p1, k), Vector3.Lerp(l0, l1, k));
                yield return null; Snap();
            }
            Mark(name, n);
        }

        /// <summary>まわりを回りながら撮る（角度は度）。</summary>
        IEnumerator Orbit(string name, string time, float sec, Vector3 c, float r, float h, float a0, float a1)
        {
            if (!Want(name)) yield break;
            yield return OnIsland(time, c);
            int n = Mathf.RoundToInt(sec * Fps);
            for (int i = 0; i < n; i++)
            {
                float a = Mathf.Lerp(a0, a1, Mathf.SmoothStep(0, 1, i / (float)(n - 1))) * Mathf.Deg2Rad;
                Aim(c + new Vector3(Mathf.Cos(a) * r, h, Mathf.Sin(a) * r), c);
                yield return null; Snap();
            }
            Mark(name, n);
        }

        /// <summary>島の場面の用意：試合とライブを片づけ、時刻を合わせ、自分の人形を隠して近くへ置く。</summary>
        IEnumerator OnIsland(string time, Vector3 near)
        {
            Kassen.ResetForTour();
            if (LiveShow.Running) LiveShow.StopNow();
            LiveShow.SetAutoCam(false);
            Ts.SetTime(time);
            Player.Teleport(new Vector3(near.x, Ground(near.x, near.z) + 0.1f, near.z), 0);
            ShowPlayer(false);
            var orbit = Cam != null ? Cam.GetComponent<OrbitCamera>() : null;
            if (orbit != null) orbit.enabled = false;
            for (int i = 0; i < 12; i++) yield return null; // 光と影が落ちつくまで（撮らない）
        }

        void Aim(Vector3 pos, Vector3 look)
        {
            if (Cam == null) return;
            Cam.transform.position = pos;
            Cam.transform.rotation = Quaternion.LookRotation(look - pos);
            Cam.fieldOfView = 55f;
        }

        void ShowPlayer(bool on)
        {
            foreach (var r in Player.GetComponentsInChildren<Renderer>(true)) r.enabled = on;
        }

        // ───────── ライブ ─────────

        IEnumerator Live(string name, Vector3 stage, string spec, string fx, float sec)
        {
            if (!Want(name)) yield break;
            Kassen.ResetForTour();
            Ts.SetTime("21:00");
            var z = Zone.Find("stage");
            if (z != null) z.WarpTo(Player, Cam != null ? Cam.GetComponent<OrbitCamera>() : null);
            ShowPlayer(false);
            var orbit = Cam != null ? Cam.GetComponent<OrbitCamera>() : null;
            if (orbit != null) orbit.enabled = true;
            for (int i = 0; i < 6; i++) yield return null;
            if (LiveShow.I != null)
            {
                LiveShow.ForceFx = fx;
                float at = LiveShow.I.TimeOf(spec, 0);
                LiveShow.I.Test(at); LiveShow.I.Replan(); LiveShow.I.Test(at);
                LiveShow.ForceShot = -1;
                LiveShow.SetAutoCam(true);
            }
            for (int i = 0; i < 20; i++) yield return null;
            int n = Mathf.RoundToInt(sec * Fps);
            for (int i = 0; i < n; i++) { yield return null; Snap(); }
            Mark(name, n);
            LiveShow.ForceFx = null;
        }

        // ───────── KASSEN ─────────

        IEnumerator Sengoku3(string name, float sec)
        {
            if (!Want(name)) yield break;
            Kassen.ResetForTour();
            if (LiveShow.Running) LiveShow.StopNow();
            LiveShow.SetAutoCam(false);
            Ts.SetTime("12:00");
            yield return null;
            Kassen.BeginSengoku(true, 1, 0);
            for (int i = 0; i < 3; i++) yield return null;
            Sengoku.TestMatch("fight");
            for (int i = 0; i < 90; i++) { Sengoku.TrailerView(new Vector3(-150, 38, -70), new Vector3(-60, 4, 10)); yield return null; } // 武者が動き出すまで（撮らない）。板が出たらすぐ決める
            int n = Mathf.RoundToInt(sec * Fps);
            for (int i = 0; i < n; i++)
            {
                float k = Mathf.SmoothStep(0, 1, i / (float)(n - 1));
                // 城下町の上を、西の城から川へ低く飛ぶ
                Sengoku.TrailerView(Vector3.Lerp(new Vector3(-150, 38, -70), new Vector3(-40, 20, -40), k), Vector3.Lerp(new Vector3(-60, 4, 10), new Vector3(10, 2, 20), k));
                yield return null; Snap();
            }
            Mark(name, n);
        }

        IEnumerator Moon(string name, float sec)
        {
            if (!Want(name)) yield break;
            Kassen.ResetForTour();
            yield return null;
            Kassen.BeginMoon(2);
            for (int i = 0; i < 3; i++) yield return null;
            Sengoku.TestMoon("bossplay");
            for (int i = 0; i < 40; i++) yield return null;
            int n = Mathf.RoundToInt(sec * Fps);
            for (int i = 0; i < n; i++)
            {
                float k = Mathf.SmoothStep(0, 1, i / (float)(n - 1));
                var boss = Sengoku.MoonBossPos;
                Sengoku.TrailerView(Vector3.Lerp(new Vector3(-22, 4, -16), new Vector3(16, 6, -20), k), Vector3.Lerp(boss, new Vector3(0, 1.5f, -2), 0.35f));
                yield return null; Snap();
            }
            Mark(name, n);
        }

        // ───────── 音楽 ─────────

        void WriteMusic()
        {
            var songs = LiveMusic.All();
            var song = songs[0];
            var data = LiveMusic.Render(song);
            int rate = LiveMusic.Rate;
            using (var fs = new FileStream(Path.Combine(_dir, "music.wav"), FileMode.Create))
            using (var w = new BinaryWriter(fs))
            {
                int bytes = data.Length * 2;
                w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes); w.Write(Encoding.ASCII.GetBytes("WAVE"));
                w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data")); w.Write(bytes);
                foreach (var v in data) w.Write((short)Mathf.Clamp(Mathf.RoundToInt(v * 32000f), -32767, 32767));
            }
            var sb = new StringBuilder();
            sb.AppendLine($"{song.title}\tbpm {song.bpm}\tlead {song.lead}\tlength {song.length}");
            foreach (var s in song.secs) sb.AppendLine($"{s.name}\t{s.t0:0.00}\t{s.t1:0.00}\t{s.energy}");
            File.WriteAllText(Path.Combine(_dir, "music.txt"), sb.ToString(), new UTF8Encoding(false));
        }
    }
}
