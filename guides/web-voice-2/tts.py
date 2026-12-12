#!/usr/bin/env python3
"""Generate narration mp3s with edge-tts. usage: python tts.py narration.json out_dir
narration.json = {"<video id>": ["sentence 0", "sentence 1", ...]} -> out_dir/<video id>/<n>.mp3"""
import asyncio, json, os, sys
import edge_tts
VOICE, RATE = 'ar-SA-HamedNeural', '+0%'
async def main(src, out):
    data = json.load(open(src, encoding='utf-8'))
    for vid, lines in data.items():
        os.makedirs(os.path.join(out, vid), exist_ok=True)
        for n, text in enumerate(lines):
            dst = os.path.join(out, vid, f'{n}.mp3')
            if os.path.exists(dst) and os.path.getsize(dst) > 0 or not text.strip(): continue
            for attempt in range(4):
                try: await edge_tts.Communicate(text, VOICE, rate=RATE).save(dst); break
                except Exception as e: print('retry', vid, n, e); await asyncio.sleep(3 * (attempt + 1))
        print(vid, len(lines))
asyncio.run(main(sys.argv[1], sys.argv[2]))
