"""Offline ASR comparison. Python 3.10+, standard library only.

From the project directory run
    ./tools/New-DictationFixtures.ps1 -Destination ../bench1229/synthetic
    python tools/compare_dictation.py --audio ../bench1229/synthetic --mode cpu --limit 6
    python tools/compare_dictation.py --audio ../bench1229/synthetic --mode both --prepared-ms 0 --tail-ms 900
    python tools/compare_dictation.py --audio ../bench1229/synthetic --framed --mode gpu --prepared-ms 300

Each row runs a fresh worker on the same mono PCM fixture for each mode.
Use authorized 16 kHz PCM16 WAVs named after the CSV IDs to replace TTS.
Only metrics are printed. There is no microphone, editor, cloud API or vocabulary.
Clock starts before process spawn. First and final refer to worker messages, not
keypress-to-screen delay. Keep --speed 1 for real-time measurements. Faster
replay changes GPU warm-up and endpoint timing, so use it only for smoke tests.
Use --prepared-ms only for workers supporting the new two-phase grant. It models
the delay between CPU preparation and editor confirmation. --tail-ms adds silence
for endpoint detection before stop. Both modes use the same audio and silence.
--framed exercises the current desktop packet format including verified-field
first-character recognition in gpu mode. --append-only checks restricted edits.
CER ignores case, punctuation and spaces. Numeral spellings remain distinct.
Term hit rate counts normalized substrings in the worker output. An ending match
alone cannot prove that the full phrase survived.
"""
import argparse
import collections
import csv
import json
import math
import os
from pathlib import Path
import re
import statistics
import subprocess
import threading
import time
import unicodedata
import wave


def fold(text):
    return ''.join(c for c in unicodedata.normalize('NFKC', text).casefold() if c.isalnum())


def distance(a, b):
    row = list(range(len(b) + 1))
    for i, x in enumerate(a, 1):
        above, row = row, [i]
        for j, y in enumerate(b, 1):
            row.append(min(row[-1]+1, above[j]+1, above[j-1]+(x != y)))
    return row[-1]


def load_cases(path, audio, limit):
    with path.open(encoding='utf-8-sig', newline='') as source:
        rows = list(csv.DictReader(source))
    if not rows or len({row['id'] for row in rows}) != len(rows):
        raise ValueError('Expected unique case IDs')
    cases = []
    for row in rows[:limit]:
        if not re.fullmatch('[0-9]{3}', row['id']) or not re.fullmatch('[A-Za-z_]+', row['group']):
            raise ValueError('Invalid case ID or group')
        expected = fold(row['reference'])
        terms = [fold(t) for t in row['terms'].split('|') if t]
        if not expected or any(not t or t not in expected for t in terms):
            raise ValueError('Invalid reference or term for case ' + row['id'])
        with wave.open(str(audio / (row['id'] + '.wav')), 'rb') as wav:
            if wav.getparams()[:3] != (1, 2, 16000) or not 0 < wav.getnframes() <= 60*16000:
                raise ValueError('Expected mono 16 kHz PCM16, up to 60 seconds for case ' + row['id'])
            pcm = wav.readframes(wav.getnframes())
            if len(pcm) != wav.getnframes()*2:
                raise ValueError('Truncated sample for case ' + row['id'])
        cases.append((row['group'], expected, terms, pcm))
    return cases


def transcribe(worker, mode, speed, pcm, prepared_ms, framed=False, append_only=False):
    env = dict(os.environ, VOXH_GPU_TEST='1', VOXH_QWEN_REVIEW='tail' if mode == 'gpu' else 'off')
    start = time.perf_counter()
    stamps, messages = {}, {}
    traces = collections.Counter()
    with subprocess.Popen([str(worker), 'Balanced', '500'], env=env, cwd=worker.parent,
                          creationflags=subprocess.CREATE_NO_WINDOW, stdin=subprocess.PIPE,
                          stdout=subprocess.PIPE, stderr=subprocess.PIPE) as proc:
        def read_messages():
            for line in proc.stdout:
                elapsed = round((time.perf_counter()-start)*1000)
                if line.strip() in (b'ready', b'done'):
                    stamps[line.strip().decode()] = elapsed
                    continue
                if line.startswith(b'gpu:'):
                    key = line.strip().decode('ascii', 'ignore')
                    if key in ('gpu:start', 'gpu:ready', 'gpu:accepted', 'gpu:timeout',
                               'gpu:skipped', 'gpu:rejected', 'gpu:released'):
                        traces[key] += 1
                    continue
                try:
                    part = json.loads(line)
                    if part.get('withdrawn') and part.get('sentence_end'):
                        messages.pop(int(part['sentence_id']), None)
                    elif 'sentence_id' in part and part['text'].strip():
                        messages[int(part['sentence_id'])] = part['text']
                        stamps.setdefault('first', elapsed)
                        if part['sentence_end']:
                            stamps['final'] = elapsed
                except (ValueError, KeyError, TypeError, AttributeError):
                    stamps['invalid'] = True

        def read_trace():
            for line in proc.stderr:
                # Do not save unrecognized logs or transcripts.
                key = line.strip().split(b' ', 1)[0].decode('ascii', 'ignore')
                if key in ('gpu-ready', 'started', 'accepted', 'released', 'cpu',
                           'deadline', 'review-ms', 'skipped-long', 'review-unavailable',
                           'skipped-stop', 'unavailable'):
                    traces[key] += 1

        readers = [threading.Thread(target=f) for f in (read_messages, read_trace)]
        for thread in readers:
            thread.start()
        try:
            with proc.stdin as feed:
                if prepared_ms is None and not framed:
                    feed.write(b'\x33')
                else:
                    feed.write(b'\x35' if framed else b'\x34')
                    feed.flush()
                    time.sleep((prepared_ms or 0)/1000)
                    feed.write(b'\x00' if mode == 'cpu' else b'\x02' if append_only else b'\x01')
                    feed.flush()
                play = time.perf_counter()
                for i in range(0, len(pcm), 640):
                    block = pcm[i:i+640]
                    remaining = play + (i + (len(block) if framed else 0))/32000/speed - time.perf_counter()
                    if remaining > 0:
                        time.sleep(remaining)
                    if framed:
                        feed.write(len(block).to_bytes(2, 'little'))
                    feed.write(block)
                    feed.flush()
                end_ms = round((time.perf_counter()-start)*1000)
            proc.wait(timeout=12)
        finally:
            if proc.poll() is None:
                proc.kill()
            for thread in readers:
                thread.join(timeout=3)
        if proc.returncode or 'done' not in stamps or 'invalid' in stamps:
            raise RuntimeError('Worker failed or produced an incomplete response')
    return fold(''.join(messages[i] for i in sorted(messages))), {
        'ready_ms': stamps.get('ready'), 'first_ms': stamps.get('first'),
        'first_from_feed_ms': stamps['first']-round((play-start)*1000) if 'first' in stamps else None,
        'final_ms': stamps.get('final'), 'drain_ms': max(0, stamps['done']-end_ms),
    }, traces


def evaluate(worker, mode, speed, cases, prepared_ms, tail_ms, framed=False, append_only=False):
    scores, traces = [], collections.Counter()
    for group, ref, terms, pcm in cases:
        actual, clocks, events = transcribe(worker, mode, speed, pcm + bytes(32*tail_ms), prepared_ms, framed, append_only)
        traces.update(events)
        scores.append(dict(group=group, chars=len(ref), errors=distance(ref, actual),
                           term_hits=sum(t in actual for t in terms), terms=len(terms),
                           ending=int(actual.endswith(ref[-1])), empty=int(not actual), **clocks))
    return scores, traces


def summary(scores):
    def total(key):
        return sum(r[key] for r in scores)
    def pct(n, d):
        return round(100*n/d, 2) if d else None
    result = dict(cases=len(scores), empty=total('empty'), chars=total('chars'),
                  errors=total('errors'), cer_pct=pct(total('errors'), total('chars')),
                  term_hits=total('term_hits'), terms=total('terms'),
                  term_pct=pct(total('term_hits'), total('terms')),
                  last_char_pct=pct(total('ending'), len(scores)))
    for field in ('ready_ms', 'first_ms', 'first_from_feed_ms', 'final_ms', 'drain_ms'):
        values = sorted(s[field] for s in scores if s[field] is not None)
        if values:
            result[field] = dict(count=len(values), median=statistics.median(values),
                                 p90=values[math.ceil(.9*len(values))-1])
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--audio', type=Path, required=True)
    parser.add_argument('--cases', type=Path, default=Path(__file__).with_name('dictation-cases.csv'))
    parser.add_argument('--worker', type=Path, default=Path('build/Offline/VoxH.Offline.exe'))
    parser.add_argument('--mode', choices=('cpu', 'gpu', 'both'), default='cpu')
    parser.add_argument('--limit', type=int)
    parser.add_argument('--speed', type=float, default=1)
    parser.add_argument('--prepared-ms', type=int)
    parser.add_argument('--framed', action='store_true')
    parser.add_argument('--append-only', action='store_true')
    parser.add_argument('--tail-ms', type=int, default=0)
    args = parser.parse_args()
    if args.append_only and (not args.framed or args.mode == 'cpu'):
        parser.error('--append-only requires --framed and --mode gpu or both')
    if args.limit is not None and args.limit <= 0 or not 0.25 <= args.speed <= 100:
        parser.error('Use a positive --limit and a --speed between 0.25 and 100')
    if not 0 <= args.tail_ms <= 5000 or args.prepared_ms is not None and not 0 <= args.prepared_ms <= 5000:
        parser.error('Use 0 to 5000 ms for delays')
    worker = args.worker.resolve(strict=True)
    modes = ['cpu', 'gpu'] if args.mode == 'both' else [args.mode]
    if 'gpu' in modes:
        qwen = worker.parent / 'Qwen'
        if (qwen / 'disabled').exists() or not all((qwen / f).is_file() for f in [
            'runtime/llama-server.exe', 'Qwen3-ASR-1.7B-Q8_0.gguf', 'mmproj-Qwen3-ASR-1.7B-Q8_0.gguf']):
            parser.error('GPU review files missing or disabled beside this worker')
    cases = load_cases(args.cases, args.audio, args.limit)
    report = dict(clock='fresh_worker_from_spawn_ms', speed=args.speed,
                  prepared_ms=args.prepared_ms, tail_ms=args.tail_ms, framed=args.framed, append_only=args.append_only,
                  seconds=round(sum(len(c[3]) for c in cases)/32000, 3))
    results = {}
    for mode in modes:
        scores, traces = evaluate(worker, mode, args.speed, cases, args.prepared_ms, args.tail_ms, args.framed, args.append_only)
        results[mode] = scores
        report[mode] = dict(overall=summary(scores), events=traces,
                            groups={g: summary([r for r in scores if r['group'] == g])
                                    for g in sorted({s['group'] for s in scores})})
        if mode == 'gpu':
            report[mode]['review_observed'] = traces['review-ms'] > 0
    if len(results) == 2:
        changes = [g['errors']-c['errors'] for g,c in zip(results['gpu'],results['cpu'])]
        report['paired'] = dict(improved=sum(x < 0 for x in changes), worse=sum(x > 0 for x in changes),
                                unchanged=changes.count(0), net_error_reduction=-sum(changes))
    print(json.dumps(report, ensure_ascii=True, indent=2))


if __name__ == '__main__':
    main()
