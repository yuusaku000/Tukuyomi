# ツクヨミの紹介トレーラーを mp4 にまとめる（2026-12-14）。
# 先に `Build/Tsukuyomi.exe --trailer -screen-width 1600 -screen-height 900 -screen-fullscreen 0` でコマを撮っておく
# （%APPDATA%\Tsukuyomi\trailer に frames\<場面>・music.wav・music.txt ができる）。一部だけ撮りなおすときは --trailer-only sengoku,moon
# 使い方：python tools/trailer_make.py   → dist/Tsukuyomi_trailer.mp4（1920x1080・毎秒30コマ・音つき）
import glob, os, shutil, subprocess, sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = os.path.join(os.environ["APPDATA"], "Tsukuyomi", "trailer")
OUT = os.path.join(ROOT, "dist", "Tsukuyomi_trailer.mp4")
FONT = "C\\:/Windows/Fonts/BIZ-UDMinchoM.ttc"
FONT_B = "C\\:/Windows/Fonts/YuGothB.ttc"

def ffmpeg():
    exe = shutil.which("ffmpeg")
    if exe: return exe
    hits = glob.glob(os.path.join(os.environ["LOCALAPPDATA"], "Microsoft", "WinGet", "Packages", "Gyan.FFmpeg*", "*", "bin", "ffmpeg.exe"))
    if not hits: sys.exit("ffmpeg がありません（winget install Gyan.FFmpeg）")
    return hits[0]

# 場面ごとの文字（場面の名前 → (文字, 大きさ, 場面の始めから何秒後, 何秒出すか)）
CAPTIONS = {
    "aerial":   ("月の見える島で", 64, 0.8, 4.6),
    "shopping": ("歩いて、", 56, 0.6, 3.6),
    "sakura":   ("ながめて、", 56, 0.6, 3.6),
    "fishing":  ("釣って、", 56, 0.5, 2.8),
    "palace":   ("空をめぐる。", 56, 0.6, 3.6),
    "live1":    ("ヤチヨのライブ", 64, 0.6, 4.2),
    "sengoku":  ("合戦　KASSEN", 64, 0.6, 4.8),
    "moon":     ("月から、使者が来る。", 64, 0.8, 5.6),
}

def esc(t):
    return t.replace("\\", "\\\\").replace(":", "\\:").replace("'", "\\'")

def text(t, size, x, y, t0, dur, font=FONT, color="white"):
    a = f"if(lt(t,{t0}),0,if(lt(t,{t0}+0.5),(t-{t0})/0.5,if(lt(t,{t0}+{dur}-0.5),1,if(lt(t,{t0}+{dur}),({t0}+{dur}-t)/0.5,0))))"
    return (f"drawtext=fontfile='{font}':text='{esc(t)}':fontsize={size}:fontcolor={color}:x={x}:y={y}"
            f":shadowcolor=black@0.6:shadowx=3:shadowy=3:alpha='{a}'")

# 場面の順番（Trailer.cs と同じ）。frames\<場面>\f00001.png … を、この順につなぐ
ORDER = ["aerial", "torii", "shopping", "sakura", "fishing", "palace", "live1", "live2", "sengoku", "moon", "title"]

def main():
    frames = os.path.join(SRC, "frames")
    seq = os.path.join(SRC, "seq")
    if os.path.isdir(seq): shutil.rmtree(seq)
    os.makedirs(seq)
    shots, k = [], 0
    for name in ORDER:
        files = sorted(glob.glob(os.path.join(frames, name, "f*.png")))
        if not files: sys.exit(f"場面 {name} のコマがありません（Tsukuyomi.exe --trailer --trailer-only {name} で撮る）")
        shots.append((name, k / 30.0, len(files) / 30.0))
        for f in files:
            k += 1
            os.link(f, os.path.join(seq, f"f{k:05d}.png"))
    total = shots[-1][1] + shots[-1][2]
    # 曲：いちばん盛り上がる区切り（energy 3）の少し前から
    start = 0.0
    secs = [l.strip().split("\t") for l in open(os.path.join(SRC, "music.txt"), encoding="utf-8")][1:]
    for s in secs:
        if len(s) >= 4 and s[3] == "3": start = max(0.0, float(s[1]) - 22.0); break
    filters = ["scale=1920:1080:flags=lanczos", "format=yuv420p"]
    # 場面の切りかわりに一瞬の白い光
    for name, t0, d in shots[1:]:
        filters.append(f"drawbox=x=0:y=0:w=iw:h=ih:color=white@0.35:t=fill:enable='between(t,{t0:.3f},{t0 + 0.07:.3f})'")
    for name, t0, d in shots:
        if name in CAPTIONS:
            t, size, off, dur = CAPTIONS[name]
            filters.append(text(t, size, "(w-text_w)/2", "h*0.78", round(t0 + off, 3), min(dur, d - off)))
    # 題名
    name, t0, d = shots[-1]
    filters.append(text("ツクヨミ", 150, "(w-text_w)/2", "h*0.36", round(t0 + 0.8, 3), d - 0.8))
    filters.append(text("TSUKUYOMI", 34, "(w-text_w)/2", "h*0.36+175", round(t0 + 1.3, 3), d - 1.3, FONT_B, "0xF5D27A"))
    filters.append(text("月の島で、また会おう。", 44, "(w-text_w)/2", "h*0.36+240", round(t0 + 2.0, 3), d - 2.0))
    filters.append(f"fade=t=in:st=0:d=0.8,fade=t=out:st={total - 1.2:.3f}:d=1.2")
    vf = ",".join(filters)
    af = f"atrim=start={start}:duration={total},asetpts=PTS-STARTPTS,afade=t=in:st=0:d=1,afade=t=out:st={total - 2.5:.3f}:d=2.5,volume=1.4"
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    cmd = [ffmpeg(), "-y", "-loglevel", "error", "-framerate", "30", "-i", os.path.join(seq, "f%05d.png"),
           "-i", os.path.join(SRC, "music.wav"), "-vf", vf, "-af", af,
           "-c:v", "libx264", "-preset", "slow", "-crf", "18", "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", "192k", "-shortest", OUT]
    subprocess.run(cmd, check=True)
    print(f"できました：{OUT}（{total:.1f} 秒・曲は {start:.1f} 秒から）")

if __name__ == "__main__":
    main()
