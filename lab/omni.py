import sys, time, json, os, torch, soundfile as sf
from omnivoice import OmniVoice
torch.manual_seed(7)
LINES = json.load(open("lab/lines.json", encoding="utf-8"))
REPO, TAG = sys.argv[1], sys.argv[2]
m = OmniVoice.from_pretrained(REPO, device_map="cpu", dtype=torch.float32)
os.makedirs("out", exist_ok=True)
VOICES = {"girl": "female, child, high pitch", "teen": "female, teenager, high pitch", "young": "female, young adult, moderate pitch"}
for v, ins in VOICES.items():
    for i, t in enumerate(LINES):
        for lang in ["apc"]:
            s = time.time()
            try:
                a = m.generate(text=t, instruct=ins, language=lang)[0]
            except Exception as e:
                print("FAIL", TAG, v, i, type(e).__name__, str(e)[:200], flush=True); continue
            el = time.time() - s; d = len(a) / 24000
            sf.write(f"out/{TAG}-{v}-{i+1}.wav", a, 24000)
            print(f"{TAG} {v} {i+1}: {d:.1f}s audio in {el:.1f}s (x{el/max(d,.1):.1f})", flush=True)
