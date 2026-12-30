"""Build the compact, local-only Mandarin matching table for VoxH.Offline.

python tools/mandarin_readings.py /path/to/Unihan.zip
Input: https://www.unicode.org/Public/17.0.0/ucd/Unihan.zip
License: Notices/Unicode-LICENSE.txt
"""
import hashlib
from pathlib import Path
import sys
import unicodedata
import zipfile


def generate(archive):
    if hashlib.sha256(archive.read_bytes()).hexdigest() != 'f7a48b2b545acfaa77b2d607ae28747404ce02baefee16396c5d2d7a8ef34b5e':
        raise ValueError('Expected Unicode 17.0 Unihan.zip')
    groups = {}
    with zipfile.ZipFile(archive) as source:
        for line in source.read('Unihan_Readings.txt').decode('utf-8').splitlines():
            if '\tkMandarin\t' not in line:
                continue
            cp, _, value = line.split('\t')
            code = int(cp[2:], 16)
            if not 0x4e00 <= code <= 0x9fff or ' ' in value:
                continue
            # Drop tone marks, but keep ü distinct from u.
            key = ''.join(c for c in unicodedata.normalize('NFD', value)
                          if c not in '\u0304\u0301\u030c\u0300')
            groups.setdefault(key, []).append(chr(code))
    dest = Path(__file__).resolve().parents[1] / 'src/Offline/Mandarin.txt'
    with dest.open('w', encoding='utf-8', newline='\n') as output:
        for key, chars in sorted(groups.items()):
            if len(chars) >= 2:
                output.write(''.join(sorted(chars)) + '\n')


if __name__ == '__main__':
    generate(Path(sys.argv[1]))
