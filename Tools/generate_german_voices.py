"""Regenerate the eight German neural radio reports. Requires edge-tts and FFmpeg.

Usage: python -m pip install edge-tts
       python Tools/generate_german_voices.py --ffmpeg /path/to/ffmpeg
Microsoft Edge online TTS receives the generic German lines from the manifest.
Audio is bundled in the game; no speech service is needed at runtime.
"""
import argparse
import asyncio
import hashlib
import json
import pathlib
import shutil
import subprocess
import tempfile
import wave
import edge_tts

async def main():
    parser=argparse.ArgumentParser()
    parser.add_argument('--ffmpeg',default=shutil.which('ffmpeg'))
    args=parser.parse_args()
    if not args.ffmpeg:parser.error('FFmpeg is required')
    project=pathlib.Path(__file__).resolve().parents[1]
    manifest=project/'Tools/german_voice_manifest.json'
    records=json.loads(manifest.read_text(encoding='utf-8'))
    with tempfile.TemporaryDirectory(prefix='steelseas-voices-') as temporary:
        stage=pathlib.Path(temporary)
        for record in records:
            name=record['clip']
            mp3=stage/(name+'.mp3');wav=stage/(name+'.wav')
            await edge_tts.Communicate(record['text'],'de-DE-ConradNeural',rate='+5%').save(str(mp3))
            subprocess.run([args.ffmpeg,'-y','-loglevel','error','-i',str(mp3),'-af',
                'highpass=f=300,lowpass=f=3400,acompressor=threshold=-16dB:ratio=3,loudnorm=I=-18:TP=-2:LRA=7',
                '-ar','22050','-ac','1',str(wav)],check=True)
            with wave.open(str(wav)) as audio:record['seconds']=round(audio.getnframes()/audio.getframerate(),3)
            record['sha256']=hashlib.sha256(wav.read_bytes()).hexdigest()
        for record in records:shutil.copyfile(stage/(record['clip']+'.wav'),project/'Assets/Audio/Voices'/(record['clip']+'.wav'))
        manifest.write_text(json.dumps(records,ensure_ascii=False,indent=2),encoding='utf-8')
    print('Generated eight German radio clips.')

if __name__=='__main__':asyncio.run(main())
